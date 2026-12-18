"""orgharness.dib decodes bitmaps as Windows does: bottom row first unless the height is negative, colour tables of
biClrUsed entries or 2 ** bits, and run-length encoding."""

import struct

from orgharness import dib


def _bmp(width, height, bits, pixels, table=b"", compression=0, used=0):
    header = struct.pack("<IiiHHIIiiII", 40, width, height, 1, bits, compression, len(pixels), 0, 0, used, 0)
    offset = 14 + len(header) + len(table)
    return b"BM" + struct.pack("<IHHI", offset + len(pixels), 0, 0, offset) + header + table + pixels


def test_24_bit_rows_are_stored_bottom_first_in_blue_green_red():
    # 2 x 2: the bottom row red, green; the top row blue, white; each row padded to 4 bytes
    pixels = bytes([0, 0, 255, 0, 255, 0]) + b"\0\0" + bytes([255, 0, 0, 255, 255, 255]) + b"\0\0"
    assert dib.decode(_bmp(2, 2, 24, pixels)) == (2, 2, bytes([0, 0, 255, 255, 255, 255, 255, 0, 0, 0, 255, 0]))


def test_a_negative_height_stores_the_top_row_first():
    pixels = bytes([0, 0, 255]) + b"\0" + bytes([255, 0, 0]) + b"\0"
    assert dib.decode(_bmp(1, -2, 24, pixels)) == (1, 2, bytes([255, 0, 0, 0, 0, 255]))


def test_an_index_past_the_table_is_black():
    table = bytes([0, 0, 255, 0, 0, 255, 0, 0])  # 2 entries: red, green
    pixels = bytes([0x02, 0, 0, 0])  # one 8-bit row: index 2, past the table
    assert dib.decode(_bmp(1, 1, 8, pixels, table, used=2)) == (1, 1, bytes([0, 0, 0]))


def test_rle8_runs_and_absolute_runs():
    table = b"".join(bytes([i, i, i, 0]) for i in range(256))
    # a run of 2 of colour 7, an absolute run of 3 (padded to even), end of line; then end of bitmap
    data = bytes([2, 7, 0, 3, 1, 2, 3, 0, 0, 0, 0, 1])
    width, height, rgb = dib.decode(_bmp(5, 1, 8, data, table, compression=1))
    assert (width, height) == (5, 1)
    assert rgb == bytes(sum(([v] * 3 for v in (7, 7, 1, 2, 3)), []))


def test_the_digest_depends_on_the_pixels_and_the_size():
    a = _bmp(1, 1, 24, bytes([1, 2, 3, 0]))
    assert dib.digest(a) == dib.digest(a) and len(dib.digest(a)) == 16
    assert dib.digest(a) != dib.digest(_bmp(1, 1, 24, bytes([1, 2, 4, 0])))
