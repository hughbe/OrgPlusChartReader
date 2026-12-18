"""Windows device-independent bitmaps decoded as Windows decodes them, to compare what a program drew with what a
renderer of our own draws without comparing their bytes.

    width, height, rgb = decode(bmp)   # rgb: the rows top down, three bytes a pixel
    digest(bmp)                        # a short hash of the size and the pixels

`bmp` is a .BMP file, as windowsharness logs a StretchDIBits call: a 14-byte file header whose offset gives where the
pixels start, then the BITMAPINFOHEADER and its colour table. Uncompressed bitmaps of 1, 4, 8, 16, 24 and 32 bits are
read, and run-length encoded ones of 4 and 8 bits (BI_RLE4, BI_RLE8).
"""

import hashlib
import struct
from typing import Tuple

BI_RGB, BI_RLE8, BI_RLE4 = 0, 1, 2


def decode(bmp: bytes) -> Tuple[int, int, bytes]:
    offset = struct.unpack_from("<I", bmp, 10)[0]
    size, width, height, _, bpp, compression, image, _, _, used = struct.unpack_from("<IiiHHIIiiI", bmp, 14)
    rows, top_down = abs(height), height < 0
    table = 14 + size
    count = used or (1 << bpp if bpp <= 8 else 0)
    colours = [tuple(bmp[table + 4 * i + 2 - k] for k in range(3)) for i in range(count)
               if table + 4 * i + 4 <= offset]
    pixels = memoryview(bmp)[offset:]
    out = bytearray(3 * width * rows)

    def put(x, y, rgb):  # y counted in the file's order
        if 0 <= x < width and 0 <= y < rows:
            row = y if top_down else rows - 1 - y
            out[3 * (row * width + x):3 * (row * width + x) + 3] = bytes(rgb)

    def colour(i):
        return colours[i] if i < len(colours) else (0, 0, 0)

    if compression == BI_RGB:
        stride = (width * bpp + 31) // 32 * 4
        for y in range(rows):
            line = pixels[y * stride:(y + 1) * stride]
            for x in range(width):
                if bpp in (1, 4, 8):
                    bit = x * bpp
                    v = (line[bit // 8] >> (8 - bpp - bit % 8)) & ((1 << bpp) - 1) if bit // 8 < len(line) else 0
                    put(x, y, colour(v))
                elif bpp == 16:
                    v = struct.unpack_from("<H", line, 2 * x)[0] if 2 * x + 2 <= len(line) else 0
                    put(x, y, tuple(((v >> s) & 31) * 255 // 31 for s in (10, 5, 0)))
                elif bpp in (24, 32):
                    n = bpp // 8
                    b, g, r = (line[n * x:n * x + 3].tolist() + [0, 0, 0])[:3]
                    put(x, y, (r, g, b))
    elif compression in (BI_RLE8, BI_RLE4):
        x = y = at = 0
        while at + 1 < len(pixels):
            n, v = pixels[at], pixels[at + 1]
            at += 2
            if n:
                for k in range(n):
                    put(x, y, colour(v if compression == BI_RLE8 else (v >> 4 if k % 2 == 0 else v & 15)))
                    x += 1
            elif v == 0:
                x, y = 0, y + 1
            elif v == 1:
                break
            elif v == 2:
                x, y = x + pixels[at], y + pixels[at + 1]
                at += 2
            else:
                for k in range(v):
                    i = pixels[at + k] if compression == BI_RLE8 else (pixels[at + k // 2] >> 4 if k % 2 == 0 else pixels[at + k // 2] & 15)
                    put(x, y, colour(i))
                    x += 1
                used_bytes = v if compression == BI_RLE8 else (v + 1) // 2
                at += used_bytes + (used_bytes & 1)
    else:
        raise ValueError(f"compression {compression} isn't decoded")
    return width, rows, bytes(out)


def digest(bmp: bytes) -> str:
    """The first 16 hex digits of the SHA-1 of "WIDTHxHEIGHT:" and the pixels as decode gives them."""
    width, height, rgb = decode(bmp)
    return hashlib.sha1(f"{width}x{height}:".encode() + rgb).hexdigest()[:16]
