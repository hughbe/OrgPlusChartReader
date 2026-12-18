"""The group blocks as the program's open builds them, for the C# group builder's tests.

    python -m orgharness.opened OUT.json.gz CHART.opx ... [--embed] [--jobs N]
    python -m orgharness.opened fuzz DIR [--count N] [--seed S]   # charts of random texts and pictures to record

When the program opens a chart, the groups reader (0x48DE5F) and the open's later steps build a block for each group
(class 0x65) and the table of levels (class 100, id 0x68), and the open then sizes the boxes (0x43F494) and
lays the chart out (0x4375BE). Each case is one chart: its path relative to the repository, every group block as it
was when the first sizing started ("groups", base64 keyed by group id), the table of levels then ("levels"), each
box's text objects (class 0x66, "texts", keyed by box id, as the box text reader 0x48F171 left them), the
document's fields (object 100, 0x67, "fields", from 0x493749) and the title's texts (object 100, 0x66, "title").
At the first box measure (0x440DAD) it also keeps the sizing driver's text control as made ("control"), the
document's face map ("faces"), the program's font list ("fonts") and the blank text the driver read from the control
("blank"). It keeps the group blocks and the table of levels again when the open's sizing returns (0x49534E,
"sized", "sizedLevels") and when its layout returns (0x4953C3, "laid", "laidLevels", with its result "laidResult").
The chart is then drawn into a metafile, whole, and the first paint walk (0x42BA58) is kept: where it starts the top
group ("anchor", the document's +0x6E and +0x72), and in the order the walk calls them, the line painter for each group
(["L", group, x, y]) and the box painter for each box (["B", group, entry, x, y]), each with the group's origin.
The chart is then drawn again into areas that cut through it ("clipped": each "area", "anchor" and "walk").
The blocks are read from the emulator's table of moveable blocks, so
every group is there whether or not the sizing reads it. A chart the program refuses before it sizes the boxes is kept
as refused ("accepted" false, and no blocks). Each case also has the emulated day ("today"), which a date code shows. With --embed, each case also
holds the chart's bytes ("file"), for charts kept outside the repository, such as fuzzed ones.

`fuzz` writes charts to record: Samples/Lots.opx with a random font table (gaps, faces that aren't installed, character
sets), sometimes in the OEM code page, some fields made pictures (record 0x0012, kind 4), and each box's texts
replaced by random ones with random run properties (fonts, sizes, shadows, date codes, special text), or, in a picture
field, by a picture: pasted (0x0085, from Samples/Generated/Picture), imported (0x0081 and 0x0082) or of kind 1.
"""

from __future__ import annotations

import argparse
import base64
import datetime
import gzip
import json
import multiprocessing
import os
import random
import struct
import sys
from typing import List, Optional

from . import REPO_DIR, opx
from .measures import MEASURE, TEXTS_KIND, _control
from .rows import _b64, _block
from .sizing import LOOKUP, LOOKUP_RET, SIZE

# Where the open (0x49517E) comes back from the sizing driver and from the layout.
SIZED, LAID = 0x49534E, 0x4953C3
# The paint walk, the box painter (DrawPosition) and the line painter (CHFDrawPGLines); and the window origins the walk
# moves the DC's origin by (0x4379E0): the drawing's own, and the one set for the group being drawn.
WALK, PAINT_BOX, PAINT_LINES = 0x42BA58, 0x431EDC, 0x4347A6
DRAWING_ORIGIN, GROUP_ORIGIN = 0x52DE90, 0x52DDF0

GROUP_CLASS, LEVELS_CLASS, LEVELS_ID, FIELDS_ID, TITLE_ID = 0x65, 100, 0x68, 0x67, 0x66


class OpenedRecorder:
    """A probe (orgharness.app.OrgChart.open) that keeps every group block and the table of levels as they are when
    the first sizing starts."""

    def __init__(self):
        self.groups: Optional[dict] = None
        self.levels: Optional[str] = None
        self.texts: Optional[dict] = None
        self.fields: Optional[str] = None
        self.title: Optional[str] = None
        self.setup: Optional[dict] = None
        self.after: dict = {}
        self.today: Optional[datetime.date] = None
        self.duplicates = False
        self.lookups: list = []
        self.current: dict = {}
        self.painting = False
        self.walks = 0
        self.anchor: Optional[list] = None
        self.walk: list = []

    def start(self, emu) -> None:
        if not getattr(emu, "opened_hook", False):
            emu.opened_hook = True
            emu.watch(SIZE, lambda e: e.opened_recorder and e.opened_recorder._grab(e))
            emu.watch(LOOKUP, lambda e: e.opened_recorder and e.opened_recorder._lookup(e))
            emu.watch(LOOKUP_RET, lambda e: e.opened_recorder and e.opened_recorder._looked_up(e))
            emu.watch(MEASURE, lambda e: e.opened_recorder and e.opened_recorder._measure(e))
            emu.watch(SIZED, lambda e: e.opened_recorder and e.opened_recorder._after(e, "sized"))
            emu.watch(LAID, lambda e: e.opened_recorder and e.opened_recorder._after(e, "laid"))
            emu.watch(WALK, lambda e: e.opened_recorder and e.opened_recorder._walk(e))
            emu.watch(PAINT_BOX, lambda e: e.opened_recorder and e.opened_recorder._painted(e, "B"))
            emu.watch(PAINT_LINES, lambda e: e.opened_recorder and e.opened_recorder._painted(e, "L"))
        emu.opened_recorder = self

    def phase(self, name: str) -> None:
        self.painting = name == "metafile"

    def _walk(self, emu) -> None:
        """Counts the walks from the top group, whose parent's origin (the 7th and 8th arguments) is 0, 0, and keeps
        where the first starts."""
        if not self.painting:
            return
        esp = emu.reg("esp")
        x, y, px, py = (struct.unpack("<i", emu.uc.read_bytes(esp + 4 + 4 * i, 4))[0] for i in (4, 5, 6, 7))
        if px == 0 and py == 0:
            self.walks += 1
            if self.walks == 1:
                self.anchor = [x, y]

    def _painted(self, emu, kind: str) -> None:
        if not self.painting or self.walks != 1:
            return
        esp = emu.reg("esp")
        group = struct.unpack("<H", emu.uc.read_bytes(emu.u32(esp + 12), 2))[0]
        drawing = struct.unpack("<2i", emu.uc.read_bytes(DRAWING_ORIGIN, 8))
        window = struct.unpack("<2i", emu.uc.read_bytes(GROUP_ORIGIN, 8))
        x, y = drawing[0] - window[0], drawing[1] - window[1]
        self.walk.append([kind, group, emu.u32(esp + 16), x, y] if kind == "B" else [kind, group, x, y])

    def _lookup(self, emu) -> None:
        esp = emu.reg("esp")
        self.lookups.append((emu.u32(esp + 8), emu.u32(esp + 12), emu.u32(esp + 16)))

    def _looked_up(self, emu) -> None:
        """Keeps the handle the store last gave for each group: where the store keeps a copy of a block it is changing
        (0x47557C), that is the group's own block."""
        if not self.lookups:
            return
        kind, ident, out = self.lookups.pop()
        if emu.reg("eax") == 0 and kind in (GROUP_CLASS, TEXTS_KIND):
            self.current[kind, ident & 0xFFFF] = emu.u32(out)

    def _measure(self, emu) -> None:
        if self.setup is not None:
            return
        esp = emu.reg("esp")
        control, blank = emu.u32(esp + 4 + 4 * 7), emu.u32(esp + 4 + 4 * 8)
        self.setup = {**_control(emu, control), "blank": _b64(_block(emu, blank)) if blank else None}

    def stop(self, emu) -> None:
        from windowsharness.winapi import now_filetime

        self.today = (datetime.datetime(1601, 1, 1) + datetime.timedelta(microseconds=now_filetime(emu) // 10)).date()
        emu.opened_recorder = None

    def _after(self, emu, name: str) -> None:
        if name in self.after or self.groups is None:
            return
        groups, _, _, _, levels = self._snapshot(emu)
        self.after[name], self.after[name + "Levels"] = groups, levels
        if name == "laid":
            self.after["laidResult"] = emu.reg("eax")

    def _grab(self, emu) -> None:
        if self.groups is not None:
            return
        self.groups, self.texts, self.fields, self.title, self.levels = self._snapshot(emu)

    def _snapshot(self, emu):
        from windowsharness import winapi

        fields = title = levels = None
        found = {GROUP_CLASS: {}, TEXTS_KIND: {}}
        handles = {}
        for handle, (ptr, size, _, _) in winapi._live_handles(emu):
            if not ptr or size < 0x10:
                continue
            ident, kind = struct.unpack("<HH", emu.uc.read_bytes(ptr, 4))
            data = base64.b64encode(bytes(emu.uc.read_bytes(ptr, size))).decode()
            if kind == LEVELS_CLASS and ident == FIELDS_ID:
                fields = data
            elif kind == LEVELS_CLASS and ident == TITLE_ID:
                title = data
            elif (kind == GROUP_CLASS and size >= 0xC8) or (kind == TEXTS_KIND and size >= 0xAC):
                blocks = found[kind]
                if ident in blocks:
                    # The store keeps a copy of a block it is changing (0x47557C): the block is the one the store
                    # last gave for its id.
                    if self.current.get((kind, ident)) == handle:
                        blocks[ident] = data
                    elif self.current.get((kind, ident)) != handles[kind, ident]:
                        self.duplicates = True
                    continue
                handles[kind, ident] = handle
                blocks[ident] = data
            elif kind == LEVELS_CLASS and ident == LEVELS_ID:
                levels = data
        return found[GROUP_CLASS], found[TEXTS_KIND], fields, title, levels


def _record(path: str) -> Optional[dict]:
    from .app import WHOLE_CHART, OrgChart

    app = _record.app = getattr(_record, "app", None) or OrgChart()
    recorder = OpenedRecorder()
    with open(path, "rb") as f:
        data = f.read()
    try:
        verdict = app.open(data, probes=[recorder], metafile=True, area=WHOLE_CHART)
    except Exception as e:
        print(path, type(e).__name__, e, file=sys.stderr)
        return None
    chart = os.path.relpath(os.path.abspath(path), REPO_DIR)
    if recorder.groups is None and not verdict.accepted:
        return {"chart": chart, "accepted": False}
    if recorder.groups is None or recorder.duplicates:
        return None
    anchor, walk = recorder.anchor, recorder.walk
    clipped = _clipped(app, recorder) if anchor else []
    return {"chart": chart, "accepted": bool(verdict.accepted), "today": recorder.today.isoformat(),
            "groups": recorder.groups, "levels": recorder.levels, "texts": recorder.texts, "fields": recorder.fields,
            "title": recorder.title, **(recorder.setup or {}), **recorder.after,
            **({"anchor": anchor, "walk": walk, "clipped": clipped} if anchor else {})}


def _clipped(app, recorder: OpenedRecorder) -> list:
    """The paint walk again over areas that cut through the chart: the first page, and rectangles round the top
    group's stem, so the walk leaves out what is outside them and draws a group partly inside."""
    x, y = recorder.anchor
    found = []
    emu = app.emu
    for area in ((0, 0, 1224, 1584), (x - 150, y, x + 150, y + 120), (x - 600, y + 150, x + 40, y + 500),
                 (x + 10, y - 41, x + 900, y + 300)):
        recorder.walks, recorder.walk, recorder.painting = 0, [], True
        emu.opened_recorder = recorder
        try:
            app.render_metafile(area)
        finally:
            emu.opened_recorder = None
        found.append({"area": list(area), "anchor": recorder.anchor, "walk": recorder.walk})
    return found


FACES = ("Arial", "Times New Roman", "Courier New", "Wingdings", "Verdana", "Nonesuch", "Courier", "Symbol")


def _rec(ident: int, payload: bytes) -> "opx.Item":
    return opx.Item(id=ident, offset=0, payload=bytearray(payload))


def _section(ident: int, children: list) -> "opx.Item":
    return opx.Item(id=ident, offset=0, children=children)


def _style(prop: int, value: int, at: int = 0) -> "opx.Item":
    return _rec(0x61, struct.pack("<HIH", prop, value & 0xFFFFFFFF, at))


def _text(rng: random.Random, oem: bool) -> list:
    """A field's text and its style section, with run properties at random characters."""
    length = rng.choice((0, 1, 2, 5, 12, 40))
    alphabet = b"abc XYZ,.-" + (bytes(range(0x80, 0x100)) if oem or rng.random() < 0.3 else b"")
    text = bytes(rng.choice(alphabet) for _ in range(length))
    styles = [_style(6, rng.choice((0, 1))), _style(7, rng.choice((0, 1, 2, 6)))]
    if rng.random() < 0.2:
        styles.append(_style(5, 1))
    for _ in range(rng.choice((0, 1, 2, 4))):
        at = rng.randrange(0, length + 2)
        prop = rng.choice((1, 2, 3, 4, 9, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x14, 0x15, 0x16, 0x17, 0x10))
        value = {1: rng.randrange(8), 2: rng.randrange(8), 4: ord("%") | rng.choice(b"12345x") << 8,
                 9: rng.choice((6, 10, 14, 30)), 0x0E: rng.choice((0, 1, 2, 7, 8, 5)),
                 0x0C: rng.choice((-3, 0, 2)), 0x0D: rng.choice((-3, 0, 2))}.get(prop, rng.randrange(1 << 24))
        styles.append(_style(prop, value, at))
    return [_rec(0x60, text + b"\0"), _section(0x4010, styles)]


def _pictures():
    """The pasted pictures' 0x0080 and 0x0085 records."""
    found = []
    for name in ("Paste1Bit", "Paste8Bit"):
        with open(os.path.join(REPO_DIR, "Samples", "Generated", "Picture", name + ".opx"), "rb") as f:
            tree = opx.parse(f.read())
        found.append((bytes(tree.find(0x80)[0].payload), [bytes(i.payload) for i in tree.find(0x85)]))
    return found


def _picture(rng: random.Random, pasted) -> list:
    size = _rec(0x80, struct.pack("<H8I3H", 40, *(rng.choice((50, 84, 300)) for _ in range(2)), 0, 0, 0, 0, 0, 0, 1, 0, 0))
    choice = rng.randrange(5)
    if choice == 0:
        picture, chunks = rng.choice(pasted)
        return [_rec(0x80, picture)] + [_rec(0x85, c) for c in chunks]
    if choice == 1:
        # One pasted picture in two chunks.
        _, chunks = rng.choice(pasted)
        data = chunks[0][16:]
        half = len(data) // 2
        first = struct.pack("<4H4h", 1, half, 2, 0, 0, 0, 0, 0) + data[:half]
        second = struct.pack("<4H4h", 1, len(data) - half, 0, 0, 0, 0, 0, 0) + data[half:]
        return [size, _rec(0x85, first), _rec(0x85, second)]
    if choice == 2:
        # Kind 1, a metafile, its size from the rectangle.
        data = bytes(rng.randrange(256) for _ in range(rng.choice((10, 101))))
        return [size, _rec(0x85, struct.pack("<4H4h", 1, len(data), 1, 1, 0, 0, rng.choice((40, 200)), 30) + data)]
    if choice == 3:
        # An imported 1-bit bitmap, 8 by 2: a header with its palette and two chunks of one row each.
        info = struct.pack("<IiiHHIIiiII", 40, 8, 2, 1, 1, 0, 8, 0, 0, 2, 2) + bytes((0, 0, 0, 0, 255, 255, 255, 0))
        start = info + bytes(14)
        palette = struct.pack("<HH", 0x300, 2) + bytes((0, 0, 0, 0, 255, 255, 255, 0))
        header = struct.pack("<8HI", 1, len(start), 2, 0, 2, 8, 1, 2, 8) + palette.ljust(1032, b"\0") + start
        rows = [_rec(0x82, struct.pack("<3HIH", 1 - i, 1, 8, 4, 4) + bytes((0xF0, 0, 0, 0))) for i in range(2)]
        return [size, _rec(0x81, header)] + rows
    return [size]


def fuzz(out_dir: str, count: int, seed: int) -> None:
    """Writes `count` charts of random texts and pictures (see the module's docstring)."""
    with open(os.path.join(REPO_DIR, "Samples", "Lots.opx"), "rb") as f:
        base = f.read()
    pasted = _pictures()
    rng = random.Random(seed)
    os.makedirs(out_dir, exist_ok=True)
    for n in range(count):
        tree = opx.parse(base)
        fonts = tree.find(0x400B)[0]
        indexes = rng.sample(range(8), rng.randrange(1, 6))
        fonts.children = [r for i in indexes for r in (_rec(0x9C, struct.pack("<HH", i, rng.choice((0, 0, 2, 0xA1)))),
                                                       _rec(0x25, struct.pack("<H", i) + rng.choice(FACES).encode() + b"\0"))]
        oem = rng.random() < 0.2
        if oem:
            body = tree.find(0x20)[0]
            body.payload[14:16] = b"\0\0"
        definitions = [i for i in tree.find(0x12)]
        kinds = []
        for item in definitions:
            if rng.random() < 0.3:
                item.payload[0:2] = struct.pack("<H", 4)
            kinds.append(struct.unpack_from("<H", item.payload)[0])
        boxes = tree.find(0x4008)[1:]
        for box in boxes:
            parts = []
            for field in range(len(kinds) + rng.choice((0, 0, 1))):
                if rng.random() < 0.15:
                    continue
                parts.append(_rec(0x11, struct.pack("<H", field)))
                if field < len(kinds) and kinds[field] == 4 and rng.random() < 0.9:
                    parts += _picture(rng, pasted)
                else:
                    parts += _text(rng, oem)
            box.children = parts
        with open(os.path.join(out_dir, f"texts_{seed}_{n:05}.opx"), "wb") as f:
            f.write(opx.fix_footer(opx.serialize(tree)))


def main(argv=None) -> int:
    argv = sys.argv[1:] if argv is None else argv
    if argv[:1] == ["fuzz"]:
        f = argparse.ArgumentParser(prog="python -m orgharness.opened fuzz")
        f.add_argument("dir")
        f.add_argument("--count", type=int, default=1000)
        f.add_argument("--seed", type=int, default=1)
        a = f.parse_args(argv[1:])
        fuzz(a.dir, a.count, a.seed)
        return 0
    p = argparse.ArgumentParser(prog="python -m orgharness.opened")
    p.add_argument("out")
    p.add_argument("charts", nargs="+", help="charts, or @FILE for a file listing them")
    p.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 2) - 1))
    p.add_argument("--embed", action="store_true", help="keep each chart's bytes in its case")
    a = p.parse_args(argv)
    charts: List[str] = []
    for m in a.charts:
        if m.startswith("@"):
            with open(m[1:]) as f:
                charts += [line.strip() for line in f if line.strip()]
        else:
            charts.append(m)
    cases, reported = [], 0
    with multiprocessing.get_context("spawn").Pool(a.jobs) as pool:
        for done, case in enumerate(pool.imap(_record, charts, chunksize=4), 1):
            if case is not None:
                if a.embed:
                    with open(os.path.join(REPO_DIR, case["chart"]), "rb") as f:
                        case["file"] = base64.b64encode(f.read()).decode()
                cases.append(case)
            if done * 20 // len(charts) > reported:
                reported = done * 20 // len(charts)
                print(f"{done}/{len(charts)} charts ({100 * done // len(charts)}%)", file=sys.stderr, flush=True)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    refused = sum(not c["accepted"] for c in cases)
    print(f"{len(cases)} charts ({refused} refused), {sum(len(c.get('groups') or ()) for c in cases)} groups")
    return 0


if __name__ == "__main__":
    sys.exit(main())
