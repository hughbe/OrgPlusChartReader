"""OrgPlus 4.0 (2002) and OrgPlus 5 (2004), HumanConcepts' successors to Banner Blue's Org Plus, read from their
installers.

Both installers are InstallShield self-extractors: a program followed by a Microsoft cabinet, found here as the first
`MSCF` header with version 1.3 (an earlier `MSCF` is only code). OrgPlus 5's cabinet holds `ORGPL.CAB`, a second
cabinet with the program and its samples. OrgPlus 4.0's holds `data1.cab`, an InstallShield 5 cabinet, which
`_installshield5` reads. docs/format/versions.md says what the two programs' files settle.

The installers aren't committed. Set ORGPLUS4_INSTALLER and ORGPLUS5_INSTALLER to them (checked by SHA-256); they
default to `orgplus.exe` and `orgplus5.exe` in the user's iCloud folder. Unpacking needs `cabextract`.

    python -m orgharness.orgplus45 4|5 OUT_DIR     copy every file of OrgPlus 4.0 or 5 into OUT_DIR
"""

from __future__ import annotations

import gzip
import hashlib
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import zlib
from typing import Dict, Iterator, List, NamedTuple, Optional, Tuple

from windowsharness.binary import _need_cabextract

from . import CACHE_DIR

_ISO_DIR = os.path.expanduser("~/Library/Mobile Documents/com~apple~CloudDocs/Documents/OrgPlus/iso")

INSTALLERS = {
    4: (os.environ.get("ORGPLUS4_INSTALLER", os.path.join(_ISO_DIR, "orgplus.exe")),
        "a474a6c6af7858c4b2e684a10a03761ddb6bfe8b3a6b4851044f23b2fb8a077f"),
    5: (os.environ.get("ORGPLUS5_INSTALLER", os.path.join(_ISO_DIR, "orgplus5.exe")),
        "951c3e45f6e0903e4cf3a9f882ea64caedd11ea7041d081b202e0af52f156c0f"),
}


def available(version: int) -> bool:
    return os.path.exists(INSTALLERS[version][0])


def _cabinet_start(data: bytes) -> int:
    """The offset of the first cabinet header: `MSCF`, a zero reserved field, version 1.3."""
    at = data.find(b"MSCF")
    while at >= 0:
        reserved, minor, major = struct.unpack_from("<I", data, at + 4)[0], data[at + 24], data[at + 25]
        if reserved == 0 and (major, minor) == (1, 3):
            return at
        at = data.find(b"MSCF", at + 1)
    raise ValueError("no cabinet in the installer")


def _installshield5(data: bytes) -> Iterator[Tuple[str, bytes]]:
    """The files in an InstallShield 5 cabinet (`ISc(`) that holds its own header, as unshield reads them.

    The common header gives the cabinet descriptor's offset. At descriptor + 0x0C is the file table's offset (from the
    descriptor), at + 0x1C the directory count and at + 0x28 the file count. The table is a u32 offset (from the
    table) for each directory name and then each file descriptor: name offset, directory index, u16 flags (4 =
    compressed, 8 = invalid), expanded size, compressed size, 20 bytes, data offset. A compressed file is a series of
    chunks, each a u16 length and raw deflate data."""
    if data[:4] != b"ISc(":
        raise ValueError("not an InstallShield cabinet")
    descriptor = struct.unpack_from("<I", data, 12)[0]
    table_offset = struct.unpack_from("<I", data, descriptor + 0x0C)[0]
    directories, files = struct.unpack_from("<I", data, descriptor + 0x1C)[0], struct.unpack_from("<I", data, descriptor + 0x28)[0]
    table = descriptor + table_offset
    offsets = struct.unpack_from(f"<{directories + files}I", data, table)

    def name_at(offset: int) -> str:
        return data[offset:data.index(0, offset)].decode("latin-1")

    names = [name_at(table + offsets[i]) for i in range(directories)]
    for i in range(files):
        at = table + offsets[directories + i]
        name_offset, directory, flags, expanded, compressed = struct.unpack_from("<IIHII", data, at)
        start = struct.unpack_from("<I", data, at + 0x26)[0]
        if flags & 8 or name_offset == 0 or table + name_offset >= len(data):
            continue
        if flags & 4:
            out, pos = bytearray(), start
            while pos < start + compressed:
                n = struct.unpack_from("<H", data, pos)[0]
                out += zlib.decompressobj(-15).decompress(data[pos + 2:pos + 2 + n])
                pos += 2 + n
        else:
            out = data[start:start + expanded]
        if len(out) != expanded:
            raise ValueError(f"{name_at(table + name_offset)}: {len(out)} bytes, not {expanded}")
        directory_name = names[directory].replace("\\", "/") if directory < len(names) else ""
        yield os.path.join(directory_name, name_at(table + name_offset)), bytes(out)


def directory(version: int) -> str:
    """The directory holding every file of OrgPlus `version` (4 or 5), unpacked the first time into Harness/.cache."""
    cache = os.path.join(CACHE_DIR, f"orgplus{version}")
    if os.path.isdir(cache):
        return cache
    installer, expected = INSTALLERS[version]
    if not os.path.exists(installer):
        raise RuntimeError(f"The OrgPlus {version} installer isn't at {installer}: set ORGPLUS{version}_INSTALLER")
    with open(installer, "rb") as f:
        data = f.read()
    digest = hashlib.sha256(data).hexdigest()
    if digest != expected:
        raise RuntimeError(f"{installer} has SHA-256 {digest}, not {expected}")
    _need_cabextract()
    with tempfile.TemporaryDirectory() as tmp:
        outer = os.path.join(tmp, "outer.cab")
        with open(outer, "wb") as f:
            f.write(data[_cabinet_start(data):])
        unpacked = os.path.join(tmp, "outer")
        # The cabinet is followed by a few kilobytes the self-extractor uses, which cabextract warns about.
        subprocess.run(["cabextract", "-q", "-d", unpacked, outer], check=True, stderr=subprocess.DEVNULL)
        staging = cache + ".tmp"
        shutil.rmtree(staging, ignore_errors=True)
        os.makedirs(staging)
        if version == 5:
            subprocess.run(["cabextract", "-q", "-d", staging, os.path.join(unpacked, "ORGPL.CAB")], check=True)
        else:
            with open(os.path.join(unpacked, "data1.cab"), "rb") as f:
                for name, content in _installshield5(f.read()):
                    target = os.path.join(staging, name)
                    os.makedirs(os.path.dirname(target), exist_ok=True)
                    with open(target, "wb") as out:
                        out.write(content)
        for name in os.listdir(unpacked):  # the installer's own files, such as OrgPlus 4.0's readme
            if not os.path.exists(os.path.join(staging, name)):
                shutil.move(os.path.join(unpacked, name), os.path.join(staging, name))
        os.replace(staging, cache)
    return cache


CHART_EXTENSIONS = (".opx", ".ops", ".opxt")


def charts(version: int) -> Dict[str, bytes]:
    """Every chart, style and template file the installer holds, by file name."""
    root = directory(version)
    found = {}
    for name in sorted(os.listdir(root)):
        if name.lower().endswith(CHART_EXTENSIONS):
            with open(os.path.join(root, name), "rb") as f:
                found[name] = f.read()
    return found


def path(version: int, name: str) -> str:
    """The path of one of the installer's files, such as `Opw32.exe` or `HCOpx5.dll`."""
    return os.path.join(directory(version), name)


def background(data: bytes) -> dict:
    """An OrgPlus 4 background from its section's joined 0x00A3 data: the key, then BGSCache_PersistMem's archive
    (docs/format/records/0x4016-backgrounds.md). Raises ValueError unless it ends exactly where the data does."""
    pos = 0

    def u32() -> int:
        nonlocal pos
        value = struct.unpack_from("<I", data, pos)[0]
        pos += 4
        return value

    def string() -> str:
        nonlocal pos
        n = data[pos]
        pos += 1
        if n == 0xFF:
            n = struct.unpack_from("<H", data, pos)[0]
            pos += 2
        text = data[pos:pos + n].decode("cp1252")
        pos += n
        return text

    def image() -> Optional[bytes]:
        nonlocal pos
        if u32() == 0:
            return None
        kind, n = u32(), u32()
        if kind != 1:
            raise ValueError(f"image format {kind}, not JPEG (1)")
        pos += n
        return data[pos - n:pos]

    found = {"key": u32(), "version": u32(), "style": u32(), "box_align": u32(), "solid": u32(),
             "gradient1": u32(), "gradient2": u32(), "gradient_type": u32(), "gradient_style": u32(),
             "variant": u32(), "texture_file": string(), "picture_file": string(), "aspect": u32(),
             "pattern": u32(), "picture": image(), "texture": image()}
    if pos != len(data):
        raise ValueError(f"{len(data) - pos} bytes after the background")
    return found


def document(chunks: bytes) -> Tuple[bytes, Optional[bytes], bytes]:
    """OrgPlus 5's document from its 0x4023 section's joined 0x00AA data, decompressed: the signature (b"ovx" or
    b"ov5"), the 48-byte header (None for "ov5") and the property stream (docs/format/records/0x4023-embedded-document.md)."""
    data = gzip.decompress(chunks)
    signature = data[:3]
    if signature == b"ov5":
        return signature, None, data[4:]
    if signature != b"ovx":
        raise ValueError(f"signature {data[:4]!r}")
    length = struct.unpack_from("<I", data, 48)[0]
    body = data[52:]
    if len(body) != length:
        raise ValueError(f"the header gives {length} bytes, but {len(body)} follow it")
    return signature, data[:48], body


class Object(NamedTuple):
    """An object of the property stream: its class, its id, its properties as (key, type, value), and those inside it."""
    kind: int
    id: int
    properties: List[tuple]
    children: List["Object"]

    def get(self, key: int):
        """The value of the first property with a key, or None."""
        return next((value for k, _, value in self.properties if k == key), None)

    def walk(self) -> Iterator["Object"]:
        yield self
        for child in self.children:
            yield from child.walk()


def project(stream: bytes) -> Tuple[Object, int]:
    """The project in an OrgPlus 5 property stream, and the length it takes (docs/format/property-stream.md)."""
    at = 0

    def raw(count: int) -> bytes:
        nonlocal at
        if not 0 <= count <= len(stream) - at:
            raise ValueError(f"the stream ends inside a value at 0x{at:X}")
        at += count
        return stream[at - count:at]

    def integer() -> int:
        first = raw(1)[0]
        if first >= 0xC0:
            return -1 - (first & 0x3F)
        if first >= 0x80:
            return (first & 0x3F) << 8 | raw(1)[0]
        return int.from_bytes(bytes([first]) + raw(3), "big") + 0x4000

    def value(kind: int):
        if kind == 10:
            return integer()
        if kind > 11:
            return None
        single = {0: "B", 2: "h", 4: "i", 6: "q", 8: "d"}
        if kind in single:
            return struct.unpack("<" + single[kind], raw(struct.calcsize(single[kind])))[0]
        data = raw(integer() + 64)
        if kind == 11:
            return data.decode("latin-1")
        if kind == 3:
            return data.decode("utf-16-le")
        if kind == 1:
            return data
        form = {5: "i", 7: "q", 9: "d"}[kind]
        return struct.unpack(f"<{len(data) // struct.calcsize(form)}{form}", data)

    open_objects: List[Object] = []
    while True:
        kind, number = integer(), integer()
        if (kind, number) == (-1, -1):
            closed = open_objects.pop()
            if not open_objects:
                return closed, at
            continue
        item = Object(kind, number, [], [])
        if open_objects:
            open_objects[-1].children.append(item)
        open_objects.append(item)
        while (tag := integer() + 63) != -1:
            item.properties.append((tag >> 4, tag & 15, value(tag & 15)))


def main(argv=None) -> int:
    argv = sys.argv[1:] if argv is None else argv
    if len(argv) != 2 or argv[0] not in ("4", "5"):
        print(__doc__)
        return 2
    root = directory(int(argv[0]))
    os.makedirs(argv[1], exist_ok=True)
    for name in sorted(os.listdir(root)):
        source = os.path.join(root, name)
        if os.path.isfile(source):
            shutil.copy(source, os.path.join(argv[1], name))
            print(f"{name:40} {os.path.getsize(source):9}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
