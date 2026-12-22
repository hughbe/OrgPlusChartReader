"""The experiments behind the findings in docs/, kept so they can be run again.

Each test changes a sample the way the experiment did and checks what the
program does with it: what it draws (the printed, metafile output), what it
saves, or what its dialogs offer.
"""

import base64
import os
import struct

import pytest

from orgharness import generate, goldens, mutate, opx, orgplus3, orgplus45, trees
from orgharness.app import OrgChart
from orgharness.probes import ReadTrace
from orgharness.scene import Scene
from orgharness.ui import UI

from conftest import REPO, read

ONE_BOX = os.path.join(REPO, "Samples", "Layout", "OneBox.opx")
LOTS = os.path.join(REPO, "Samples", "Lots.opx")
SHADOW = os.path.join(REPO, "Samples", "Shadow", "ShadowBottom.opx")
LINE = os.path.join(REPO, "Samples", "Generated", "Draw", "LineStraight.opx")


@pytest.fixture(scope="module")
def chart():
    return OrgChart()


def _sections(tree):
    """Every section with the path of section ids leading to it."""
    found = []

    def walk(item, path):
        for child in item.children:
            if child.is_section:
                found.append((child, path + [child.id]))
                walk(child, path + [child.id])

    walk(tree.root, [])
    return found


def _flat(item):
    """Every record and section below item, in file order."""
    for child in item.children:
        yield child
        if child.is_section:
            yield from _flat(child)


def _insert_after(section, after_id, record_id, payload):
    index = next(i for i, child in enumerate(section.children) if child.id == after_id) + 1
    section.children.insert(index, opx.Item(id=record_id, offset=0, payload=bytearray(payload)))


def _canvas(tree):
    return next(s for s, path in _sections(tree) if path[-1] == 0x4003)


def _texts(verdict):
    return [call[2][1].decode("cp1252") for call in verdict.drawing["metafile"] if call[0] == "Text"]


# Name formats (docs/format/name-formats.md)


def _named(name, fmt):
    """OneBox with its Name field holding `name` and drawn in name format `fmt`."""
    tree = opx.parse(read(ONE_BOX))
    sections = _sections(tree)
    fields = next(s for s, path in sections if path[-1] == 0x4008 and 0x4007 in path)
    next(c for c in fields.children if c.id == 0x0060).payload = bytearray(name.encode("cp1252") + b"\0")
    style = next(s for s, path in sections if path[-2:] == [0x4008, 0x4010] and 0x4007 in path)
    style.children.append(opx.Item(id=0x0061, offset=0, payload=bytearray(struct.pack("<HHI", 8, fmt, 0))))
    definitions = next(s for s, path in sections if path[-1] == 0x4008 and 0x4005 in path)
    next(c for c in definitions.children if c.id == 0x0012).payload[0:2] = struct.pack("<H", 1)
    return opx.serialize(tree)


@pytest.mark.parametrize("name, fmt, shown", [
    ("Ludwig van Beethoven", 2, "Ludwig van Beethoven"),
    ("Ludwig van Beethoven", 4, "L. van Beethoven"),
    ("Ludwig van Beethoven", 7, "van Beethoven"),
    ("Ludwig van Beethoven", 15, "van Beethoven, Ludwig"),
    ("Ludwig van Beethoven", 18, "van Beethoven, L."),
    ("Anna Van Dyke Smith", 2, "Anna V. Smith"),
    ("Mary\\Ann\\ Lee", 2, "Mary Lee"),
    ("Mary \\Ann Lee\\", 15, "Ann Lee, Mary"),
    ("John Quincy Public, Jr.", 2, "John Q. Public, Jr."),
    # The rules the formatter's code gives (docs/format/name-formats.md)
    ("1st 2nd 3rd", 4, "s. 3rd"),  # an initial is the first letter
    ("\xc9lodie Durand", 4, "l. Durand"),  # E9 isn't a letter to it
    ("Hans M\xfcller", 8, "Hans M\xfcLLER"),  # capitals: a to z only
    ("Ann St.John Smith", 7, "St.John Smith"),  # "St." needs no space after it
    ("Ann Vander Berg", 7, "Vander Berg"),
    ("Ann D/ Lee", 7, "D/ Lee"),
    ("John Quincy Public, Jr.", 29, "John Quincy Public, Jr."),  # above 28: none
    # Its slips: a middle after a comma runs one character past the name, onto what it has added
    ("A, B, C", 1, "B  CB A"),
    ("II, Jr.", 1, "II  Jr.I"),
])
def test_name_formats_are_applied_when_drawn(chart, name, fmt, shown):
    verdict = chart.open(_named(name, fmt), metafile=True)
    assert verdict.accepted
    assert shown in _texts(verdict)


@pytest.mark.parametrize("name", ["  V", "Lee, " + "Abcdefghijklmnopqrstuvwxyz" * 2 + " Kim"])
def test_a_middle_of_negative_length_crashes_the_program_in_a_format_that_copies_it(chart, name):
    """docs/format/name-formats.md#slips: the middle starts one character after the first word and ends where the first
    name does; when that is before it, format 1 copies the selection backwards and reads bad memory."""
    verdict = chart.open(_named(name, 1), metafile=True)
    assert verdict.error is not None and "0x00522272" in str(verdict.error)
    assert chart.open(_named(name, 4), metafile=True).error is None  # as an initial it is left out


def test_a_name_formats_separators_take_the_run_before_them(chart):
    """docs/format/name-formats.md#step-2-rebuild-it: "Public" at 18 points is followed by ", " at 18 points, "Q" in
    bold by "." in bold; neighbouring runs of one format merge."""
    from orgharness.textcontrol import TextControlRecorder

    recorder = TextControlRecorder()
    chart.open(read(os.path.join(REPO, "Samples", "Generated", "Text", "NameFormatRunsCapitals.opx")), probes=[recorder])
    shown = {}
    for case in recorder.cases:
        if case.get("format") == 23:
            data = base64.b64decode(case["object"])
            runs, lines, length = struct.unpack_from("<3i", data, 0x10)
            at = 0x50 + 0x30 * lines
            text = data[at + 0x50 * runs:at + 0x50 * runs + length]
            shown[text] = [struct.unpack_from("<iii", data, at + 0x50 * r)[1:3] + struct.unpack_from("<i", data, at + 0x50 * r + 0x30)
                           for r in range(runs)]
    # (size, style, length) of each run
    assert shown[b"PUBLIC, John Q., Jr."] == [(18, 0, 8), (14, 0, 5), (14, 1, 2), (14, 0, 5)]
    assert shown[b"VAN BEETHOVEN, Ludwig"] == [(14, 2, 4), (14, 0, 17)]


def _generated_text(chart, name):
    return Scene.of(chart.open(read(os.path.join(REPO, "Samples", "Generated", "Text", name)), metafile=True))


def _at(scene, text):
    return sorted((t.x, t.y) for t in scene.text_at(text))


def test_a_field_label_starts_its_line_and_the_text_is_aligned_after_it(chart):
    """docs/rendering/text.md#field-labels: "Name: " at the left inset (202 + 9), the name in the rest of the line; the
    widest label and text widen the box. An empty field's row has no height, so its label is drawn where the next row
    would start, below the box, and the two comments' labels on top of each other."""
    scene = _generated_text(chart, "FieldLabelsTree.opx")
    assert (202, 216, 600, 300) in scene.boxes
    assert (211, 250) in _at(scene, "Name: ") and (302, 250) in _at(scene, "Ludwig van Beethoven")
    assert (211, 283) in _at(scene, "Title: ") and (370, 283) in _at(scene, "Composer")  # centred after the label
    assert (211, 316) in _at(scene, "Comment 1: ") and (211, 316) in _at(scene, "Comment 2: ")


def test_a_field_label_on_a_line_of_several_starts_its_fields_share(chart):
    scene = _generated_text(chart, "FieldLabelsRow.opx")
    assert (442, 217) in _at(scene, "Name: ") and (823, 217) in _at(scene, "Title: ")


def test_a_field_label_is_in_the_font_of_its_fields_first_run(chart):
    scene = _generated_text(chart, "FieldLabelsRuns.opx")
    fonts = {(t.x, t.y): (t.font["height"], t.font["weight"]) for t in scene.text_at("Name: ")}
    assert fonts[(370, 128)] == (-36, 400)  # the name at 18 points
    assert fonts[(200, 260)] == (-28, 700)  # "Ludwig" bold
    assert (633, 282) in _at(scene, "Title: ")  # "Painter" at 8 points: its label too


@pytest.mark.parametrize("name, label", [
    ("FieldLabelsShadow.opx", [(205, 256), (208, 258)]),  # the label, then its shadow 3 across and 2 down
    ("FieldLabelsShadowLeft.opx", [(208, 256), (211, 258)]),  # the shadow 3 left and 2 up: the label 3 right of the inset
    ("FieldLabelsShadow3D.opx", [(205, 262), (206, 263), (207, 264), (208, 265), (209, 266)]),  # 2 right of the inset
])
def test_a_field_label_has_its_fields_text_shadow(chart, name, label):
    """docs/rendering/text.md#field-labels: drawn with the shadow, right of the room the shadow takes left of it."""
    scene = _generated_text(chart, name)
    assert [p for p in _at(scene, "Name: ") if p[0] < 400 and p[1] > 200] == label


def test_names_are_stored_as_typed(chart):
    saved = chart.open(_named("John Quincy Public, Jr.", 2), save=True).saved
    names = [bytes(r.payload) for r in opx.parse(saved).find(0x0060)]
    assert b"John Quincy Public, Jr.\0" in names
    assert "John Q. Public, Jr." in _texts(chart.open(saved, metafile=True))


# Unused fields


@pytest.mark.parametrize("field", ["0x0021:2:u16", "0x0022:6:u16"])
def test_unused_fields_change_nothing_and_are_written_as_zero(chart, field):
    data = read(LOTS)
    base = chart.open(data, metafile=True)
    for value in (1, 0x1234, 0xFFFF):
        verdict = chart.open(mutate.edit(data, [f"set={field}={value}"]), metafile=True, save=True)
        assert verdict.drawing["metafile"] == base.drawing["metafile"]
        record, offset, _ = field.split(":")
        payload = opx.parse(verdict.saved).find(int(record, 16))[0].payload
        assert payload[int(offset):int(offset) + 2] == b"\0\0"


# 0x0092 offset 12: the shadow's highlight colour


def _outline_colours(chart, shadow_type):
    data = mutate.edit(read(SHADOW), [f"set=0x0092#1:2:u16={shadow_type}",
                                      "set=0x0092#1:8:hex=00ff00", "set=0x0092#1:12:hex=0000ff"])
    lines = {}
    for call in chart.open(data, metafile=True).drawing["metafile"]:
        if call[0] == "Line":
            lines.setdefault(call[2][2]["colour"] & 0xFFFFFF, []).append((call[2][0], call[2][1]))
    return lines


def test_shadow_highlight_colours_the_outline_away_from_the_shadow(chart):
    # Type 5: the shadow colour (offset 8) one unit towards (-h, -v), the highlight (offset 12) one unit the other way.
    lines = _outline_colours(chart, 5)
    assert ((4, 4), (160, 4)) in lines[0x00FF00]
    assert ((6, 6), (162, 6)) in lines[0xFF0000]


def test_shadow_type_6_swaps_the_two_colours(chart):
    lines = _outline_colours(chart, 6)
    assert ((4, 4), (160, 4)) in lines[0xFF0000]
    assert ((6, 6), (162, 6)) in lines[0x00FF00]


# Text-style property 0x01 bit 2: underline


def test_underline_is_drawn_and_kept_on_save(chart):
    tree = opx.parse(read(ONE_BOX))
    style = next(s for s, path in _sections(tree) if path[-2:] == [0x4008, 0x4010] and 0x4007 in path)
    style.children.append(opx.Item(id=0x0061, offset=0, payload=bytearray(struct.pack("<HHI", 1, 4 | 1, 0))))
    saved = chart.open(opx.serialize(tree), save=True).saved
    verdict = chart.open(saved, metafile=True)
    font = next(call[2][2] for call in verdict.drawing["metafile"] if call[0] == "Text" and call[2][1] == b"Name")
    assert (font["weight"], font["underline"]) == (700, 1)


# 0x0094 arrowheads


def _arrowed_line(thickness):
    tree = opx.parse(read(LINE))
    line = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    _insert_after(line, 0x0083, 0x0094, struct.pack("<7H", 14, 0, 0, 0, 1, 0, 0))  # end 1
    _insert_after(line, 0x0083, 0x0056, struct.pack("<5HI", 14, 1, thickness, 0, 0, 0)[:14])
    return opx.serialize(tree)


def _heads(verdict):
    return [call[2][0] for call in verdict.drawing["metafile"] if call[0] == "Polygon" and len(call[2][0]) == 3]


def test_arrowhead_is_a_triangle_the_line_stops_inside(chart):
    verdict = chart.open(_arrowed_line(2), metafile=True, save=True)
    assert _heads(verdict) == [((490, 300), (482, 305), (482, 295))]
    lines = [(c[2][0], c[2][1]) for c in verdict.drawing["metafile"] if c[0] == "Line" and c[2][0][1] == 300]
    assert lines == [((190, 300), (485, 300))]
    assert len(opx.parse(verdict.saved).find(0x0094)) == 1


@pytest.mark.parametrize("thickness, head", [
    (1, ((490, 299), (482, 304), (482, 294))),  # thin lines get the head of thickness 2
    (4, ((490, 301), (473, 311), (473, 291))),
    (8, ((490, 303), (456, 323), (456, 283))),
])
def test_arrowhead_grows_with_the_line(chart, thickness, head):
    assert _heads(chart.open(_arrowed_line(thickness), metafile=True)) == [head]


# 0x0090 palette and 0x0091 embedded size


def _with_canvas_record(record_id, payload):
    tree = opx.parse(read(ONE_BOX))
    _insert_after(_canvas(tree), 0x0020, record_id, payload)
    return opx.serialize(tree)


def _fill_after_top_left_swatch(chart, data):
    assert chart.open(data).accepted
    ui = UI(chart)
    ui.command(1101)  # select all
    ui.answer("ColorDlgName", generate._pick(0, 0))
    ui.command(511)  # Boxes > Color...
    ui.restore_view()
    saved = opx.parse(chart.save())
    return bytes(saved.find(0x0051)[0].payload[28:31]), saved.find(0x0090)


def test_palette_gives_the_colour_dialogs_first_swatch(chart):
    entries = [bytes([0x12, 0x34, 0x56, 0])] + [bytes([0x80, 0, 0, 0])] * 15
    data = _with_canvas_record(0x0090, struct.pack("<HH", 4 + 4 * 16, 16) + b"".join(entries))
    fill, palette = _fill_after_top_left_swatch(chart, data)
    assert fill == bytes([0x12, 0x34, 0x56])
    assert len(palette) == 1 and bytes(palette[0].payload[4:8]) == entries[0]


def test_palette_comes_first_in_the_colour_dialog(chart):
    # The swatch control fits its grid to its size: nine to a row, the palette's entries first, then the standard
    # colours (whose first is dark red, 0x000080 as GDI gives it).
    from windowsharness import user32

    entries = [bytes([0x80, 0, 0, 0])] * 16
    entries[8], entries[15] = bytes([0x12, 0x34, 0x56, 0]), bytes([0x65, 0x43, 0x21, 0])
    assert chart.open(_with_canvas_record(0x0090, struct.pack("<HH", 4 + 4 * 16, 16) + b"".join(entries))).accepted
    seen = []

    def script(d):
        emu = d.emu
        start = len(emu.gdi_log)
        user32.send(emu, user32.GetDlgItem(emu, d.hwnd, 1023), 0x000F, 0, 0)
        seen.extend((a[0], a[1]["colour"] & 0xFFFFFF) for name, _, a, _ in emu.gdi_log[start:] if name == "FillRect")
        d.cancel()

    ui = UI(chart)
    ui.command(1101)
    ui.answer("ColorDlgName", script)
    ui.command(511)
    swatches = seen[1:]
    assert swatches[8] == ((155, 3, 169, 14), 0x345612) and swatches[15] == ((117, 19, 131, 30), 0x432165)  # RBG4
    assert swatches[16] == ((3, 40, 17, 51), 0x000080) and len(swatches) == 33


def test_palette_is_not_written_for_a_chart_without_one(chart):
    fill, palette = _fill_after_top_left_swatch(chart, read(ONE_BOX))
    assert fill == bytes([0x80, 0, 0]) and palette == []


def test_embedded_size_is_unused_and_dropped(chart):
    base = chart.open(_with_canvas_record(0x0091, struct.pack("<3H", 6, 0, 0)), metafile=True)
    verdict = chart.open(_with_canvas_record(0x0091, struct.pack("<3H", 6, 720, 540)), metafile=True, save=True)
    assert verdict.accepted
    assert verdict.drawing["metafile"] == base.drawing["metafile"]
    assert opx.parse(verdict.saved).find(0x0091) == []


# Pictures


def test_pasted_bitmap_is_saved_as_a_picture(chart):
    recipe = next(r for r in generate.RECIPES if r.name == "Picture/Paste8Bit")
    result = generate.make(chart, recipe)
    assert "error" not in result
    pictures = opx.parse(result["saved"]).find(0x0085)
    assert pictures
    dib = generate._dib(64, 32, 8)
    assert dib[:40] in b"".join(bytes(p.payload) for p in pictures)


@pytest.mark.parametrize("bpp, palette", [(24, False), (8, True), (1, False)])
def test_a_pasted_cf_bitmap_is_saved_as_a_bitmap_with_a_palette(chart, bpp, palette):
    """With CF_BITMAP and no CF_DIB or CF_METAFILEPICT on the clipboard, Paste turns the bitmap into a DIB of its
    own depth with GetDIBits (0x460080) and makes a picture shape of type 6 holding 0x0081 and 0x0082, as a .BMP
    import is stored. The colour table comes from CF_PALETTE, which the routine selects before it asks."""
    recipe = next(r for r in generate.RECIPES if r.name == f"Picture/PasteBitmap{bpp}")
    result = generate.make(chart, recipe)
    assert "error" not in result
    tree = opx.parse(result["saved"])
    assert not tree.find(0x0085)
    assert struct.unpack_from("<H", tree.find(0x0083)[0].payload, 2)[0] == 6
    dib = generate._dib(64, 32, bpp, generate.BLACK_WHITE if bpp == 1 else None)
    colours = {1: 2, 8: 256}.get(bpp, 0)
    (header,), chunks = tree.find(0x0081), tree.find(0x0082)
    h = bytes(header.payload)
    pid, length, count, _, height, width, rows, ncolours, total = struct.unpack_from("<HHHHHHHHI", h, 0)
    assert (count, height, width, rows, ncolours, total) == (1, 32, 64, 32, colours, len(dib) - 40 - 4 * colours)
    data = h[0x41C:0x41C + length]
    # the header as GetDIBits filled it (no resolution), the colour table, then 3 zero bytes
    assert length == 40 + 4 * colours + 3 and data[-3:] == bytes(3)
    assert data[:40] == dib[:24] + bytes(16) and data[40:40 + 4 * colours] == dib[40:40 + 4 * colours]
    assert struct.unpack_from("<HH", h, 20) == (0x300, colours)
    assert bytes(chunks[0].payload)[12:] == dib[40 + 4 * colours:]
    # the shape and its size are a CF_DIB paste's
    same = opx.parse(read(os.path.join(REPO, "Samples", "Generated", "Picture", "Paste24Bit.opx")))
    assert bytes(tree.find(0x0080)[0].payload) == bytes(same.find(0x0080)[0].payload)


def test_paste_takes_cf_dib_before_cf_bitmap(chart):
    """0x46271C, Edit > Paste on the chart, asks for CF_BITMAP only when the clipboard has no CF_DIB."""
    def step(ui):
        ui.set_clipboard_bitmap(generate._dib(64, 32, 24), 24)
        ui.set_clipboard(8, generate._dib(64, 32, 24))
        ui.command(205)
    step.__doc__ = "paste with CF_DIB and CF_BITMAP on the clipboard"
    result = generate.make(chart, generate.Recipe("Picture/Both", "Samples/Layout/OneBox.opx", [step]))
    tree = opx.parse(result["saved"])
    assert tree.find(0x0085) and not tree.find(0x0081)
    assert struct.unpack_from("<H", tree.find(0x0083)[0].payload, 2)[0] == 8


def _paste_on_chart(chart, *formats):
    def step(ui):
        for f in formats:
            if f == "metafile":
                ui.set_clipboard_metafile(generate.SMALL_WMF, 8, 2540, 1270)
            elif f == "dib":
                ui.set_clipboard(8, generate._dib(16, 8, 24))
            else:
                ui.set_clipboard_bitmap(generate._dib(16, 8, 24), 24)
        ui.command(205)
    step.__doc__ = f"paste with {', '.join(formats)} on the clipboard"
    return generate.make(chart, generate.Recipe("Picture/Chart", "Samples/Layout/OneBox.opx", [step]))


@pytest.mark.parametrize("formats, records", [
    (("metafile",), set()), (("metafile", "dib"), {0x0085}), (("metafile", "bitmap"), {0x0081, 0x0082}),
])
def test_chart_paste_ignores_a_metafile(chart, formats, records):
    """docs/format/pictures.md#where-pictures-come-from: Edit > Paste on the chart (0x46271C) never reads
    CF_METAFILEPICT. With only a metafile the Edit menu leaves Paste greyed; with a bitmap too it pastes the bitmap."""
    result = _paste_on_chart(chart, *formats)
    tree = opx.parse(result["saved"])
    assert {r.id for r, _ in tree.root.walk() if r.id in (0x0081, 0x0082, 0x0085)} == records
    if not records:
        assert not tree.find(0x0083)
        assert result["refused"] == ["command 205 (&Paste\tCtrl+V) is greyed out"]


def test_a_metafile_alone_leaves_paste_greyed_over_a_picture(chart):
    """docs/format/clipboard.md#marker-formats: the Edit menu's update asks for CF_TEXT, CF_BITMAP, CF_DIB and the
    program's three marker formats, never CF_METAFILEPICT, so a metafile alone can't be pasted over a box's picture
    either."""
    refused = []

    def put(ui):
        ui.set_clipboard_metafile(generate.SMALL_WMF, 8, 2540, 1270)

    def step(ui):
        ui.actual_size()
        left, top, right, bottom = ui.box_rects()[0]
        for y in ((top + bottom) // 2, top + 20, top + 80):
            ui.click(ui.chart_window, (left + right) // 2, y)
        put(ui)
        try:
            ui.command(205)
        except generate.CommandDisabled as exc:
            refused.append(str(exc))
    generate.make(chart, generate.Recipe("Picture/Box", "", [step], build=lambda: generate.box_picture()))
    assert refused == ["command 205 (&Paste\tCtrl+V) is greyed out"]


def _metafile_with_dib(data, mm=8, extents=(2540, 1270)):
    """A metafile on the clipboard with a DIB beside it: the Edit menu enables Paste for CF_DIB but not for
    CF_METAFILEPICT, and the paste over a picture takes the metafile first."""
    def put(ui):
        ui.set_clipboard_metafile(data, mm, *extents)
        ui.set_clipboard(8, generate._dib(16, 8, 24))
    return put


def _paste_into_box(chart, put, size=(200, 100)):
    def step(ui):
        ui.actual_size()
        left, top, right, bottom = ui.box_rects()[0]
        for y in ((top + bottom) // 2, top + 20, top + 80):  # the box, its Name line, its picture
            ui.click(ui.chart_window, (left + right) // 2, y)
        put(ui)
        ui.command(205)
    step.__doc__ = "paste over the box's picture"
    result = generate.make(chart, generate.Recipe("Picture/Box", "", [step], build=lambda: generate.box_picture(size)))
    return opx.parse(result["saved"])


def _box_size(tree):
    return struct.unpack_from("<2I", tree.find(0x0080)[-1].payload, 2)


@pytest.mark.parametrize("mm, extents, rect, shown", [
    (8, (2540, 1270), (144, 72), (200, 100)),  # MM_ANISOTROPIC, 1 x 0.5 inch
    (7, (-2540, -1270), (50, 50), (100, 100)),  # MM_ISOTROPIC with no size: 50 x 50
    (1, (200, 100), (11, 5), (200, 90)),  # MM_TEXT: still read as 0.01 mm
    (8, (254, 127), (14, 7), (200, 100)),  # a small picture is scaled up
    (8, (882, 2646), (50, 150), (33, 100)),
])
def test_a_pasted_metafile_is_kind_1(chart, mm, extents, rect, shown):
    """docs/format/pictures.md#pasting-over-a-picture-in-a-box: a metafile pasted over a picture in a box is one
    0x0085 of kind 1 holding GetMetaFileBitsEx's bits, its rectangle the METAFILEPICT extents x 144 / 2540
    (0x4CDD43), and it is shown fitted inside the old picture's size."""
    tree = _paste_into_box(chart, _metafile_with_dib(generate.SMALL_WMF, mm, extents))
    [chunk] = [bytes(r.payload) for r in tree.find(0x0085)]
    assert struct.unpack_from("<HHHH4h", chunk) == (1, len(generate.SMALL_WMF), 1, 1, 0, 0, *rect)
    assert chunk[16:] == generate.SMALL_WMF
    assert _box_size(tree) == shown


@pytest.mark.parametrize("size, shown", [((100, 50), (100, 50)), ((400, 300), (400, 200))])
def test_a_pasted_picture_fits_the_old_ones_size(chart, size, shown):
    tree = _paste_into_box(chart, _metafile_with_dib(generate.SMALL_WMF), size)
    assert _box_size(tree) == shown
    box = tree.find(0x0080)[-1].payload
    assert struct.unpack_from("<6I", box, 2) == (*shown, *shown, 0, 0)


@pytest.mark.parametrize("formats, records", [
    (("dib",), [0x0085]), (("bitmap",), [0x0081, 0x0082]), (("metafile", "dib"), [0x0085]), (("dib", "bitmap"), [0x0085]), (("metafile", "bitmap"), [0x0085]),
])
def test_box_paste_takes_a_metafile_first(chart, formats, records):
    """0x4CDEF7 takes CF_METAFILEPICT, else CF_DIB, else CF_BITMAP: a metafile is kind 1, a DIB kind 0."""
    def put(ui):
        for f in formats:
            if f == "metafile":
                ui.set_clipboard_metafile(generate.SMALL_WMF, 8, 2540, 1270)
            elif f == "dib":
                ui.set_clipboard(8, generate._dib(16, 8, 24))
            else:
                ui.set_clipboard_bitmap(generate._dib(16, 8, 24), 24)
    tree = _paste_into_box(chart, put)
    found = [r for r, _ in tree.root.walk() if r.id in (0x0081, 0x0082, 0x0085)]
    assert sorted({r.id for r in found}) == records
    if records == [0x0085]:
        kind = struct.unpack_from("<H", found[0].payload, 6)[0]
        assert kind == (1 if "metafile" in formats else 0)


@pytest.mark.parametrize("rects, accepted", [(2337, True), (2338, False)])
def test_a_pasted_metafile_of_32768_bytes_is_refused(chart, rects, accepted):
    """docs/format/records/0x0085-picture-data.md#the-length-is-read-as-signed, in box text."""
    data = generate.wmf([generate.wmf_record(0x020B, 0, 0), generate.wmf_record(0x020C, 500, 1000)] +
                        [generate.wmf_record(0x041B, 10, 20, 10, 10)] * rects)
    assert (len(data) < 32768) == accepted
    tree = _paste_into_box(chart, _metafile_with_dib(data))
    verdict = chart.open(opx.serialize(tree))
    assert verdict.accepted == accepted
    if not accepted:
        assert "maximum number of characters per box" in verdict.message


def test_a_metafile_picture_is_played_into_the_shown_rectangle(chart):
    """docs/rendering/shapes.md#pictures: 0x4620B0 clips to the shown rectangle, sets the window extent to the
    0x0085 rectangle and plays the metafile."""
    tree = _paste_into_box(chart, _metafile_with_dib(generate.SMALL_WMF))
    chart.open(opx.serialize(tree))
    emu = chart.emu
    emu.log_apis = True
    start = len(emu.api_log)
    chart.paint()
    log = emu.api_log[start:]
    k = next(i for i, c in enumerate(log) if c.name == "PlayMetaFile")
    calls = {c.name: c.args for c in log[k - 6:k]}
    assert tuple(calls["IntersectClipRect"][1:]) == (0, 0, 200, 100)
    assert tuple(calls["SetWindowOrgEx"][1:3]) == (0, 0)
    assert tuple(calls["SetWindowExtEx"][1:3]) == (144, 72)


PICTURE = os.path.join(REPO, "Samples", "Generated", "Picture")


def _printed(chart, name, edit=None):
    """The StretchDIBits and Rectangle calls of a Picture sample's print, in the order made."""
    data = read(os.path.join(PICTURE, name + ".opx"))
    if edit:
        tree = opx.parse(data)
        edit(tree)
        data = opx.serialize(tree)
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted
    return [(name, args) for name, _, args, _ in verdict.drawing["metafile"]
            if name in ("StretchDIBits", "Rectangle", "PlayMetaFile")]


def test_a_metafile_picture_is_not_printed(chart):
    """docs/rendering/shapes.md#pictures: 0x4620B0 does nothing while the program draws into a metafile
    (0x53367C set), so a box's metafile picture prints as its frame alone."""
    calls = _printed(chart, "BoxMetafile")
    assert [name for name, _ in calls] == ["Rectangle"]


@pytest.mark.parametrize("name, offset", [("BoxDibActualSize", 0), ("BoxDibCentred", 32), ("BoxDibRight", 65)])
def test_a_picture_field_is_drawn_by_its_alignment_in_a_frame(chart, name, offset):
    """docs/rendering/drawing.md#pictures-in-boxes: DrawPosition draws the picture at its shown size, moved across by
    nothing (alignment 0), half (6) or all (anything else) of the field's room less its width, then a Rectangle
    round the same place."""
    calls = _printed(chart, name)
    (_, image), (_, frame) = calls  # in the field's own coordinates: DrawPosition moves the window origin to it
    x, y, w, h = image[0]
    assert frame[0] == (x, y, x + w, y + h)
    assert (x, y) == (offset, 0)
    assert frame[1]["width"] == 1 and frame[2]["style"] == 1  # a 1-wide pen, a null brush


def test_stretched_bands_share_the_height_by_their_rows(chart):
    """docs/rendering/shapes.md#pictures: 0x46246D makes band k as tall as H x (rows up to and including it) / all
    the rows, less what is drawn, at least 1, and the last band the rest. PasteBitmapLargeStretched is 100 rows in
    bands of 17 drawn 147 units tall."""
    bands = [args[0] for name, args in _printed(chart, "PasteBitmapLargeStretched") if name == "StretchDIBits"]
    heights, drawn, rows = [], 0, 0
    for band in [17, 17, 17, 17, 17, 15]:
        rows += band
        heights.append(max(1, 147 * rows // 100 - drawn))
        drawn += heights[-1]
    heights[-1] += 147 - drawn
    assert [h for _, _, _, h in bands] == heights == [24, 25, 25, 25, 25, 23]
    assert [y - bands[0][1] for _, y, _, _ in bands] == [0, 24, 49, 74, 99, 124]


def test_a_packed_bitmaps_pixels_follow_a_table_sized_by_its_bit_count(chart):
    """docs/rendering/shapes.md#pictures: 0x4622A3 passes StretchDIBits the bits 40 + 4 x (2, 16 or 256 by the bit
    count, else 0) bytes into the bitmap, whatever biClrUsed says. A 4-bit bitmap that says it uses 2 colours is drawn
    from its 16th table entry on, so its first pixels are what were the table's last 14."""
    def few(tree):
        chunk = tree.find(0x0085)[0]
        struct.pack_into("<I", chunk.payload, 16 + 32, 2)
    calls = _printed(chart, "BoxDib4Bit", few)
    bmp = calls[0][1][2]  # the harness hands back the bitmap drawn as a .BMP file
    pixels = bmp[struct.unpack_from("<I", bmp, 10)[0]:]
    stored = bytes(opx.parse(read(os.path.join(PICTURE, "BoxDib4Bit.opx"))).find(0x0085)[0].payload)[16:]
    assert pixels == stored[40 + 16 * 4:40 + 16 * 4 + len(pixels)]


def test_picture_shapes_are_drawn_before_the_other_shapes(chart):
    """docs/rendering/shapes.md#pictures: the page painter draws the picture shapes in a pass of their own, after the
    title and before every shadow, shape and box, whatever their order in the file."""
    names = [name for name, _, _, _ in chart.open(read(os.path.join(PICTURE, "AfterRectangle.opx")), metafile=True)
             .drawing["metafile"] if name in ("Text", "StretchDIBits", "Line", "Polygon")]
    assert names.index("StretchDIBits") == 1 and names[0] == "Text"


def test_pictures_are_stretched_colour_on_colour(chart):
    """docs/rendering/rasterising.md: the program sets the COLORONCOLOR stretch mode (3) on the device context it
    draws a picture into."""
    emu = chart.emu
    logging, emu.log_apis = emu.log_apis, True  # put back after: the metafile phase finds its metafiles in the log
    start = len(emu.api_log)
    try:
        chart.open(read(os.path.join(PICTURE, "PasteBitmap8.opx")), metafile=True)
    finally:
        emu.log_apis = logging
    log = emu.api_log[start:]
    for k, call in enumerate(log):
        if call.name == "StretchDIBits":
            mode = next(c for c in reversed(log[:k]) if c.name == "SetStretchBltMode" and c.args[0] == call.args[0])
            assert mode.args[1] == 3


def test_a_title_picture_is_not_read(chart):
    """docs/rendering/drawing.md#the-title: the title reader skips a picture's records, so a picture in a title part
    opens and isn't drawn."""
    tree = opx.parse(read(os.path.join(REPO, "Samples", "Layout", "OneBox.opx")))
    picture = [r for r in opx.parse(read(os.path.join(PICTURE, "BoxDibActualSize.opx"))).records() if r.id in (0x85, 0x80)]
    title = next(item for item, _ in tree.root.walk() if item.is_section and item.id == 0x4009)
    k = next(i for i, c in enumerate(title.children) if c.id == 0x26 and c.payload[:2] == b"\x01\x00")
    title.children[k + 2:k + 2] = picture
    verdict = chart.open(opx.serialize(tree), metafile=True)
    assert verdict.accepted
    assert not [c for c in verdict.drawing["metafile"] if c[0] in ("StretchDIBits", "Rectangle")]


def test_a_missing_picture_field_ends_before_its_alignment(chart):
    """docs/rendering/drawing.md#pictures-in-boxes: a box with no records for a picture field gets the field's
    measured text appended last to its texts block, 0x50 + its data offset + 0x20 bytes long, so its alignment word
    (+0x20 of its data) is the 4 bytes after the block, which DrawPosition reads all the same."""
    from orgharness.app import WHOLE_CHART
    from orgharness.opened import OpenedRecorder

    tree = opx.parse(generate.box_picture())
    boxes = next(item for item, _ in tree.root.walk() if item.is_section and item.id == 0x4007)
    box = next(c for c in boxes.children if c.is_section and c.id == 0x4008)
    start = next(k for k, c in enumerate(box.children) if c.id == 0x0011 and c.payload[:2] == b"\x01\x00")
    end = next((k for k in range(start + 1, len(box.children)) if box.children[k].id == 0x0011), len(box.children))
    del box.children[start:end]
    verdict = chart.open(opx.serialize(tree), metafile=True, area=WHOLE_CHART, save=True)
    saved = opx.parse(verdict.saved)
    box_saved = next(item for item, _ in saved.root.walk() if item.is_section and item.id == 0x4007).children
    fields = [c.payload[0] for s in box_saved if s.is_section and s.id == 0x4008 for c in s.children if c.id == 0x0011]
    assert 1 in fields
    recorder = OpenedRecorder()
    recorder.current = {}
    texts = recorder._snapshot(chart.emu)[1]
    block = base64.b64decode(next(iter(texts.values())))
    at = 0xAC + struct.unpack_from("<i", block, 0x30 + 4)[0]
    kind, _, data, size = struct.unpack_from("<iiii", block, at)
    assert kind == 1
    assert size == 0x50 + data + 0x20
    assert at + size == len(block)


FACE_ARIAL = os.path.join(REPO, "Samples", "Generated", "Font", "FaceArial.opx")


@pytest.mark.parametrize("face, charset, saved_face, saved_charset", [
    (b"arial", 0, b"Arial", 0), (b"ARIAL", 0, b"Arial", 0),
    (b"Arial", 161, b"Arial", 161), (b"Arial", 204, b"Arial", 204), (b"Arial", 238, b"Arial", 238),
    (b"Arial", 2, b"Arial", 0), (b"Arial", 222, b"Arial", 0),  # Symbol and Thai: Arial doesn't cover them
    (b"Zzzzz", 161, b"Verdana", 0),  # not installed: the substitute, in its first character set
])
def test_the_saved_font_is_the_one_the_program_matched(chart, face, charset, saved_face, saved_charset):
    """docs/format/records/0x0025-0x009c-fonts.md: the save writes the entry of the installed-font list (0x4DDBDF)
    the font matched: the face as Windows spells it, in the file's character set if the font covers it, and
    otherwise in the face's first."""
    edits = ["set=0x0025:2:hex=" + face.hex(), f"set=0x009C:2:u16={charset}"]
    verdict = chart.open(mutate.edit(read(FACE_ARIAL), edits), save=True)
    assert verdict.accepted
    saved = opx.parse(verdict.saved)
    assert bytes(saved.find(0x0025)[0].payload)[2:] == saved_face + b"\0"
    assert struct.unpack_from("<H", bytes(saved.find(0x009C)[0].payload), 2)[0] == saved_charset


def test_the_saved_printer_is_the_default_printer_in_win_ini(chart):
    """docs/format/records/0x0022-page-setup.md: with offset 34 set, the printer string saved is WIN.INI's
    [windows] device= (read in 0x4E14D9). The harness has no WIN.INI, so its samples save an empty string."""
    from windowsharness import kernel

    data = read(FACE_ARIAL)
    assert struct.unpack_from("<H", bytes(opx.parse(data).find(0x0022)[0].payload), 34)[0] == 1
    assert bytes(opx.parse(chart.open(data, save=True).saved).find(0x0022)[0].payload)[44:] == b"\0"
    with_printer = OrgChart()  # a chart of its own, whose start-up state has the WIN.INI
    with_printer.emu.files[kernel.ini_path(with_printer.emu, None)] = bytearray(
        b"[windows]\r\ndevice=HP LaserJet 4,HPPCL5E,LPT1:\r\n")
    with_printer.booted = with_printer.emu.snapshot()
    verdict = with_printer.open(data, save=True)
    assert bytes(opx.parse(verdict.saved).find(0x0022)[0].payload)[44:] == b"HP LaserJet 4,HPPCL5E,LPT1:\0"


def test_pasted_bitmap_chunks_run_from_the_top_and_are_drawn_in_file_order(chart):
    """0x460080 asks GetDIBits for bands of at most 20 000 bytes, the top band first: ceil(size / 20000) bands of
    ceil(height / bands) rows, each a bottom-up DIB of its rows; the last band is short but stored full size, padded.
    The drawer stacks the chunks from the top in file order, each as tall as its own row count, whatever their
    rows-still-to-come field says."""
    data = read(os.path.join(REPO, "Samples", "Generated", "Picture", "PasteBitmapLarge.opx"))
    tree = opx.parse(data)
    stride = 400 * 3
    fields = [struct.unpack_from("<HHHIH", c.payload, 0) for c in tree.find(0x0082)]
    header = bytes(tree.find(0x0081)[0].payload)
    assert struct.unpack_from("<HH", header, 8) == (100, 400) and struct.unpack_from("<H", header, 12)[0] == 17
    # the drawer (0x46246D) sets the shared header's biHeight to each chunk's rows, and the save keeps the last
    assert struct.unpack_from("<i", header, 0x41C + 8)[0] == 15
    assert fields == [(83, 17, 400, 17 * stride, 17 * stride), (66, 17, 400, 17 * stride, 17 * stride),
                      (49, 17, 400, 17 * stride, 17 * stride), (32, 17, 400, 17 * stride, 17 * stride),
                      (15, 17, 400, 17 * stride, 17 * stride), (0, 15, 400, 17 * stride, 17 * stride)]
    dib = generate._dib(400, 100, 24, across=True)
    rows = [dib[40 + y * stride:40 + (y + 1) * stride] for y in range(100)]  # the bottom row first
    for k, chunk in enumerate(tree.find(0x0082)):
        n = fields[k][1]
        top = 100 - 17 * k  # the scan above this band's top row, counted from the bottom
        assert bytes(chunk.payload)[12:12 + n * stride] == b"".join(rows[top - n:top])

    def bands(file):
        verdict = chart.open(file, metafile=True)
        return [(args[0], args[2][14 + 40:14 + 43]) for name, _, args, _ in verdict.drawing["metafile"]
                if name == "StretchDIBits"]

    drawn = bands(data)
    assert [d[0][1] - drawn[0][0][1] for d in drawn] == [0, 17, 34, 51, 68, 85]
    assert [d[0][3] for d in drawn] == [17, 17, 17, 17, 17, 15]
    chunks = tree.find(0x0082)
    payloads = [bytes(c.payload) for c in chunks]
    for c, p in zip(chunks, reversed(payloads)):
        c.payload = bytearray(p)
    reversed_drawn = bands(opx.serialize(tree))
    assert [d[0][3] for d in reversed_drawn] == [15, 17, 17, 17, 17, 17]
    assert [d[1] for d in reversed_drawn] == [d[1] for d in reversed(drawn)]


@pytest.mark.parametrize("length, accepted", [(32767, True), (32768, False), (65000, False)])
def test_picture_chunk_length_is_read_as_signed(chart, length, accepted):
    tree = opx.parse(read(os.path.join(REPO, "Samples", "Generated", "Picture", "Paste24Bit.opx")))
    chunk = tree.find(0x0085)[0]
    payload = bytearray(chunk.payload) + bytes(max(0, 16 + length - len(chunk.payload)))
    payload[2:4] = struct.pack("<H", length)
    chunk.payload = payload
    verdict = chart.open(opx.serialize(tree))
    assert verdict.accepted == accepted
    if not accepted:
        assert verdict.code == 13


# 0x0FFD offset 0


def test_global_info_version_is_ignored_and_written_as_4(chart):
    data = read(LOTS)
    base = chart.open(data, metafile=True)
    for value in (0, 8, 16):
        verdict = chart.open(mutate.edit(data, [f"set=0x0FFD:0:u16={value}"]), metafile=True, save=True)
        assert verdict.drawing["metafile"] == base.drawing["metafile"]
        assert opx.parse(verdict.saved).find(0x0FFD)[0].payload[0:2] == b"\x04\0"


# 0x4009 title parts


SUBORDINATE = os.path.join(REPO, "Samples", "Generated", "Structure", "Subordinate.opx")


def _titled(part, text):
    tree = opx.parse(read(SUBORDINATE))
    title = next(s for s, path in _sections(tree) if path[-1] == 0x4009)
    index = None
    for child in title.children:
        if child.id == 0x0026:
            index = int.from_bytes(child.payload[:2], "little")
        elif child.id == 0x0060 and index == part:
            child.payload = bytearray(text.encode("cp1252") + b"\0")
    return opx.serialize(tree)


def test_text_in_a_side_title_part_hangs_the_open():
    chart = OrgChart(budget=1_000_000)
    assert chart.open(read(SUBORDINATE)).accepted  # a normal open fits the budget easily
    verdict = chart.open(_titled(0, "Left"))
    assert verdict.code is None and "budget" in str(verdict.error)


def test_text_in_title_part_4_is_kept_but_not_drawn(chart):
    verdict = chart.open(_titled(4, "Footer"), metafile=True, save=True)
    assert verdict.accepted
    assert "Footer" not in _texts(verdict)
    assert b"Footer\0" in [bytes(r.payload) for r in opx.parse(verdict.saved).find(0x0060)]


# 0x0054 and 0x0051: the size a box is drawn at


def _box_sizes(verdict):
    sizes = []
    for call in verdict.drawing["metafile"]:
        if call[0] == "Polygon" and len(call[2][0]) == 5:
            xs, ys = zip(*call[2][0])
            sizes.append((max(xs) - min(xs) - 2, max(ys) - min(ys) - 2))
    return sizes  # [the empty subordinate, the top box with four lines of text]


@pytest.mark.parametrize("width, height, empty, text", [
    (180, 36, (180, 36), (180, 148)),
    (180, 300, (180, 300), (180, 148)),  # the stored height only applies to the empty box
    (180, 10, (180, 25), (180, 148)),
    (100, 36, (100, 36), (154, 148)),  # the text box is never narrower than its text
    (300, 36, (300, 36), (300, 148)),
])
def test_box_size_drawn(chart, width, height, empty, text):
    data = mutate.edit(read(SUBORDINATE), [f"set=0x0054#0:6:u16={width}", f"set=0x0054#0:8:u16={height}"])
    assert _box_sizes(chart.open(data, metafile=True)) == [empty, text]


@pytest.mark.parametrize("lines, height", [(1, 49), (2, 82), (3, 115), (4, 148)])
def test_box_height_is_16_plus_33_per_line(chart, lines, height):
    tree = opx.parse(mutate.edit(read(SUBORDINATE), ["set=0x0054#0:8:u16=300"]))
    for record in tree.find(0x0060)[10 + lines:14]:  # the top box's fields after the first `lines`
        record.payload = bytearray(b"\0")
    assert _box_sizes(chart.open(opx.serialize(tree), metafile=True))[1] == (180, height)


# 0x0080: the Picture Sizing dialog


def _sized_picture(chart, height, width, distort=False):
    from windowsharness.gdi32 import to_device

    assert chart.open(read(ONE_BOX)).accepted
    ui = UI(chart)
    ui.set_clipboard(8, generate._dib(64, 32, 24))
    ui.command(205)
    ui.actual_size()
    start = len(chart.emu.gdi_log)
    chart.paint()
    name, _, args, transform = next(c for c in chart.emu.gdi_log[start:] if c[0] == "StretchDIBits")
    x, y, w, h = args[0]
    (left, top), (right, bottom) = to_device(transform, x, y), to_device(transform, x + w, y + h)

    def script(dialog):
        if distort:
            dialog.check(101)
        dialog.check(202)  # Scale to fit area
        for ident, value in ((206, height), (207, width)):
            dialog.set_text(ident, value)
            dialog._notify(ident, 0x0200)  # EN_KILLFOCUS: the dialog reads the field when it loses focus
        dialog.ok()

    ui.answer("PICTSIZE", script)
    centre = ((left + right) // 2, (top + bottom) // 2)
    ui._mouse(ui.chart_window, 0x0201, *centre, 1)
    ui._mouse(ui.chart_window, 0x0202, *centre, 0)
    ui._mouse(ui.chart_window, 0x0203, *centre, 1)  # double-click
    ui._mouse(ui.chart_window, 0x0202, *centre, 0)
    ui.restore_view()
    saved = chart.save()
    tree = opx.parse(saved)
    shape = struct.unpack("<4i", bytes(tree.find(0x0083)[0].payload[4:20]))
    size = struct.unpack("<8I", bytes(tree.find(0x0080)[0].payload[2:34]))
    drawn = [c[2][0] for c in chart.open(saved, metafile=True).drawing["metafile"] if c[0] == "StretchDIBits"]
    return shape, size, drawn


@pytest.mark.parametrize("height, width, distort, picture", [
    ("1.00", "2.00", False, (288, 144)),
    ("1.00", "1.00", False, (144, 72)),  # the proportions are kept: the height becomes 0.50
    ("1.00", "1.00", True, (144, 144)),
])
def test_picture_sizing_dialog(chart, height, width, distort, picture):
    shape, size, drawn = _sized_picture(chart, height, width, distort)
    w, h = picture
    assert drawn == [(150, 150, w, h)]
    assert shape == (146, 146, 146 + w + 8, 146 + h + 8)
    assert size == (w + 20, h + 20) * 2 + (0, 0) + (w + 20, h + 20)


# docs/rendering: layout, on charts built record by record (orgharness.trees)


def _layout(chart, tree, texts=None, width=40, style=0):
    from orgharness import trees
    from orgharness.scene import Scene

    data = mutate.edit(trees.build(tree, style=style, texts=texts), [f"set=0x0054#0:6:u16={width}"])
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted
    return Scene.of(verdict)


def _rows(scene):
    tops = sorted({b[1] for b in scene.boxes})
    return [sorted(b for b in scene.boxes if b[1] == top) for top in tops]


def _centre(box):
    return (box[0] + box[2]) / 2


def test_subtrees_pack_row_by_row(chart):
    # The middle box sits beside the left one although the left one's children spread out below it.
    rows = _rows(_layout(chart, [[[], [], []], [], []]))
    assert [b[0] - a[2] for a, b in zip(rows[1], rows[1][1:])] == [24, 24]
    assert [b[0] - a[2] for a, b in zip(rows[2], rows[2][1:])] == [24, 24]


def test_neighbouring_subtrees_keep_the_box_gap_at_every_level(chart):
    rows = _rows(_layout(chart, [[[], [], []], [[], [], []], []]))
    assert {b[0] - a[2] for a, b in zip(rows[2], rows[2][1:])} == {24}


@pytest.mark.parametrize("grandchildren, offset", [(1, 66), (2, 49), (3, 33), (4, 16), (5, 10), (8, 10)])
def test_parent_is_centred_over_its_childrens_subtrees(chart, grandchildren, offset):
    # The root's first child has the grandchildren. The root is centred over the whole span below it,
    # but stays at least 10 inside its first child's centre.
    rows = _rows(_layout(chart, [[[]] * grandchildren, [], []]))
    assert int(_centre(rows[0][0]) - _centre(rows[1][0])) == offset


def test_height_is_shared_by_level(chart):
    # Box 5 is a child of box 2; boxes 6 and 7 belong to box 3. All of level 2 gets box 5's height.
    scene = _layout(chart, [[[], []], [[], []]], texts={5: ["a", "b", "c", "d"]})
    rows = _rows(scene)
    assert [b[3] - b[1] for b in rows[1]] == [38, 38]
    assert {b[3] - b[1] for b in rows[2]} == {150}


@pytest.mark.parametrize("wide, widths", [
    (5, [214, 214, 214]),  # a wide box at level 2 widens levels 0, 1 and 2
    (2, [214, 214, 42]),  # a wide box at level 1 leaves level 2 alone
])
def test_width_is_shared_by_level_and_the_levels_above(chart, wide, widths):
    rows = _rows(_layout(chart, [[[], []], [[], []]], texts={wide: "Wide wide wide"}))
    assert [{b[2] - b[0] for b in row} for row in rows] == [{w} for w in widths]


def test_stored_width_only_sizes_empty_boxes(chart):
    rows = _rows(_layout(chart, [[]], texts={2: ["Ab", "Abcdefgh"]}, width=400))
    assert rows[1][0][2] - rows[1][0][0] == 139  # the text (121) + 16 + the outline


def test_levels_are_spaced_by_the_gaps(chart):
    scene = _layout(chart, [[], [], []], width=180)
    rows = _rows(scene)
    joining = min(l[0][1] for l in scene.horizontal() if rows[0][0][3] < l[0][1] < rows[1][0][1])
    assert joining - rows[0][0][3] == 22 + 1  # offset 10, plus half the outline
    assert rows[1][0][1] - joining == 22 + 1  # offset 12, plus half the outline
    assert [_centre(b) for b in rows[1]] == [406, 612, 818]


def test_style_5_draws_a_text_list(chart):
    scene = _layout(chart, [[], [], []], texts={2: "Two", 3: "Three", 4: "Four"}, style=5)
    assert len(scene.boxes) == 1  # only the root keeps its outline
    for name in ("Two", "Three", "Four"):
        (text,) = scene.text_at(name)
        assert any(l[0][1] < text.y and l[1][0] < text.x for l in scene.horizontal())


@pytest.mark.parametrize("program, shown", [
    ([0x04, 1, 0, 6, 1, 1, 6, 1, 2, 6, 1, 3, 6, 0], ["L0", "L1", "L2", "L3"]),  # the standard template
    ([1, 0, 6, 1, 1, 6, 1, 2, 6, 0x04, 1, 3, 6, 0], ["L3"]),  # only the lines from marker 04
    ([1, 0, 6, 0x05, 1, 1, 6, 1, 2, 6, 1, 3, 6, 0], ["L0"]),  # only the lines before marker 05
])
def test_style_5_shows_the_lines_between_the_template_markers(chart, program, shown):
    from orgharness import trees
    from orgharness.scene import Scene

    tree = opx.parse(trees.build([[]], style=5, texts={2: ["L0", "L1", "L2", "L3"]}))
    for template in tree.find(0x0023):
        template.payload = bytearray(template.payload[:10] + bytes(program))
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    assert [t.text for t in scene.texts if t.text.startswith("L")] == shown


@pytest.mark.parametrize("stem, offset", [(0, 0), (1, -58), (2, 57)])
def test_stem_position(chart, stem, offset):
    from orgharness import trees
    from orgharness.scene import Scene

    data = mutate.edit(trees.build([[], [], []]), ["set=0x0054#0:6:u16=60", f"set=0x0042#1:16:u16={stem}"])
    rows = _rows(Scene.of(chart.open(data, metafile=True)))
    first, last = _centre(rows[1][0]), _centre(rows[1][-1])
    root = _centre(rows[0][0])
    assert root == {0: (first + last) / 2, 1: first + 10, 2: last - 10}[stem]


@pytest.mark.parametrize("style, sides", [(2, ["right"] * 4), (3, ["left", "right"] * 2)])
def test_column_styles(chart, style, sides):
    scene = _layout(chart, [[]] * 4, width=60, style=style)
    rows = sorted(scene.boxes, key=lambda b: (b[1], b[0]))
    root, boxes = rows[0], rows[1:]
    lines = {l[0][0] for l in scene.vertical() if l[0][1] >= root[3] - 1} - {x for b in scene.boxes for x in (b[0], b[2])}
    (line,) = lines
    for box, side in zip(boxes, sides):
        assert (box[0] - line if side == "right" else line - box[2]) == 22 + 1  # offset 14, plus half the outline
    tops = sorted({b[1] for b in boxes})
    assert {b - a for a, b in zip(tops, tops[1:])} == {38 + 14 + 2}  # box height + offset 16 + the outline
    if style == 3:
        assert line == _centre(root)


# Leads from the coverage search


def test_global_info_is_optional(chart):
    data = read(os.path.join(REPO, "Samples", "Generated", "Draw", "Rectangle.opx"))
    verdict = chart.open(mutate.edit(data, ["delete=0x0FFD"]), save=True)
    assert verdict.accepted
    saved = opx.parse(verdict.saved)
    info = saved.find(0x0FFD)[0].payload
    assert (struct.unpack_from("<h", info, 12)[0], struct.unpack_from("<h", info, 20)[0]) == (0, 0)  # Actual Size, the root
    # No box was selected, so the program selects the root box instead of the rectangle.
    assert [path for path in _selected_paths(saved)] == ["4007"]


def _selected_paths(tree):
    from orgharness.probes import _records_with_paths

    return [path.split("/")[-1] for record, path in _records_with_paths(tree) if record.id == 0x0088]


def test_field_labels_are_drawn(chart):
    tree = opx.parse(read(os.path.join(REPO, "Samples", "Layout", "Text.opx")))
    canvas_style = next(s for s, _ in tree.root.walk() if s.is_section and s.id == 0x4010)
    for record in canvas_style.children:
        if record.payload[0] == 0x05:
            record.payload[2:6] = struct.pack("<I", 1)
    texts = {t.text: t for t in Scene.of(chart.open(opx.serialize(tree), metafile=True)).texts}
    assert texts["Name: "].x == texts["Title: "].x == texts["Comment 1: "].x  # labels at the left inset
    assert texts["Comment1"].x == texts["Comment 1: "].x + 162  # the value right after the widest label


def test_chart_size_limit(chart):
    from orgharness import trees

    assert chart.open(trees.build([[]] * 14)).accepted  # 2860 view units wide
    verdict = chart.open(trees.build([[]] * 15))  # 3066
    assert not verdict.accepted and "exceeds the maximum size" in verdict.shown[0]
    tall = read(os.path.join(REPO, "Samples", "Generated", "Structure", "SubordinateOfSubordinate.opx"))
    assert chart.open(mutate.edit(tall, ["set=0x0042#1:6:u32=1796"])).accepted
    assert not chart.open(mutate.edit(tall, ["set=0x0042#1:6:u32=1797"])).accepted


def _anchored(group, box, dx=0, dy=0):
    data = read(os.path.join(REPO, "Samples", "Generated", "Draw", "Rectangle.opx"))
    return mutate.edit(data, [f"insert=0x0083:0x0097:{struct.pack('<HHHiiii', 22, group, box, dx, dy, 140, 134)[:22].hex()}"])


def test_anchored_shape_is_centred_on_its_box_plus_the_offset(chart):
    scene = Scene.of(chart.open(_anchored(0, 1, 100, 50), metafile=True))
    box = scene.boxes[0]
    points = [p for line in scene.lines for p in line if not (box[0] <= p[0] <= box[2] and box[1] <= p[1] <= box[3])]
    xs, ys = zip(*points)
    assert ((min(xs) + max(xs)) // 2, (min(ys) + max(ys)) // 2) == ((box[0] + box[2]) // 2 + 100, (box[1] + box[3]) // 2 + 50)


@pytest.mark.parametrize("group, box, code", [(5, 1, 11), (0, 9, 1514)])
def test_anchor_to_a_missing_box_is_refused(chart, group, box, code):
    assert chart.open(_anchored(group, box)).code == code


@pytest.mark.parametrize("item, end, tip", [(0, 0, (612, 236)), (0, 1, (612, 259)), (1, 1, (406, 282)), (3, 1, (818, 282))])
def test_arrowheads_on_connecting_lines(chart, item, end, tip):
    from orgharness import trees

    tree = opx.parse(trees.build([[], [], []]))
    lines = [s for s, _ in tree.root.walk() if s.is_section and s.id == 0x400C][1]
    lines.children.append(opx.Item(id=0x0094, offset=0, payload=bytearray(struct.pack("<7H", 14, 0, 0, 0, end, 0, item))))
    heads = [p for p in Scene.of(chart.open(opx.serialize(tree), metafile=True)).polygons if len(p) == 3]
    assert [h[0] for h in heads] == [tip]


# Copies on the clipboard, and 0x0091 (docs/format/clipboard.md)


ORGPLUS = 0xC004  # the registered format "ORGPLUS.4" (the harness numbers atoms in registration order)


def _copy(chart, select):
    chart.open(read(LOTS))
    ui = UI(chart)
    ui.command(select)
    ui.command(203)  # Edit > Copy
    return ui


def test_copy_offers_a_complete_opx_file(chart):
    ui = _copy(chart, 1101)  # Edit > Select > All
    block = ui.clipboard_object_data(ORGPLUS)
    (length,) = struct.unpack_from("<I", block)
    copied = block[4:4 + length]
    assert copied[:4] == b"UOCF" and opx.footer_status(copied)[0]
    assert len(opx.parse(copied).find(0x0051)) == 5


def test_partial_copy_makes_the_copied_group_the_root(chart):
    ui = _copy(chart, 1108)  # Edit > Select > Lowest Level
    block = ui.clipboard_object_data(ORGPLUS)
    copied = opx.parse(block[4:])
    (group,) = copied.find(0x0041)
    group_id, _, parent, parent_box = struct.unpack_from("<HHhH", group.payload, 2)
    assert (parent, parent_box) == (-1, 0)
    assert struct.unpack("<H", bytes(copied.find(0x0024)[0].payload))[0] == group_id
    assert chart.open(block[4:]).accepted


def test_embedding_save_writes_the_host_size(chart):
    import unicorn

    ui = _copy(chart, 1101)
    uc = chart.emu.uc

    def embedding(u, address, size, _):  # what the embedding save (0x51C8B1) does around the inner save
        u.mem_write(0x531630, struct.pack("<I", 1))
        u.mem_write(0x531634, struct.pack("<ii", 1234, 567))

    hook = uc.hook_add(unicorn.UC_HOOK_CODE, embedding, begin=0x51C159, end=0x51C159)
    uc.ctl_flush_tb()
    try:
        block = ui.clipboard_object_data(ORGPLUS)
    finally:
        uc.hook_del(hook)
        uc.ctl_flush_tb()
    assert [bytes(r.payload) for r in opx.parse(block[4:]).find(0x0091)] == [struct.pack("<3H", 6, 1234, 567)]


def _com_object(emu, name, methods):
    """An object whose methods are Python: each (fn(emu, this, *args) -> HRESULT, stdcall arguments with this)."""
    slots = [emu.add_stub("test", f"{name}.{i}", fn, n) for i, (fn, n) in enumerate(methods)]
    vtable = emu.alloc_bytes(struct.pack(f"<{len(slots)}I", *slots))
    return emu.alloc_bytes(struct.pack("<I", vtable))


def _wide(emu, address):
    text = b""
    while (unit := emu.read(address + len(text), 2)) != b"\0\0":
        text += unit
    return text.decode("utf-16le")


def test_an_embedded_chart_is_a_contents_stream_holding_the_clipboard_block(chart):
    # docs/format/embedding.md: the save into a host's storage (0x51D02E, Embed Source) creates one stream, CONTENTS,
    # writes the ORGPLUS.4 block into it, and marks the storage with the program's class and user type
    ui = _copy(chart, 1101)
    emu = chart.emu
    streams, calls = {}, []

    def ok(emu, *args):
        return 0

    def make_stream(name):
        def write(emu, this, buffer, size, written):
            streams[name] += emu.read(buffer, size)
            if written:
                emu.put_u32(written, size)
            return 0

        return _com_object(emu, "IStream", [(ok, 3), (ok, 1), (ok, 1), (ok, 5), (write, 4)] + [(ok, 3)] * 9)

    def create_stream(emu, this, name, mode, reserved1, reserved2, out):
        name = _wide(emu, name)
        calls.append(("CreateStream", name, mode))
        streams[name] = b""
        emu.put_u32(out, make_stream(name))
        return 0

    storage = _com_object(emu, "IStorage", [(ok, 3), (ok, 1), (ok, 1), (create_stream, 6)] + [(ok, 7)] * 14)
    emu.watch(0x51D153, lambda e: calls.append(("WriteClassStg", emu.read(emu.u32(e.reg("esp") + 4), 16))))
    emu.watch(0x51D169, lambda e: calls.append(("WriteFmtUserTypeStg", emu.u32(e.reg("esp") + 4) & 0xFFFF,
                                                _wide(emu, emu.u32(e.reg("esp") + 8)))))
    assert emu.call(0x51D02E, storage) == 0
    assert calls == [("CreateStream", "CONTENTS", 0x1011),  # STGM_CREATE | STGM_SHARE_EXCLUSIVE | STGM_WRITE
                     ("WriteClassStg", bytes.fromhex("408dc1e4d51c1c10b32500aa001f3168")),  # {E4C18D40-1CD5-...}
                     ("WriteFmtUserTypeStg", ORGPLUS, "OrgPlus.4")]
    contents = streams["CONTENTS"]
    (length,) = struct.unpack_from("<I", contents)
    assert len(contents) == 4 + length and contents[4:8] == b"UOCF"
    assert contents == ui.clipboard_object_data(ORGPLUS)[:4 + length]


# docs/rendering: line heights, wrapping, the title, co-managers


def _with_text_property(data, prop, value, everywhere=False):
    tree = opx.parse(data)
    records = tree.find(0x0061) if everywhere else next(
        s for s, _ in tree.root.walk() if s.is_section and s.id == 0x4010).children
    for record in records:
        if record.payload[0] == prop:
            record.payload[2:6] = struct.pack("<I", value)
    return opx.serialize(tree)


@pytest.mark.parametrize("points, step, baseline", [(6, 16, 20), (14, 33, 34), (24, 55, 52), (72, 163, 139)])
def test_line_height_follows_the_font(chart, points, step, baseline):
    from orgharness import trees

    data = _with_text_property(trees.build([], texts={1: ["Ab", "Cd"]}), 0x09, points)
    scene = Scene.of(chart.open(data, metafile=True))
    box = scene.boxes[0]
    first, second = scene.text_at("Ab")[0], scene.text_at("Cd")[0]
    assert (second.y - first.y, first.y - box[1], box[3] - box[1]) == (step, baseline, 2 + 16 + 2 * step)


def test_wrapping_puts_each_word_on_its_own_line(chart):
    from orgharness import trees

    data = _with_text_property(trees.build([[]], texts={2: "The quick brown fox"}), 0x06, 1, everywhere=True)
    texts = [t.text for t in Scene.of(chart.open(data, metafile=True)).texts]
    assert ["The", "quick", "brown", "fox"] == [t for t in texts if t in ("The", "quick", "brown", "fox")]


@pytest.mark.parametrize("ops, centre, baseline", [([], 611.5, 29), (["set=0x0022:12:u32=100"], 661.5, 29), (["set=0x0022:20:u32=100"], 611.5, 129)])
def test_title_is_centred_between_the_margins(chart, ops, centre, baseline):
    from windowsharness import fonts
    from orgharness import trees

    scene = Scene.of(chart.open(mutate.edit(trees.build([[]]), ops), metafile=True))
    (title,) = scene.text_at("Organization Chart Title")
    face = fonts.face("Arial")
    width = fonts.text_width(face, fonts.metrics(face, title.font["height"]), title.text.encode())
    assert (title.x + width / 2, title.y) == (centre, baseline)


@pytest.mark.parametrize("ops, gap", [([], 23), (["set=0x0054#0:12:u16=50"], 51), (["set=0x0054#0:10:u16=50"], 23)])
def test_co_managers_second_line_uses_offset_12(chart, ops, gap):
    data = read(os.path.join(REPO, "Samples", "Generated", "Structure", "CoManagers.opx"))
    scene = Scene.of(chart.open(mutate.edit(data, ops), metafile=True))
    co = sorted(scene.boxes, key=lambda b: (b[1], b[0]))[1]
    below = [l[0][1] for l in scene.horizontal() if l[0][1] > co[3]]
    assert min(below) - co[3] == gap


@pytest.mark.parametrize("op", ["set=0x0080:2:u32=500", "set=0x0080:6:u32=300", "set=0x0080:34:u16=0"])
def test_picture_shape_ignores_its_picture_size(chart, op):
    data = read(os.path.join(REPO, "Samples", "Generated", "Picture", "Paste24Bit.opx"))
    verdict = chart.open(mutate.edit(data, [op]), metafile=True, save=True)
    assert [c[2][0] for c in verdict.drawing["metafile"] if c[0] == "StretchDIBits"] == [(150, 150, 64, 32)]
    assert struct.unpack("<2I", bytes(opx.parse(verdict.saved).find(0x0080)[0].payload[2:10])) == (84, 52)


# The Org Plus styles, drawn by this edition (docs/format/layout-styles.md)


def _box_centres(scene):
    out = {}
    for text in scene.texts:
        for box in scene.boxes:
            if box[0] <= text.x <= box[2] and box[1] <= text.y <= box[3]:
                out[text.text] = ((box[0] + box[2]) / 2, box[1])
    return out


def _styled(chart, code, tree=([], [], [], [])):
    from orgharness import trees

    names = {n: f"Box {n}" for n in range(1, 12)}
    data = mutate.edit(trees.build(list(tree), style=code, texts=names), ["set=0x0054#0:6:u16=100"])
    verdict = chart.open(data, metafile=True, save=True)
    assert verdict.accepted
    kept = {struct.unpack_from("<H", g.payload, 12)[0] for g in opx.parse(verdict.saved).find(0x0042)}
    assert code in kept  # a chart of this edition keeps an Org Plus style
    return Scene.of(verdict)


def test_style_1_staggers_the_row(chart):
    boxes = _box_centres(_styled(chart, 1))
    tops = [boxes[f"Box {n}"][1] for n in (2, 3, 4, 5)]
    assert tops[0] == tops[2] and tops[1] == tops[3] and tops[1] > tops[0]


def test_style_8_splits_the_row_around_the_stem(chart):
    boxes = _box_centres(_styled(chart, 8))
    xs = [boxes[f"Box {n}"][0] for n in (2, 3, 4, 5)]
    gaps = [b - a for a, b in zip(xs, xs[1:])]
    assert gaps[1] == gaps[0] + 22  # the extra gap is offset 14
    assert abs(boxes["Box 1"][0] - (xs[1] + xs[2]) / 2) <= 1  # the stem comes down through it


def test_style_19_stacks_without_lines(chart):
    scene = _styled(chart, 19)
    boxes = _box_centres(scene)
    assert len({boxes[f"Box {n}"][0] for n in range(1, 6)}) == 1  # one column
    left, right = min(b[0] for b in scene.boxes), max(b[2] for b in scene.boxes)
    assert all(left - 1 <= x <= right + 1 for line in scene.lines for x, _ in line)  # no lines outside the stack


def test_hidden_style_command_applies_an_org_plus_style(chart):
    from windowsharness import user32
    from orgharness import trees

    chart.open(trees.build([[], [], []]))
    ui = UI(chart)
    ui.command(1101)
    user32.send(chart.emu, ui.frame, 0x0111, 302, 0)  # not on the Styles menu
    ui.restore_view()
    styles = {struct.unpack_from("<H", g.payload, 12)[0] for g in opx.parse(chart.save()).find(0x0042)}
    assert 1 in styles


# The command sweep: commands this edition's menus don't offer


def _after_command(chart, ident):
    from windowsharness import user32

    chart.open(read(LOTS))
    ui = UI(chart)
    ui.command(1101)
    user32.send(chart.emu, ui.frame, 0x0111, ident, 0)  # WM_COMMAND
    ui.restore_view()
    return chart.save()


@pytest.mark.parametrize("pen, stored, read_back", [(1504, 0x0C, 0x0C), (1505, 0x0C, 0x0C), (1503, 0x0B, 0x01), (1599, 0x3B, 0x01)])
def test_any_pen_code_is_stored_but_only_table_values_read_back(chart, pen, stored, read_back):
    saved = _after_command(chart, pen)
    assert opx.parse(saved).find(0x0053)[0].payload[2] == stored
    again = chart.open(saved, save=True).saved
    assert opx.parse(again).find(0x0053)[0].payload[2] == read_back


@pytest.mark.parametrize("command, style, stem", [(340, 0, 1), (350, 0, 2), (342, 1, 1), (352, 1, 2)])
def test_stem_commands(chart, command, style, stem):
    groups = opx.parse(_after_command(chart, command)).find(0x0042)
    assert {(struct.unpack_from("<H", g.payload, 12)[0], struct.unpack_from("<H", g.payload, 16)[0]) for g in groups} == {(style, stem)}


# The remaining format questions


@pytest.mark.parametrize("sample, select, marker", [
    ("Lots.opx", 1101, 0xC001),  # boxes: MSOB32
    ("Generated/Draw/Rectangle.opx", 1114, 0xC003),  # drawing objects: MSOD32
])
def test_private_clipboard_formats_are_markers(chart, sample, select, marker):
    chart.open(read(os.path.join(REPO, "Samples", *sample.split("/"))))
    ui = UI(chart)
    chart.emu.state["clipboard"] = {}
    ui.command(select)
    ui.command(203)
    assert list(chart.emu.state["clipboard"]) == [marker]
    assert len(chart.emu.state["clipboard"][marker]) == 2


@pytest.mark.parametrize("children, width, gap", [(3, 60, 22), (4, 120, 50)])
def test_stored_stem_position_puts_the_stem_left_of_the_last_box(chart, children, width, gap):
    from orgharness import trees

    data = mutate.edit(trees.build([[]] * children), [f"set=0x0054#0:6:u16={width}", f"set=0x0054#0:14:u16={gap}",
                                                     "set=0x0042#1:16:u16=0xFFFF", "set=0x0042#1:2:u32=150"])
    rows = _rows(Scene.of(chart.open(data, metafile=True)))
    assert _centre(rows[0][0]) == rows[1][-1][0] - 21


@pytest.mark.parametrize("sibling, lines", [
    ("", ["The quick", "brown fox", "jumps"]),  # an empty 180-wide sibling sets the width
    ("A very much wider sibling box name", ["The quick brown fox jumps"]),
])
def test_wrapping_fills_the_shared_width(chart, sibling, lines):
    from orgharness import trees

    text = "The quick brown fox jumps"
    tree = opx.parse(trees.build([[], []], texts={2: text, 3: sibling}))
    for section, _ in tree.root.walk():
        if section.is_section and section.id == 0x4008:
            fields = [c for c in section.children if c.id == 0x0060]
            if fields and bytes(fields[0].payload).startswith(text.encode()):
                for style in (c for c in section.children if c.is_section and c.id == 0x4010):
                    for record in style.children:
                        if record.payload[0] == 0x06:
                            record.payload[2:6] = struct.pack("<I", 1)
    texts = [t.text for t in Scene.of(chart.open(opx.serialize(tree), metafile=True)).texts]
    assert [t for t in texts if t in lines] == lines


def _flagged(chart, flags_by_box, width=300, height=200):
    from orgharness import trees

    data = mutate.edit(trees.build([[], []], texts={1: "Root", 2: "A text box", 3: "B"}),
                       [f"set=0x0054#0:6:u16={width}", f"set=0x0054#0:8:u16={height}"])
    tree = opx.parse(data)
    for k, box in enumerate(tree.find(0x0051)):
        if k in flags_by_box:
            box.payload[10:14] = struct.pack("<HH", *flags_by_box[k])
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    sizes = {}
    for box in scene.boxes:
        inside = [t.text for t in scene.texts if box[0] <= t.x <= box[2] and box[1] <= t.y <= box[3]]
        sizes[inside[0]] = (box[2] - box[0] - 2, box[3] - box[1] - 2)
    return sizes


@pytest.mark.parametrize("flags, text_box, sibling", [
    ((1, 1), (143, 49), (143, 49)),  # both share
    ((0, 1), (143, 49), (35, 49)),  # the text box leaves the width pool: its sibling keeps its own width
    ((0, 0), (300, 200), (35, 49)),  # and with both clear its stored size is its minimum
])
def test_sizing_flags_choose_which_shared_sizes_a_box_joins(chart, flags, text_box, sibling):
    sizes = _flagged(chart, {1: flags})
    assert (sizes["A text box"], sizes["B"]) == (text_box, sibling)


def test_text_import(chart):
    text = b"John Smith,President,,,\r\nJane Doe,VP,,,John Smith\r\nBob Roe,Engineer,,,Jane Doe\r\n"
    chart.open(text, name="C:\\CHART.TXT", dialogs={"PASTEDLG": lambda d: d.ok()}, answers={"name of its manager": 6})
    assert "Does each text record contain the name of its manager?" in chart.emu.messages
    saved = opx.parse(chart.save())
    names = [bytes(r.payload).rstrip(b"\0") for r in saved.find(0x0060)]
    assert {b"John Smith", b"Jane Doe", b"Bob Roe"} <= set(names)
    assert len(saved.find(0x0051)) == 3


@pytest.mark.parametrize("extension, message", [
    ("ORG", "can only open files from Org Plus versions 3.0 and above"),
    ("OPW", "It is probably not an Org Plus file"),
])
def test_the_extension_picks_the_reader(chart, extension, message):
    chart.open(b"ORG,400\r\nJohn Smith\r\n", name=f"C:\\CHART.{extension}")
    assert any(message in m for m in chart.emu.messages)


# Open questions, settled with the harness


def _box_picture(size=(200, 100), crop=(0, 0)):
    from orgharness import generate

    return generate.box_picture(size, crop)


@pytest.mark.parametrize("size", [(200, 100), (300, 100)])
def test_box_picture_is_drawn_at_its_picture_size(chart, size):
    verdict = chart.open(_box_picture(size, crop=(10, 5)), metafile=True, save=True)
    assert verdict.accepted
    assert [c[2][0][2:] for c in verdict.drawing["metafile"] if c[0] == "StretchDIBits"] == [size]
    saved = opx.parse(verdict.saved).find(0x0080)
    assert [struct.unpack_from("<2I", r.payload, 18) for r in saved] == [(0, 0), (0, 0)]  # the crop isn't kept
    assert struct.unpack_from("<2I", saved[0].payload, 2) == (50, 50)  # the field definition's own default


def test_group_below_co_managers_hangs_from_their_shared_line(chart):
    import copy

    tree = opx.parse(read(os.path.join(REPO, "Samples", "Generated", "Structure", "CoManagers.opx")))
    groups = next(s for s, _ in tree.root.walk() if s.is_section and s.id == 0x4006)
    starts = [k for k, c in enumerate(groups.children) if c.id == 0x0041]
    g41, g42, boxes, lines = copy.deepcopy(groups.children[starts[1]:starts[1] + 4])
    g41.payload[2:12] = bytearray(struct.pack("<HHhHH", 2, 2, 1, 2, 2))  # parent: the first co-manager
    g41.payload[12:17] = bytearray(5)
    g42.payload[12:16] = bytearray(4)
    first = [k for k, c in enumerate(boxes.children) if c.id == 0x0050]
    one = boxes.children[first[0]:first[1]]
    boxes.children = []
    for n in (5, 6):
        box = copy.deepcopy(one)
        box[0].payload = bytearray(struct.pack("<H", n))
        box[1].payload[2:4] = b"\0\0"
        boxes.children += box
    groups.children += [g41, g42, boxes, lines]
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    rows = _rows(scene)
    co, below = rows[1], rows[2]
    shared_x = (_centre(co[0]) + _centre(co[1])) / 2
    assert [_centre(b) for b in below] == [_centre(b) for b in co]  # hung under the pair, not under one co-manager
    assert any(l[0][0] == shared_x and l[1][0] == shared_x and min(l[0][1], l[1][1]) > co[0][3] for l in scene.vertical())


def _coded(path):
    tree = opx.parse(mutate.edit(read(path), ["set=0x0002:2:u16=3"]))  # another edition
    boxes = [s for s, p in _sections(tree) if p[-1] == 0x4008 and 0x4007 in p]
    fields = [c for c in boxes[1].children if c.id == 0x0011]
    boxes[1].children.insert(boxes[1].children.index(fields[1]) + 1, opx.Item(id=0x0FFC, offset=0, payload=bytearray(b"#\0")))
    return opx.serialize(tree)


def test_head_count_open_returns_release_captures_result():
    path = os.path.join(REPO, "Samples", "Generated", "Structure", "ThreeSubordinates.opx")
    chart = OrgChart()
    assert chart.open(_coded(path)).code == 1  # ReleaseCapture returns 1 in the harness
    chart.emu.handlers["ReleaseCapture"] = (lambda emu: 0, 0)
    assert chart.open(_coded(path)).accepted


def test_recalculation_is_disabled():
    from windowsharness import disasm

    body = [line.split(": ", 1)[1] for line in disasm.lines(0x50763A, 10)][6:10]
    # After the prologue: clear the output, return 0, and jump straight to the exit, skipping the whole routine.
    assert body == ["mov eax, dword ptr [ebp + 0x24]", "mov dword ptr [eax], 0", "xor eax, eax", "jmp 0x5077b1"]


@pytest.mark.parametrize("version, accepted", [(b"300", True), (b"400", True), (b"499", True), (b"350", False), (b"299", False)])
def test_org_header(chart, version, accepted):
    chart.open(b"ORG\0" + version + b"\0", name="C:\\CHART.ORG")
    expected = "It has no data records" if accepted else "can only open files from Org Plus versions 3.0"
    assert any(expected in m for m in chart.emu.messages)


# docs/rendering/page.md, docs/rendering/box-size.md, docs/rendering/reach.md and docs/rendering/rows.md: the page, sizing tree by tree, shadow room and centring


THREE = os.path.join(REPO, "Samples", "Generated", "Structure", "ThreeSubordinates.opx")
CO_WORKERS = os.path.join(REPO, "Samples", "Generated", "Structure", "CoWorkerRight.opx")
TREES = os.path.join(REPO, "Samples", "Generated", "Trees")


def _boxes(chart, data):
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted
    return sorted(Scene.of(verdict).boxes)


@pytest.mark.parametrize("ops", [
    ["set=0x0022#0:4:u16=0"],  # portrait
    ["set=0x0022#0:32:u16=5"],  # Legal
    ["set=0x0022#0:32:u16=9"],  # A4
    ["set=0x0089#0:44:u16=1"],  # the DEVMODE's orientation
    ["set=0x0089#0:46:u16=9", "set=0x0089#0:50:u16=3000"],  # its paper size and width
])
def test_the_page_comes_from_the_printer_not_the_file(chart, ops):
    data = read(THREE)
    assert _boxes(chart, mutate.edit(data, ops)) == _boxes(chart, data)


def test_the_chart_is_centred_between_the_margins_and_ignores_the_anchor_x(chart):
    data = read(THREE)
    plain = _boxes(chart, data)
    left = _boxes(chart, mutate.edit(data, ["set=0x0022#0:12:u32=100"]))
    assert [b[0] - a[0] for a, b in zip(plain, left)] == [50] * 4
    assert _boxes(chart, mutate.edit(data, ["set=0x0022#0:36:u32=300"])) == plain
    # With centring off, the top box's centre is at the anchor x.
    off = _boxes(chart, mutate.edit(data, ["set=0x0022#0:10:u16=0", "set=0x0022#0:36:u32=300"]))
    root = min(off, key=lambda b: b[1])
    assert (root[0] + root[2]) // 2 == 300


def _set_title(data, text):
    tree = opx.parse(data)
    title = next(s for s, path in _sections(tree) if path[-1] == 0x4009)
    texts = [c for c in title.children if c.id == 0x0060]
    for k, t in enumerate(texts):
        t.payload = bytearray((text if k == 1 else "").encode("cp1252") + b"\0")
    return opx.fix_footer(opx.serialize(tree))


def test_the_anchor_y_is_a_page_position_kept_below_the_title(chart):
    data = read(THREE)

    def top(ops, title=None):
        d = mutate.edit(data, ops)
        return min(b[1] for b in _boxes(chart, _set_title(d, title) if title is not None else d))

    assert top(["set=0x0022#0:40:u32=300"]) == 345  # 300 + 22 + 22 + 1
    assert top(["set=0x0022#0:40:u32=300", "set=0x0022#0:20:u32=72"]) == 345  # the top margin isn't added
    # Below the title's block: top margin + 4 + a line per title line (31 + 2 at 14 points) + 4.
    assert top(["set=0x0022#0:40:u32=0"]) == 86
    assert top(["set=0x0022#0:40:u32=0"], title="") == 86  # an empty title still takes a line
    assert top(["set=0x0022#0:40:u32=0"], title="Title\rSecond") == 86 + 33
    assert top(["set=0x0022#0:40:u32=0", "set=0x0022#0:20:u32=72"]) == 86 + 72


def _set_root_texts(data, texts):
    from orgharness import trees

    tree = opx.parse(data)
    groups = next(s for s, path in _sections(tree) if path[-1] == 0x4006)
    boxes = next(s for s in groups.children if s.is_section and s.id == 0x4007)
    holders, current = [], None
    for child in boxes.children:
        if child.id == 0x0050:
            current = []
            holders.append(current)
        current.append(child)
    for k, lines in enumerate(texts):
        holder = opx.Item(id=0x4007, offset=0, payload=bytearray())
        holder.children = holders[k]
        trees._set_lines(holder, lines)
    return opx.fix_footer(opx.serialize(tree))


@pytest.mark.parametrize("texts, sizes", [
    # A top-level box only gets the sizes of the trees before it.
    ([["A", "B", "C", "D"], ["A very very wide line of text"]], [(38, 150), (363, 150)]),
    ([["A very very wide line of text"], ["A", "B", "C", "D"]], [(363, 51), (363, 150)]),
    ([[], ["A very very wide line of text"]], [(182, 38), (363, 51)]),
])
def test_top_level_trees_are_sized_in_turn(chart, texts, sizes):
    boxes = sorted(_boxes(chart, _set_root_texts(read(CO_WORKERS), texts)))
    assert [(b[2] - b[0], b[3] - b[1]) for b in boxes] == sizes


def test_top_level_boxes_share_through_a_level_the_sizing_doesnt_count(chart):
    """docs/rendering/box-size.md#how-the-program-sizes-boxes: a chart of top-level boxes alone has a table of levels
    (document object 100, 0x68) that counts no levels but has room for one. The boxes share their sizes through it as
    they are measured (0x44050A), but the driver (0x43F494) looks only at the levels it counts, so it never measures a
    box again: each takes only the sizes of the boxes before it."""
    from orgharness.sizing import SizingRecorder

    recorder = SizingRecorder()
    chart.open(_set_root_texts(read(CO_WORKERS), [["A", "B", "C", "D"], ["A very very wide line of text"]]),
               probes=[recorder])
    case = recorder.cases[0]
    before, after = (base64.b64decode(case[k]) for k in ("levelsBefore", "levelsAfter"))
    assert struct.unpack_from("<i", before, 0x10)[0] == 0 and len(before) == 0x14 + 0x28
    assert len(case["measures"]) == 2  # each box once
    assert struct.unpack_from("<i", after, 0x14 + 12)[0] == 363 - 2  # level 0's width: the wide box's, inside its border


def test_the_text_control_keeps_the_width_a_field_was_wrapped_at(chart):
    """docs/rendering/box-size.md#slips-the-program-makes: the sizing driver gives its text control a width of 32,000;
    the measure (0x440DAD) narrows it to wrap a field (message 0x472) and never widens it again, so the boxes measured
    after a wrapping one are measured at its width. A field that doesn't wrap is as wide either way: the children here
    show their text as usual."""
    from orgharness.measures import MeasureRecorder

    recorder = MeasureRecorder()
    scene = Scene.of(chart.open(read(os.path.join(REPO, "Samples", "Generated", "Text", "WrapOctagonRoot.opx")),
                                probes=[recorder], metafile=True))
    stores = [(c["group"], s["where"], s["width"]) for c in recorder.cases for s in c["stores"]]
    assert stores[:5] == [(0, "measured", 32000)] * 4 + [(0, "wrapped", 85)]
    assert stores[5:] == [(1, "measured", 85)] * 8
    assert {"Kid", "Other kid"} <= {t.text for t in scene.texts}


@pytest.mark.parametrize("text, widest", [("x wraps", 75 + 1), ("wraps x", 83)])
def test_the_text_controls_last_word_is_one_wider(chart, text, widest):
    """docs/rendering/text-control.md#slips-the-program-makes: the widest word (0x4F03B0) counts each word with the
    space after it, and the last word to the end with GetTextExtentPointA's result, 1, added."""
    from orgharness.generate import _wrap_edits
    from orgharness.textcontrol import TextControlRecorder

    recorder = TextControlRecorder()
    data = mutate.edit(trees.build([[]], texts={2: [text]}), _wrap_edits([[]], {2: [text]}, {(2, 0)}))
    chart.open(data, probes=[recorder])
    words = set()
    for case in recorder.cases:
        data = base64.b64decode(case["object"])
        runs, lines, length = struct.unpack_from("<3i", data, 0x10)
        at = 0x50 + 0x30 * lines + 0x50 * runs
        if data[at:at + length] == text.encode():
            words.add(struct.unpack_from("<i", data, 0x40)[0])
    assert words == {widest}


def _tree_scene(chart, name):
    verdict = chart.open(read(os.path.join(TREES, name)), metafile=True)
    return Scene.of(verdict)


def test_a_parent_below_the_top_is_centred_over_its_childrens_row(chart):
    # Tree02: box 2's children run 955..1914, their subtrees 533..1914. Its stem comes down at the middle of the row.
    scene = _tree_scene(chart, "Tree02.opx")
    assert any(l[0][0] == l[1][0] == 1434 and l[0][1] < 216 for l in scene.lines)
    # Tree27: box 3's children run 534..2055, but box 5's children reach out to 393.
    boxes = _tree_scene(chart, "Tree27.opx").boxes
    assert (1166, 183, 1423, 267) in boxes  # centred over 534..2055
    assert (1096, 86, 1353, 137) in boxes  # the top box: over the whole span, 393..2055


@pytest.mark.parametrize("name, root", [
    ("Tree00.opx", (1096, 86, 1353, 170)),  # two pages wide: centred on 1224
    ("Tree37.opx", (1095, 86, 1352, 203)),
])
def test_a_wide_chart_is_centred_across_the_pages_it_needs(chart, name, root):
    assert root in _tree_scene(chart, name).boxes


def _with_shadows(data, kind, v, h, boxes=None):
    tree = opx.parse(data)
    groups = next(s for s, path in _sections(tree) if path[-1] == 0x4006)
    k = 0
    for item, _ in groups.walk():
        if item.is_section:
            continue
        if item.id == 0x0051:
            k += 1
        if item.id == 0x0092 and (boxes is None or k in boxes):
            struct.pack_into("<Hhh", item.payload, 2, kind, v, h)
    return opx.fix_footer(opx.serialize(tree))


@pytest.mark.parametrize("kind, v, h, gap, above, below", [
    (0, 0, 0, 24, 0, 0),
    (1, 4, 4, 28, 0, 4),  # drop: |h| on the side h points to, |v| on the side v points to
    (1, 2, 6, 30, 0, 2),
    (1, -4, -4, 28, 4, 0),
    (3, 6, 2, 24, 0, 6),  # tapered: nothing at the sides
    (4, 2, 6, 36, 0, 2),  # flared: |h| on both sides
    (4, 2, -6, 36, 0, 2),
    (5, 2, 6, 36, 2, 2),  # raised: |h| on both sides, |v| above and below
    (7, 2, 6, 36, 2, 2),
    (9, 4, 4, 28, 0, 4),  # outline: as drop
])
def test_shadows_reserve_room_beside_their_boxes(chart, kind, v, h, gap, above, below):
    from orgharness import trees

    base = trees.build([[], [], []], texts={1: ["Root"], 2: ["A"], 3: ["B"], 4: ["C"]})
    scene = Scene.of(chart.open(_with_shadows(base, kind, v, h), metafile=True))
    outlines = sorted(b for b in scene.boxes if b[2] - b[0] in (38, 78) and b[3] - b[1] == 51)
    # The root moves down by its room above; its children by that, its room below and their own room above.
    root = next(b for b in outlines if b[2] - b[0] == 78 and b[1] == 86 + above)
    children = sorted(b for b in outlines if b[2] - b[0] == 38 and b[1] == 183 + above + below + above)
    assert len(children) == 3
    assert {b[0] - a[2] for a, b in zip(children, children[1:])} == {gap}
    assert root[3] - root[1] == 51  # box shadows don't change a box's size


# docs/rendering/connecting-lines.md and docs/rendering/drawing.md: connecting lines, their numbering and pens, and the title on wide charts


def _group_lines(tree, entries):
    """A tree whose groups' lines sections hold the given (segment, style, thickness) entries; its printed lines."""
    from orgharness import trees

    built = opx.parse(trees.build(tree, texts={1: ["Root"]}))
    groups = next(s for s, path in _sections(built) if path[-1] == 0x4006)
    for section in (c for c in groups.children if c.is_section and c.id == 0x400C):
        section.children = [
            opx.Item(id=0x0056, offset=0, payload=bytearray(struct.pack("<4H", 14, style, width, index) + bytes(6)))
            for index, style, width in entries]
    return opx.fix_footer(opx.serialize(built))


def _connecting(chart, data):
    scene = Scene.of(chart.open(data, metafile=True))
    edges = set()
    for l, t, r, b in scene.boxes:
        edges |= {((l, t), (r, t)), ((r, t), (r, b)), ((r, b), (l, b)), ((l, b), (l, t))}
    return {line: pen for line, pen in zip(scene.lines, scene.line_pens) if line not in edges and line[0] != line[1]}


@pytest.mark.parametrize("children, numbers", [
    (2, {0: ((612, 137), (612, 160)), 1: ((509, 160), (509, 183)), 2: ((715, 160), (715, 183)),
         3: ((509, 160), (612, 160)), 4: ((612, 160), (715, 160))}),
    # The stem meets the middle child's centre: the piece between them has no length, but keeps number 5.
    (3, {0: ((612, 137), (612, 160)), 1: ((406, 160), (406, 183)), 2: ((612, 160), (612, 183)),
         3: ((818, 160), (818, 183)), 4: ((406, 160), (612, 160)), 5: None, 6: ((612, 160), (818, 160))}),
    (4, {0: ((612, 137), (612, 160)), 4: ((921, 160), (921, 183)), 5: ((303, 160), (509, 160)),
         6: ((509, 160), (612, 160)), 7: ((612, 160), (715, 160)), 8: ((715, 160), (921, 160)), 9: None}),
])
def test_connecting_line_segments_are_numbered_stem_drops_then_pieces(chart, children, numbers):
    tree = [[] for _ in range(children)]
    every = _connecting(chart, _group_lines(tree, []))
    for index, segment in numbers.items():
        gone = set(every) - set(_connecting(chart, _group_lines(tree, [(index, 0, 2)])))
        assert gone == ({segment} if segment else set())


def test_segment_0_sets_the_thickness_of_every_segment(chart):
    tree = [[], [], []]
    assert {pen["width"] for pen in _connecting(chart, _group_lines(tree, [(0, 1, 12)])).values()} == {12}
    # Another segment's entry doesn't change thickness; the last entry for segment 0 wins.
    assert {pen["width"] for pen in _connecting(chart, _group_lines(tree, [(3, 1, 12)])).values()} == {2}
    assert {pen["width"] for pen in _connecting(chart, _group_lines(tree, [(0, 1, 12), (0, 1, 6)])).values()} == {6}


def test_co_workers_hang_from_a_joining_line_without_a_stem(chart):
    lines = set(_connecting(chart, read(CO_WORKERS)))
    assert lines == {((509, 63), (509, 86)), ((509, 63), (612, 63)), ((612, 63), (702, 63)), ((702, 63), (702, 86))}


def test_the_title_is_centred_across_the_pages_the_chart_needs(chart):
    one = Scene.of(chart.open(read(THREE), metafile=True)).text_at("Organization Chart Title")
    two = _tree_scene(chart, "Tree20.opx").text_at("Organization Chart Title")
    assert [t.x for t in one] == [462] and [t.x for t in two] == [462 + 612]


def test_the_title_wraps_to_the_page_less_an_inset_of_4_each_side(chart):
    # "Organization Chart Title" is 299 wide at 14 points: it fits a page 307 wide between its margins, not 306.
    def title(usable, left=300):
        data = mutate.edit(trees.build([], texts={1: ["Bo"]}),
                           [f"set=0x0022#0:12:u32={left}", f"set=0x0022#0:16:u32={1224 - left - usable}"])
        scene = Scene.of(chart.open(data, metafile=True))
        top = min(b[1] for b in scene.boxes)
        return [t.text for t in sorted(scene.texts, key=lambda t: t.y) if t.y < top], top

    assert title(306) == (["Organization Chart", "Title"], 119)  # between words, a line of 33 more
    assert title(307) == (["Organization Chart Title"], 86)
    # Within a word too long on its own; the chart starts below all eight lines.
    assert title(58, left=583) == (["Org", "ani", "zati", "on", "Ch", "art", "Titl", "e"], 86 + 7 * 33)


# docs/rendering/connecting-lines.md and docs/rendering/drawing.md: how boxes and lines are drawn


GENERATED = os.path.join(REPO, "Samples", "Generated")


def _scene(chart, *parts):
    return Scene.of(chart.open(read(os.path.join(REPO, "Samples", *parts)), metafile=True))


@pytest.mark.parametrize("name, on", [("BorderLineDashed.opx", 6), ("BorderLineDotted.opx", 2)])
def test_a_patterned_line_is_one_clipped_line_per_dash(chart, name, on):
    scene = _scene(chart, "Generated", "Border", name)
    top = [(line, clip) for line, clip in zip(scene.lines, scene.line_clips) if line[0][1] == line[1][1] == 86]
    # Each dash runs from the edge's start, clipped to the dash; the first clip starts 100 before the line.
    assert top[0] == (((534, 86), (534 + on, 86)), (434, -14, 534 + on, 186))
    second = 534 + on + 2  # one unit off
    assert top[1] == (((534, 86), (second + on, 86)), (second, -14, second + on, 186))
    # The pattern stops one unit (the pen width, 2) short of the end, and a last unit closes the line.
    assert top[-1] == (((688, 86), (690, 86)), (688, -14, 790, 186))
    assert top[-2][1][2] == 688
    # The bottom edge is cut from its left end too.
    bottom = [line for line in scene.lines if line[0][1] == line[1][1] == 236]
    assert bottom[0] == ((534, 236), (534 + on, 236))


def test_connecting_lines_are_clipped_at_the_boxes_they_meet(chart):
    scene = _scene(chart, "Generated", "Structure", "ThreeSubordinates.opx")
    clips = {line: clip for line, clip in zip(scene.lines, scene.line_clips)}
    assert clips[((612, 236), (612, 259))] == (512, 236, 712, 359)  # the stem, at the parent
    assert clips[((406, 259), (406, 282))] == (306, 159, 506, 282)  # a drop, at the child
    assert clips[((406, 259), (612, 259))] is None  # the joining line isn't clipped
    single = _scene(chart, "Generated", "Structure", "Subordinate.opx")
    assert dict(zip(single.lines, single.line_clips))[((612, 236), (612, 282))] == (512, 236, 712, 282)


@pytest.mark.parametrize("name, outer, inner, inset", [
    ("DoubleBorder1.opx", 2, 4, 5), ("DoubleBorder2.opx", 4, 2, 5), ("DoubleBorder3.opx", 2, 6, 6),
    ("DoubleBorder4.opx", 6, 2, 6), ("DoubleBorder5.opx", 2, 8, 7), ("DoubleBorder6.opx", 8, 2, 7),
])
def test_a_double_borders_inner_line_is_inset_by_half_each_line_and_the_gap(chart, name, outer, inner, inset):
    assert inset == outer // 2 + 2 + inner // 2
    scene = _scene(chart, "Border", name)
    (l, t, r, b), = scene.boxes
    tops = {(line[0][0], line[0][1]): pen["width"] for line, pen in zip(scene.lines, scene.line_pens)
            if line[0][1] == line[1][1] and line[0][0] < line[1][0]}
    assert tops == {(l, t): outer, (l + inset, t + inset): inner}


def test_a_default_fill_is_not_painted(chart):
    assert _scene(chart, "Generated", "Colour", "BoxDefault.opx").boxes == []
    assert len(_scene(chart, "Generated", "Colour", "Box00.opx").boxes) == 1


@pytest.mark.parametrize("name, step", [
    ("Shadow3.opx", lambda k: (-k, k, -k, k)),  # block (4, -4): moved k each way
    ("Shadow4.opx", lambda k: (k, k, -k, k)),  # tapered down: k down, k in from each side
    ("Shadow5.opx", lambda k: (-k, k, k, k)),  # flared down: k down, k out on each side
])
def test_stepped_shadows_are_outlines_one_unit_apart(chart, name, step):
    scene = _scene(chart, "Generated", "Shadow", name)
    (l, t, r, b), = scene.boxes
    tops = {(line[0], line[1]) for line in scene.lines if line[0][1] == line[1][1] and line[0][0] < line[1][0]}
    for k in range(1, 5):
        dl, dt, dr, _ = step(k)
        assert ((l + dl, t + dt), (r + dr, t + dt)) in tops


def test_a_box_is_drawn_after_its_groups_shadow_fill_text_then_border(chart):
    from orgharness import trees

    verdict = chart.open(trees.build([[]], texts={1: ["R"], 2: ["A"]}), metafile=True)
    order = []
    for name, _, args, transform in verdict.drawing["metafile"]:
        if name == "Text":
            order.append(args[1].decode())
        elif name in ("Polygon", "Line"):
            kind = "fill" if name == "Polygon" else "line"
            if not order or order[-1] != kind:
                order.append(kind)
    # The title; the group's line, then the child (fill, text, border); then the parent the same way.
    assert order == ["Organization Chart Title", "line", "fill", "A", "line", "fill", "R", "line"]


def test_a_clip_stays_where_it_was_set_when_the_origin_moves(chart):
    # The program clips a box's text to the box, then moves the window origin to draw the box. GDI keeps the clip
    # where it was set, so the text's clip is the box's own area (the harness once moved it with the origin, which
    # hid the text of most boxes).
    verdict = chart.open(read(os.path.join(TREES, "Tree07.opx")), metafile=True)
    clips = {args[1]: transform[5] for name, _, args, transform in verdict.drawing["metafile"] if name == "Text"}
    assert clips[b"Operations"] == (-10, -10, 249, 109)
    assert clips[b"Product Manager"] == (-10, -10, 249, 76)


# docs/rendering/columns.md: the column arrangements (styles 2–5), on labelled trees: each box's text is its number


def _labelled(chart, tree, styles, texts=None):
    """Lay out a tree whose boxes say their numbers; return each box's outline (text-list boxes have none, so
    their text's origin stands in) and the scene."""
    from orgharness import trees

    def count(t):
        return 1 + sum(count(c) for c in t)

    labels = {b: [f"B{b}"] for b in range(1, count(tree) + 1)}
    labels.update(texts or {})
    verdict = chart.open(trees.build(tree, texts=labels, styles=styles), metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    found = {}
    for t in scene.texts:
        if t.text.startswith("B") and t.text[1:].isdigit():
            for box in scene.boxes:
                if box[0] <= t.x <= box[2] and box[1] <= t.y <= box[3]:
                    found[int(t.text[1:])] = box
    return found, scene


def _verticals(scene, below):
    return sorted({l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) == below})


@pytest.mark.parametrize("n", [1, 4, 10, 20, 32])
def test_a_columns_line_is_an_eighth_of_the_parents_width_in(chart, n):
    from orgharness import trees

    verdict = chart.open(trees.build([[], []], texts={1: ["W" * n], 2: ["a"], 3: ["b"]}, styles={1: 2}), metafile=True)
    scene = Scene.of(verdict)
    root = min(scene.boxes, key=lambda b: b[1])
    rect_left, width = root[0] + 1, root[2] - root[0] - 2
    assert _verticals(scene, root[3])[0] == rect_left + (width + 4) // 8 - 2  # round(width / 8), halves up


@pytest.mark.parametrize("kind, v, h, room", [
    (0, 0, 0, 0),
    (1, 0, 8, 8),  # drop: |h| on the side it points to
    (1, 0, -12, 12),
    (1, 0, 16, 16),
    (2, 6, 8, 8),  # block, as drop
    (3, 6, 8, 0),  # tapered: nothing at the sides
    (4, 6, 8, 16),  # flared: |h| on both sides
])
def test_a_columns_line_counts_the_parents_shadow_room_in_its_width(chart, kind, v, h, room):
    from orgharness import trees

    base = trees.build([[]], texts={1: ["Frances Long-Name", "T"], 2: ["Box 2", "T"]}, styles={1: 2})
    scene = Scene.of(chart.open(_with_shadows(base, kind, v, h), metafile=True))
    # The box, not its shadow: the outline with its left side drawn as a line from its bottom up.
    root = next(b for b in scene.boxes if b[2] - b[0] == 276 and ((b[0], b[3]), (b[0], b[1])) in
                {(tuple(l[0]), tuple(l[1])) for l in scene.lines})
    rect_left, width = root[0] + 1, root[2] - root[0] - 2
    assert _verticals(scene, root[3])[0] == rect_left + (width - 12 + room) // 8


@pytest.mark.parametrize("style", [12, 22])
@pytest.mark.parametrize("kind, v, h, beyond", [
    (0, 0, 0, 0),
    (1, 0, 8, 0),  # a drop shadow right keeps no room on the left
    (1, 0, -12, 12),
    (4, 6, 8, 8),  # flared: 8 each side
])
def test_hung_columns_line_their_boxes_up_with_the_parents_shadow_room_on_its_left(chart, style, kind, v, h, beyond):
    from orgharness import trees

    base = trees.build([[], []], texts={1: ["Frances Long-Name", "T"], 2: ["Box 2", "T"], 3: ["Another box here"]},
                       styles={1: style})
    scene = Scene.of(chart.open(_with_shadows(base, kind, v, h, boxes={1}), metafile=True))
    lines = {(tuple(l[0]), tuple(l[1])) for l in scene.lines}
    # The boxes, not their shadows: outlines with their left side drawn as a line from the bottom up.
    boxes = sorted((b for b in scene.boxes if ((b[0], b[3]), (b[0], b[1])) in lines), key=lambda b: b[1])
    root, children = boxes[0], boxes[1:]
    assert len(children) == 2
    if style == 22:  # right edges, mirrored but with the room on the left
        assert {b[2] for b in children} == {root[2] + beyond}
    else:
        assert {b[0] for b in children} == {root[0] - beyond}


@pytest.mark.parametrize("children, near", [(1, 22), (2, 23), (3, 23)])
def test_a_columns_only_box_is_one_nearer_its_line(chart, children, near):
    boxes, scene = _labelled(chart, [[] for _ in range(children)], {1: 2})
    line = _verticals(scene, boxes[1][3])[0]
    assert boxes[2][0] - line == near


def test_column_boxes_count_against_a_neighbours_subtree_at_their_heights(chart):
    # B2's column B4–B6; B3's child B7 has six children, a row two levels down. B8 is pushed clear of the
    # column box B5 beside it at the same height, though B5 is a level higher in the tree.
    boxes, _ = _labelled(chart, [[[], [], []], [[[], [], [], [], [], []]]], {2: 2})
    assert boxes[8][0] == boxes[5][2] + 24


def test_pairs_put_odd_boxes_left_and_even_right_of_the_parents_line(chart):
    boxes, scene = _labelled(chart, [[], [], [], []], {1: 3})
    line = _verticals(scene, boxes[1][3])[0]
    assert boxes[2][2] == boxes[4][2] == line - 23
    assert boxes[3][0] == boxes[5][0] == line + 23


@pytest.mark.parametrize("n, offset", [(4, 23), (8, 27), (16, 53)])
def test_a_right_pair_stands_off_as_far_as_its_subtree_below_starts_in(chart, n, offset):
    # B3's text-list child hangs from a line that far in from B3's left; B3 moves out to match.
    boxes, scene = _labelled(chart, [[[]], [[]]], {1: 3, 2: 0, 3: 5}, texts={2: ["B2", "W" * n], 3: ["B3", "W" * n]})
    line = _verticals(scene, boxes[1][3])[0]
    assert boxes[3][0] - line == offset


def test_fours_hang_from_two_lines_with_the_parent_between(chart):
    boxes, scene = _labelled(chart, [[], [], [], [], []], {1: 4})
    verticals = {l[0][0] for l in scene.lines if l[0][0] == l[1][0] and l[0][1] != l[1][1]}
    first, second = boxes[2][2] + 23, boxes[4][2] + 23  # a near gap right of each line's left box
    assert {first, second} <= verticals
    assert boxes[3][0] == first + 23 and boxes[5][0] == second + 23
    assert (first + second) // 2 == (boxes[1][0] + boxes[1][2]) // 2  # the parent midway
    assert boxes[4][0] - boxes[3][2] == 24  # the middle columns


def test_fours_of_two_put_the_parent_where_the_second_line_would_be(chart):
    boxes, _ = _labelled(chart, [[], []], {1: 4}, texts={2: ["B2", "aaaaaaaaaa"]})
    assert (boxes[1][0] + boxes[1][2]) // 2 - boxes[3][2] == 23


def test_a_text_list_is_text_alone_one_line_apart(chart):
    from orgharness import trees

    verdict = chart.open(trees.build([[], [], []], texts={1: ["Root"], 2: ["Alpha"], 3: ["Beta"], 4: ["Gamma"]},
                                     styles={1: 5}), metafile=True)
    scene = Scene.of(verdict)
    assert len(scene.boxes) == 1  # only the root has an outline
    origins = {args[1]: (args[0][0] - t[1][0], args[0][1] - t[1][1], t[5]) for name, _, args, t in
               verdict.drawing["metafile"] if name == "Text"}
    alpha, beta = origins[b"Alpha"], origins[b"Beta"]
    root = scene.boxes[0]
    branch = sorted(l for l in scene.lines if l[0][1] == l[1][1] and l[0][1] > root[3])[0]
    assert alpha[0] == branch[1][0] + 7  # the text starts 7 in from where the branch ends
    assert branch[0][1] == alpha[1] - 25 + 17  # joined at the first line's middle (33 high, halves down)
    assert beta[1] - alpha[1] == 33 + 14  # a line apart, then the vertical gap
    assert alpha[2] == (-8, 0, alpha[2][2], 33)  # no top inset: the clip starts at the line


def test_a_columns_overhang_is_kept_clear_left_of_its_line(chart):
    # B2 is a text list of one under B1, with pairs below it reaching left of it but not across B1's line. The chart
    # is centred as if it reached that far (the overhang) left of the line, not as its boxes alone reach.
    boxes, scene = _labelled(chart, [[[], []]], {1: 5, 2: 3})
    line = _verticals(scene, boxes[1][3])[0]
    branch_end = max(l[1][0] for l in scene.lines if l[0][1] == l[1][1] and l[0][0] == line)  # B2's left
    overhang = branch_end - boxes[3][0]
    right = max(b[2] for b in boxes.values())
    assert overhang > 0 and boxes[3][0] > line - overhang
    assert (line - overhang + right) // 2 == 612
    assert (boxes[3][0] + right) // 2 != 612


# docs/rendering/page.md, docs/rendering/text.md and docs/rendering/rows.md: space before a box, centring down the page and across pages, text shadows


def _outlines(chart, data):
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted
    return sorted(Scene.of(verdict).boxes, key=lambda b: (b[1], b[0]))


def test_space_before_a_box_widens_the_gap_before_it_but_not_before_the_first(chart):
    from orgharness import trees

    base = trees.build([[], [], []], texts={1: ["R"], 2: ["A"], 3: ["B"], 4: ["C"]})
    plain = _outlines(chart, base)
    second = _outlines(chart, mutate.edit(base, ["set=0x0051#2:20:u32=50"]))
    assert second[2][0] - second[1][2] == plain[2][0] - plain[1][2] + 50
    assert _outlines(chart, mutate.edit(base, ["set=0x0051#1:20:u32=50"])) == plain  # the first box


@pytest.mark.parametrize("tree, top_margin, bottom_margin", [([], 0, 0), ([[]], 0, 0), ([[[[]]]], 0, 0),
                                                            ([[]], 100, 0), ([[]], 0, 100)])
def test_centring_down_the_page_is_between_the_title_and_the_bottom_margin(chart, tree, top_margin, bottom_margin):
    from orgharness import trees

    edits = ["set=0x0022#0:8:u16=1", f"set=0x0022#0:20:u32={top_margin}", f"set=0x0022#0:24:u32={bottom_margin}"]
    boxes = _outlines(chart, mutate.edit(trees.build(tree, texts={1: ["R"]}), edits))
    top, bottom = boxes[0][1], max(b[3] for b in boxes)
    title_bottom = top_margin + 4 + 33 + 4
    # as if the chart started 39 (22 + 22 - 5) above its top boxes, rounding down the page
    assert top == -(-(title_bottom + 1584 - bottom_margin + 39 - (bottom - top)) // 2)


@pytest.mark.parametrize("left, right, children, first", [(0, 0, 7, 252), (72, 72, 7, 252), (200, 100, 7, 302),
                                                          (72, 72, 4, 674)])
def test_a_wide_chart_is_centred_between_the_margins_across_its_pages(chart, left, right, children, first):
    from orgharness import trees

    texts = {b: ["Director of Finance"] for b in range(1, children + 2)}
    edits = [f"set=0x0022#0:12:u32={left}", f"set=0x0022#0:16:u32={right}"]
    boxes = _outlines(chart, mutate.edit(trees.build([[] for _ in range(children)], texts=texts), edits))
    assert min(b[0] for b in boxes if b[1] > 150) == first


def _text_shadow(data, kind, v, h):
    tree = opx.parse(data)
    groups = next(s for s, path in _sections(tree) if path[-1] == 0x4006)
    text = next(s for s, _ in groups.walk() if s.is_section and s.id == 0x4008)
    for style in (c for c in text.children if c.is_section and c.id == 0x4010):
        for prop, value in [(0x0E, kind), (0x0C, v & 0xFFFFFFFF), (0x0D, h & 0xFFFFFFFF)]:
            style.children.append(opx.Item(id=0x0061, offset=0, payload=bytearray(struct.pack("<HIH", prop, value, 0))))
    return opx.fix_footer(opx.serialize(tree))


@pytest.mark.parametrize("kind, v, h, wider, taller", [
    (1, 1, 1, 1, 2), (1, 2, 2, 2, 4), (1, 3, 1, 1, 6), (1, -2, -2, 0, 4), (2, 2, 2, 2, 4),
    (7, 1, 1, 1, 4), (7, 2, 2, 2, 8), (7, 3, 1, 1, 12), (7, -2, -2, 2, 8), (8, 2, 2, 2, 8),
])
def test_a_text_shadow_enlarges_its_box(chart, kind, v, h, wider, taller):
    from orgharness import trees

    base = trees.build([], texts={1: ["Name", "Title"]})  # two lines
    plain = _outlines(chart, base)[0]
    shadowed = _outlines(chart, _text_shadow(base, kind, v, h))[0]
    assert shadowed[2] - shadowed[0] - (plain[2] - plain[0]) == wider
    assert shadowed[3] - shadowed[1] - (plain[3] - plain[1]) == taller


# The whole chart: the metafile area


def test_a_larger_metafile_area_takes_in_the_whole_chart_without_moving_it(chart):
    from orgharness.app import WHOLE_CHART

    data = read(os.path.join(REPO, "Samples", "Generated", "StyledTrees", "Styled06.opx"))
    first = Scene.of(chart.open(data, metafile=True)).boxes
    whole = Scene.of(chart.open(data, metafile=True, area=WHOLE_CHART)).boxes
    assert (len(first), len(whole)) == (7, 27)
    assert set(first) <= set(whole)


# Style 6: stacks (docs/rendering/lists-and-stacks.md)


def _stack_scene(chart, tree, styles, ops=(), texts=None):
    from orgharness import trees

    def count(t):
        return 1 + sum(count(c) for c in t)

    labels = {b: [f"B{b}"] for b in range(1, count(tree) + 1)}
    labels.update(texts or {})
    verdict = chart.open(mutate.edit(trees.build(tree, texts=labels, styles=styles), list(ops)), metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    found = {}
    for t in scene.texts:
        if t.text.startswith("B") and t.text[1:].isdigit():
            for box, pen in zip(scene.boxes, scene.box_pens):
                if box[0] <= t.x <= box[2] and box[1] <= t.y <= box[3]:
                    found[int(t.text[1:])] = (box, pen, t)
    return found, scene


def _frame(scene):
    """The stack's frame: the vertical lines longer than any box, as (left, right, top, bottom)."""
    verticals = sorted(l for l in scene.lines if l[0][0] == l[1][0] and abs(l[0][1] - l[1][1]) > 60)
    xs = sorted({l[0][0] for l in verticals})
    ys = [y for l in verticals for _, y in l]
    return xs[0], xs[-1], min(ys), max(ys)


def test_a_stacked_box_is_a_fill_without_a_border_or_top_inset(chart):
    boxes, scene = _stack_scene(chart, [[], []], {1: 6})
    (box, pen, text) = boxes[2]
    assert pen["style"] == 5  # a null pen: just the fill
    assert box[3] - box[1] == 33  # one line of text and no top or bottom inset
    assert text.y - box[1] == 25 and text.x - box[0] == 8  # the text starts at its top and its left inset
    edges = {((box[0], box[1]), (box[2], box[1])), ((box[0], box[3]), (box[2], box[3]))}
    assert not edges & set(scene.lines)


@pytest.mark.parametrize("code, outer", [(0, 0), (10, 1), (1, 2), (12, 4), (14, 8)])
def test_a_stack_hangs_its_boxes_in_a_frame(chart, code, outer):
    boxes, scene = _stack_scene(chart, [[[]], []], {1: 6, 2: 0}, [f"set=0x0053#*:2:u16={code}"])
    larger = outer - outer // 2
    parent, first, second, child = boxes[1][0], boxes[2][0], boxes[3][0], boxes[4][0]
    # the parent's outline bottom, the joining gap (offset 10 + o/2) and the frame's top (offset 12 + o')
    frame_top = parent[3] + 22 + outer // 2 + 22 + larger
    assert first[1] == frame_top + larger
    # the first box's group hangs from its rectangle's bottom (offset 10, then offset 12 + o/2 to the child's
    # outline); the next box comes offset 16 + o' below its subtree
    assert child[1] - first[3] == 22 + 22 + outer // 2
    assert second[1] == child[3] + 14 + larger
    if outer == 0:
        assert all(l[0][0] == l[1][0] == 611 for l in scene.lines)  # no border, no frame: just the lines
    else:
        left, right, top, bottom = _frame(scene)
        assert (top, bottom) == (frame_top, second[3] - larger + outer)
        # o outside the subtrees, a stacked box counting as its rectangle shrunk by o
        assert (left, right) == (child[0] - outer, child[2] + outer)


def test_a_stacks_subtrees_are_centred_within_the_widest(chart):
    boxes, scene = _stack_scene(chart, [[[[], [], []], []], []], {1: 6, 2: 0, 3: 0})
    left, right, _, _ = _frame(scene)
    assert (left, right) == (506, 717)  # 2 outside B6..B8
    # B3, childless, sits in the middle of the widest subtree; B2 is over its own children, not centred
    assert (boxes[3][0][0] + boxes[3][0][2]) // 2 == (left + right) // 2 == (boxes[1][0][0] + boxes[1][0][2]) // 2
    assert boxes[2][0][0] == 625


def test_a_childless_box_right_of_a_line_only_clears_its_own_height(chart):
    """docs/rendering/columns.md: right of a pairs line, a box with groups below clears the whole subtree beside it; a childless
    one stands the near gap from the line, above the row under its neighbour."""
    row3 = [[], [], []]
    boxes, _ = _stack_scene(chart, [row3, []], {1: 3, 2: 0})  # B2 left with a row below, B3 right and childless
    line = (boxes[1][0][0] + boxes[1][0][2]) // 2
    assert boxes[3][0][0] - line == 23
    boxes, _ = _stack_scene(chart, [row3, [[]]], {1: 3, 2: 0, 3: 5})  # B3 now has a text list below
    line = (boxes[1][0][0] + boxes[1][0][2]) // 2
    assert boxes[3][0][0] - line == 78  # clear of B2's row


def _column_gap(chart, tree, styles):
    """How far a column's boxes stand right of its line, below B2 (the root's only child)."""
    boxes, scene = _stack_scene(chart, tree, {1: 0, **styles})
    b2 = boxes[2][0]
    x = next(l[0][0] for l in scene.lines
             if l[0][0] == l[1][0] and b2[0] < l[0][0] < b2[2] and min(l[0][1], l[1][1]) == b2[3])
    return sorted({b[0] - x for n, (b, _, _) in boxes.items() if n > 2 and b[1] > b2[3] and 0 < b[0] - x < 40})


def test_a_columns_boxes_are_nearer_when_all_but_the_last_have_columns_below(chart):
    """docs/rendering/columns.md: 22 from the line instead of 23 when every box but the last has a column or text list below."""
    c1 = [[]]
    assert _column_gap(chart, [[[], []]], {2: 2}) == [23]
    assert _column_gap(chart, [[c1, []]], {2: 2, 3: 2}) == [22]  # the first of two has a column
    assert _column_gap(chart, [[c1, []]], {2: 2, 3: 5}) == [22]  # or a text list
    assert _column_gap(chart, [[c1, [], []]], {2: 2, 3: 2}) == [23]  # the second of three hasn't
    assert _column_gap(chart, [[c1, c1, c1]], {2: 2, 3: 2, 4: 2, 5: 2}) == [22]
    assert _column_gap(chart, [[[], c1]], {2: 2, 3: 2}) == [23]  # only the last


@pytest.mark.parametrize("pen", [1, 2, 4, 8])
def test_a_column_line_keeps_from_its_neighbour_by_its_pen(chart, pen):
    """docs/rendering/columns.md: beside a neighbour's row, a column's line stands 23 + floor(w/2) from the row's last
    outline, or 23 + 2 floor(w/2) for one box with nothing below; that box stands 23 - floor(w/2) from the line."""
    row3 = [[], [], []]

    def measure(column):
        boxes, scene = _stack_scene(chart, [row3, column], {1: 0, 2: 0, 3: 2}, ops=[f"set=0x0056#*:4:u16={pen}"])
        b3 = boxes[3][0]
        x = next(l[0][0] for l in scene.lines
                 if l[0][0] == l[1][0] and b3[0] < l[0][0] < b3[2] and min(l[0][1], l[1][1]) == b3[3])
        row = max(boxes[n][0][2] for n in (4, 5, 6))
        return x - row, boxes[7][0][0] - x

    assert measure([[], []]) == (23 + pen // 2, 23)
    assert measure([[]]) == (23 + 2 * (pen // 2), 23 - pen // 2)


def test_a_chart_from_another_edition_gets_insets_of_8(chart):
    """docs/format/versions.md: when 0x0002 offset 2 isn't 4, every template's insets become 8; this edition's charts keep theirs."""
    one = read(os.path.join(REPO, "Samples", "Layout", "OneBox.opx"))
    insets = [f"set=0x0023#*:{2 + 2 * i}:u16=4" for i in range(4)]

    def saved_insets(ops):
        saved = chart.open(mutate.edit(one, insets + ops), save=True).saved
        return {tuple(struct.unpack_from("<4H", r.payload, 2)) for r, _ in opx.parse(saved).root.walk()
                if not r.is_section and r.id == 0x0023}

    assert saved_insets([]) == {(4, 4, 4, 4)}
    assert saved_insets(["set=0x0002:2:u16=2"]) == {(8, 8, 8, 8)}


def _as_another_edition(chart, data, ops=()):
    """The program's save of a chart marked as another edition's (writer id 2), and the lines of its message."""
    result = chart.open(mutate.edit(data, list(ops) + ["set=0x0002:2:u16=2"]), save=True)
    lines = [line for message in result.shown or [] for line in message.split("\n")[1:] if line.strip()]
    return opx.parse(result.saved), lines


def _boxes_by_group_style(saved, record_id, read):
    """Per box in file order: its group's style (0x0042 offset 12) and `read` of its record `record_id`, or None."""
    out, style = [], None
    for item, depth in saved.root.walk():
        if item.is_section:
            continue
        if item.id == 0x0042:
            style = _u16(item, 12)
        elif item.id == 0x0051:
            out.append([style, None, depth])
        elif item.id == record_id and out and depth >= out[-1][2]:
            out[-1][1] = read(item, out[-1][1])
    return [(style, value) for style, value, _ in out]


def test_another_editions_spacing_is_checked_per_group(chart):
    """docs/format/versions.md#the-spacing: a group's spacing is its last box's 0x0054 offsets 10-16; when it isn't the
    default, the group is reset (0x42A1AF from 0x49B1F1) and a text list's boxes keep a 0x0054 with a stacking gap of 0.
    Other groups are left alone."""
    data = trees.build([[[], []], [[], []]], styles={2: 5})
    canvas = next(r for r in opx.parse(data).records() if r.id == 0x0054)
    wide = bytearray(canvas.payload)
    struct.pack_into("<H", wide, 10, 40)
    spacing = lambda item, _: struct.unpack_from("<4H", item.payload, 10)  # noqa: E731

    saved, message = _as_another_edition(chart, data)
    assert "Change the spacing between boxes" not in message
    assert all(value is None for _, value in _boxes_by_group_style(saved, 0x0054, spacing))

    saved, message = _as_another_edition(chart, data, [f"insert=0x0092#4:0x0054:{wide.hex()}"])  # the text list's last box
    assert "Change the spacing between boxes" in message
    assert _boxes_by_group_style(saved, 0x0054, spacing) == [
        (0, None), (0, None), (0, None), (5, (22, 22, 22, 0)), (5, (22, 22, 22, 0)), (0, None), (0, None)]


def test_another_editions_new_texts_follow_the_text_list(chart):
    """docs/format/versions.md#the-texts-made-anew: a field the conversion makes anew is aligned 2 (text-style property 7)
    in a text list's box and 1 elsewhere (0x499E67)."""
    tree = opx.parse(trees.build([[[], []]], styles={2: 5}))
    for item, _ in list(tree.root.walk()):
        if item.is_section and item.id == 0x4008:  # every box loses its last field
            del item.children[max(i for i, c in enumerate(item.children) if c.id == 0x0011):]

    def last_alignment(item, value):
        return _u32(item, 2) if _u16(item, 0) == 7 else value

    saved, _ = _as_another_edition(chart, opx.serialize(tree))
    assert _boxes_by_group_style(saved, 0x0061, last_alignment) == [(0, 1), (0, 1), (5, 2), (5, 2)]


def _named_groups(saved):
    """Each group: its boxes' first texts, its parent box's, and its line records {segment: style}, in file order."""
    groups, names, box = [], {}, None
    for item, depth in saved.root.walk():
        if item.id == 0x0041:
            groups.append([[], _u16(item, 8), {}])
        elif item.id == 0x0050:
            box = _u16(item, 0)
        elif item.id == 0x0060 and box is not None and groups:
            names[box] = bytes(item.payload[:-1]).decode("cp1252")
            groups[-1][0].append(names[box])
            box = None
        elif item.id == 0x0056 and depth > 4 and groups:
            groups[-1][2][_u16(item, 6)] = _u16(item, 2)
    return [(" ".join(boxes), names.get(parent), lines) for boxes, parent, lines in groups]


def _named_tree(tree, names, **kwargs):
    """A tree whose boxes, numbered as trees numbers them, show these names; "-" for a silent position."""
    return trees.build(tree, texts={n + 1: name for n, name in enumerate(names) if name != "-"}, **kwargs)


@pytest.mark.parametrize("tree, names, hide, expected", [
    # An assistant group that loses its assistants goes, and the group below its silent position hangs from the manager.
    ([[("A", []), []]], "R X A - C", [2], [("R", None, {}), ("X", "R", {}), ("C", "X", {})]),
    # Co-managers whose box is hidden go in its place as ordinary boxes; their group's silent position isn't written,
    # so the group below hangs from the first of them.
    ([["M", "M", [], []], []], "R X Y M N C D", [1], [("R", None, {}), ("M N Y", "R", {}), ("C D", "M", {})]),
])
def test_another_editions_hidden_boxes(chart, tree, names, hide, expected):
    """docs/format/versions.md#the-hidden-boxes: the hidden boxes go as in a .ORG import, from groups already split."""
    saved, message = _as_another_edition(chart, _named_tree(tree, names.split()), [f"set=0x0051#{i}:6:u16=1" for i in hide])
    assert "Exclude hidden boxes" in message
    assert _named_groups(saved) == expected


def test_another_editions_hidden_assistants_go_before_others_join_them(chart):
    """docs/format/versions.md#the-hidden-boxes: a hidden manager's assistants join the assistants above only after
    those have lost their hidden boxes. When that leaves none, the group they were in goes, and the hidden manager's
    assistants' group takes its place with its own id."""
    data = _named_tree(["A", [["A", []], []]], "R A - B C D A2 - E".split())  # groups 0 to 5, in that order
    ids = lambda saved: [_u16(r, 2) for r in saved.records() if r.id == 0x0041]  # noqa: E731
    saved, _ = _as_another_edition(chart, data, [f"set=0x0051#{i}:6:u16=1" for i in (1, 3, 4)])  # A, B and C
    assert [g[0] for g in _named_groups(saved)] == ["R", "A2", "D E"]
    assert ids(saved) == [0, 4, 5]
    saved, _ = _as_another_edition(chart, data, [f"set=0x0051#{i}:6:u16=1" for i in (3, 4)])  # B and C
    assert [g[0] for g in _named_groups(saved)] == ["R", "A A2", "D E"]
    assert ids(saved) == [0, 1, 5]


def test_another_editions_hidden_boxes_move_their_lines(chart):
    """docs/format/org.md#moving-lines: a group of two loses its second box; the row laid out 5 segments, so those from 5
    become default, segments 3 and 4 move down over 2, and the group is cut to 8 segments, keeping a copy of 4 at 4."""
    tree = opx.parse(_named_tree([[], [[], []]], "R A B C D".split()))
    groups = [s for s, path in _sections(tree) if path[-1] == 0x400C]
    for segment in range(1, 8):
        groups[2].children.append(opx.Item(id=0x0056, offset=0, payload=bytearray(
            struct.pack("<4H6x", 14, 3 if segment % 2 else 0, 2, segment))))
    saved, _ = _as_another_edition(chart, opx.serialize(tree), ["set=0x0051#4:6:u16=1"])
    assert _named_groups(saved)[2] == ("C", "B", {1: 3, 2: 3, 3: 0, 4: 0})


def test_another_editions_hidden_top_box_and_connectors(chart):
    """docs/format/versions.md#the-hidden-boxes: a hidden top-level box's subordinates take its place among the top boxes,
    and a connector to a box taken out goes with it."""
    data = read(os.path.join(REPO, "Samples", "Generated", "Connector", "BottomToBottom.opx"))  # top boxes 1-3; 4, 5 below 2
    counts = lambda saved: [_u16(r, 10) for r in saved.records() if r.id == 0x0041]  # noqa: E731
    connectors = lambda saved: sum(r.id == 0x0055 for r in saved.records())  # noqa: E731
    saved, _ = _as_another_edition(chart, data, ["set=0x0051#1:6:u16=1"])
    assert (counts(saved), connectors(saved)) == ([4], 1)
    saved, _ = _as_another_edition(chart, data, ["set=0x0051#3:6:u16=1"])
    assert (counts(saved), connectors(saved)) == ([3, 1], 0)


def test_another_editions_hidden_boxes_counts_and_selections(chart):
    """docs/format/versions.md#the-hidden-boxes: segments that move are no longer selected, while a group whose segments
    stay keeps its selection; and 0x0020 offset 2 counts the boxes numbered, a co-managers' unwritten silent position too
    (docs/format/records/0x0020-page-info.md)."""
    def selections(saved):  # per group, the 0x0088 records in its lines section
        return [sum(r.id == 0x0088 for r in s.children) for s, path in _sections(saved) if path[-1] == 0x400C]

    def box_count(saved):
        return _u16(next(r for r in saved.records() if r.id == 0x0020), 2)

    data = read(os.path.join(REPO, "Samples", "Generated", "Lines", "StyleDotted.opx"))  # every segment selected
    assert selections(opx.parse(data)) == [7, 3]
    saved, _ = _as_another_edition(chart, data, ["set=0x0051#3:6:u16=1"])  # in the second group
    assert selections(saved) == [7, 0]
    saved, _ = _as_another_edition(chart, data, ["set=0x0051#1:6:u16=1"])  # the middle top box
    assert selections(saved) == [0]

    data = read(os.path.join(REPO, "Samples", "Generated", "Structure", "CoManagers.opx"))  # a top box and two co-managers
    assert box_count(opx.parse(data)) == 4
    saved, _ = _as_another_edition(chart, data, ["set=0x0051#1:6:u16=1"])
    assert (sum(r.id == 0x0050 for r in saved.records()), box_count(saved)) == (2, 3)


def _recipe_input(name):
    """The bytes a generated sample's recipe gives the program: its base with its edits."""
    recipe = next(r for r in generate.RECIPES if r.name == name)
    return mutate.edit(read(os.path.join(REPO, recipe.base)), list(recipe.edits))


def _shape_rects(saved):
    return [struct.unpack_from("<4i", r.payload, 4) for r in saved.find(0x0083)]


def test_another_editions_fitted_chart_keeps_the_margins_and_scale_it_was_fitted_with(chart):
    """docs/format/versions.md#opening-a-chart-from-another-edition: the open fits the chart to its one page, then the
    conversion turns fitting off. The program saves the scale and the enlarged margins it fitted with. The same chart as
    Microsoft's own stays fitted."""
    data = _recipe_input("Edition/FitToPages")
    saved = opx.parse(chart.open(data, save=True).saved)
    fit, setup = saved.find(0x009B)[0], saved.find(0x0022)[0]
    assert (_u16(fit, 2), _u16(fit, 4)) == (0, 813)
    assert [_u32(setup, o) for o in (12, 16, 20, 24)] == [244, 123, 89, 89]
    own = opx.parse(chart.open(mutate.edit(data, ["set=0x0002:2:u16=4"]), save=True).saved)
    assert _u16(own.find(0x009B)[0], 2) == 1


def test_another_editions_shapes_are_kept_inside_the_fitted_page_then_the_enlarged_margins(chart):
    """docs/rendering/shapes.md#kept-on-the-page and docs/format/versions.md#opening-a-chart-from-another-edition: a
    rectangle at 2000 to 2300 across and 1380 to 1500 down is kept inside the fitted page as the chart opens, then
    inside the enlarged bottom margin after the conversion, and saved there."""
    saved = opx.parse(chart.open(_recipe_input("Edition/FitToPagesShape"), save=True).saved)
    assert _shape_rects(saved) == [(1369, 1075, 1375, 1489)]  # top, left, right, bottom


def test_shapes_are_kept_6_inside_the_margins(chart):
    """docs/rendering/shapes.md#kept-on-the-page: the open moves a shape to stay 6 inside the margins (0x4D4060), not
    the page, and saves it moved."""
    base = read(os.path.join(REPO, "Samples", "Generated", "Draw", "Rectangle.opx"))  # 300 wide, 150 high
    margins = ["set=0x0022:12:u32=144", "set=0x0022:16:u32=100", "set=0x0022:20:u32=72", "set=0x0022:24:u32=50"]
    for rect, kept in (((300, 100, 400, 450), (300, 150, 450, 450)), ((1500, 190, 490, 1600), (1428, 190, 490, 1528)),
                       ((300, 1000, 1300, 450), (300, 818, 1118, 450))):
        edits = margins + [f"set=0x0083:{4 * (k + 1)}:i32={v}" for k, v in enumerate(rect)]
        saved = opx.parse(chart.open(mutate.edit(base, edits), save=True).saved)
        assert _shape_rects(saved) == [kept]


def test_the_open_selects_the_last_drawing_object(chart):
    """docs/format/records/0x0088-selected.md: after a connector and a shape, neither selected, the shape is saved
    selected with the value 1, its place among the connectors and shapes together; a chart's own selection of a shape
    goes the same way."""
    def selections(saved):
        return {hex(path[-1]): [_u16(r, 0) for r in s.children if r.id == 0x0088]
                for s, path in _sections(saved) if path[-1] in (0x400E, 0x4012)}

    assert selections(opx.parse(chart.open(_recipe_input("Edition/SelectedDrawing"), save=True).saved)) == \
        {"0x4012": [], "0x400e": [1]}
    rectangle = read(os.path.join(REPO, "Samples", "Generated", "Draw", "Rectangle.opx"))
    unselected = mutate.edit(rectangle, ["delete=0x0088#*"])
    assert selections(opx.parse(chart.open(unselected, save=True).saved)) == {"0x4012": [], "0x400e": [0]}


def test_the_chart_frames_shadow_summary_is_written_from_its_shadow(chart):
    """docs/format/records/0x0053-border.md#shadow-summary: the save writes the frame's 0x0095 offset 6 from its
    0x0096, whatever the file held: 0 without a border or a shadow, else 71 for shadow types 2 to 4 and 72 for the
    others, whatever the offsets."""
    base = read(os.path.join(REPO, "Samples", "Generated", "Draw", "Rectangle.opx"))

    def summary(style, kind):
        edits = [f"set=0x0095:2:u16={style}", "set=0x0095:6:u16=152", f"set=0x0096:2:u16={kind}", "set=0x0096:4:i16=-4",
                 "set=0x0096:6:i16=6"]
        return _u16(opx.parse(chart.open(mutate.edit(base, edits), save=True).saved).find(0x0095)[0], 6)

    assert [summary(12, kind) for kind in range(10)] == [0, 72, 71, 71, 71, 72, 72, 72, 72, 72]
    assert summary(0, 1) == 0


def test_the_save_drops_the_records_the_program_doesnt_read(chart):
    """docs/format/versions.md#what-the-open-and-save-set: OrgPlus 4's backgrounds and calculation order, and the older
    calculation order, are lost; the banner is the program's own; recalculation is saved off; a border's HH is 0."""
    saved = opx.parse(chart.open(_recipe_input("Edition/OrgPlus4Records"), save=True).saved)
    assert not [r for r, _ in saved.root.walk() if r.id in (0x00A1, 0x00A2, 0x00A3, 0x00A4, 0x4016, 0x4020, 0x1000, 0x2000)]
    assert bytes(saved.find(0x0D0A)[0].payload).startswith(b"\x08\x08(c) Copyright 1992 Banner Blue Software")
    saved = opx.parse(chart.open(_recipe_input("Edition/Recalculation"), save=True).saved)
    assert _u16(saved.find(0x0098)[0], 2) == 1
    # docs/format/records/0x0053-border.md: a drawn shape's border HH of 9 isn't read, so the chart saved again holds 0
    rectangle = read(os.path.join(REPO, "Samples", "Generated", "Draw", "Rectangle.opx"))
    assert _u16(opx.parse(rectangle).find(0x0053)[-1], 14) == 9
    assert _u16(opx.parse(chart.open(rectangle, save=True).saved).find(0x0053)[-1], 14) == 0


def test_the_chart_frame_is_drawn_round_the_margins(chart):
    """docs/rendering/drawing.md#the-chart-frame: a 4-wide frame round margins of 144 across and 72 down, with a drop
    shadow 4 right and 4 down: its lines run 3 outside the margins across and 2 outside them down (0x4AAED6)."""
    data = read(os.path.join(REPO, "Samples", "Generated", "Border", "ChartFrameDrop.opx"))
    scene = Scene.of(chart.open(data, metafile=True))
    assert {141, 1083} <= {l[0][0] for l in scene.vertical()}
    assert {70, 1514} <= {l[0][1] for l in scene.horizontal()}


def test_a_text_list_box_is_two_narrower_than_an_ordinary_one(chart):
    """docs/rendering/lists-and-stacks.md: a text-list box is its text + 14, so a row of one box under it reaches two left of it and
    pushes the column: its boxes stand 25 from the line when a box above the last has such a row, 23 otherwise."""
    from orgharness import trees

    def branch(column, styles):
        data = trees.build([column], styles={1: 0, 2: 5, **styles}, texts={k: [f"Box {k}"] for k in range(1, 10)})
        scene = Scene.of(chart.open(data, metafile=True))
        b2 = sorted(scene.boxes, key=lambda b: b[1])[1]
        x = next(l[0][0] for l in scene.lines
                 if l[0][0] == l[1][0] and b2[0] < l[0][0] < b2[2] and min(l[0][1], l[1][1]) == b2[3])
        return sorted({max(l[0][0], l[1][0]) - x for l in scene.lines if l[0][1] == l[1][1] and min(l[0][0], l[1][0]) == x})

    assert branch([[], []], {}) == [23]
    assert branch([[[]], []], {3: 0}) == [25]  # the first box has a row of one below
    assert branch([[], [[]]], {3: 0}) == [23]  # only the last


def test_a_line_shadow_is_copies_of_each_segment(chart):
    """docs/rendering/connecting-lines.md: a block shadow steps copies k/n of the offsets; a raised frame steps them both ways in its two
    colours and keeps the ends that meet boxes."""
    from orgharness.app import WHOLE_CHART

    lots = read(os.path.join(REPO, "Samples", "Lots.opx"))

    def drop_copies(kind, v, h):  # the copies of the drop at x 612 from the joining line (63) to a box top (86)
        tree = opx.parse(lots)
        for r, _ in tree.root.walk():
            if not r.is_section and r.id == 0x0093:
                r.payload[:] = struct.pack("<4H", 16, kind, v & 0xFFFF, h & 0xFFFF) + bytes([0x11, 0x22, 0x33, 0, 0x44, 0x55, 0x66, 0])
        scene = Scene.of(chart.open(opx.fix_footer(opx.serialize(tree)), metafile=True, area=WHOLE_CHART))
        return sorted((l, "%06X" % (p["colour"] & 0xFFFFFF)) for l, p in zip(scene.lines, scene.line_pens)
                      if l[0][0] == l[1][0] and 605 <= l[0][0] <= 619 and l[0][1] < 70 and p["colour"] & 0xFFFFFF)

    block = [l for l, c in drop_copies(2, 3, 2)]
    assert block == [((612, 64), (612, 87)), ((613, 65), (613, 88)), ((614, 66), (614, 89))]  # k/3 of (2, 3)
    frame = drop_copies(7, 1, 1)
    assert frame == [(((611, 62), (611, 86)), "556644"), (((613, 64), (613, 86)), "223311")]  # the box end stays


def test_a_connector_shadow_keeps_a_frames_box_ends(chart):
    """docs/rendering/connectors.md: a connector's shadow copies its whole path; a frame's copies keep the ends on the boxes."""
    from orgharness import trees
    from orgharness.app import WHOLE_CHART

    row = trees.build([[], [], []])  # boxes 2 and 3 in a row; bottom to bottom: 410,320 -> 410,338 -> 612,338 -> 612,320

    def copies(kind):
        tree = opx.parse(_with_connector(row, 2, 3, 1, BOTTOM, BOTTOM))
        section = next(sec for sec, _ in tree.root.walk() if sec.is_section and sec.id == 0x4012)
        at = next(i for i, ch in enumerate(section.children) if ch.id == 0x0056) + 1
        section.children.insert(at, opx.Item(id=0x0093, offset=0, payload=bytearray(
            struct.pack("<4H", 16, kind, 1, 1) + bytes([0x11, 0x22, 0x33, 0, 0x44, 0x55, 0x66, 0]))))
        scene = Scene.of(chart.open(opx.fix_footer(opx.serialize(tree)), metafile=True, area=WHOLE_CHART))
        return sorted(l for l, p in zip(scene.lines, scene.line_pens) if p["colour"] & 0xFFFFFF == 0x223311)

    assert ((411, 321), (411, 339)) in copies(1)  # a drop shadow: moved, box end and all
    assert ((411, 320), (411, 339)) in copies(7)  # a raised frame: the end on the box stays


def _wrapping(data, which):
    """data with the wrap property (text style 6) set on the given (box number, field index) pairs."""
    tree = opx.parse(data)

    def visit(node, box):
        field = None
        for ch in node.children:
            if not ch.is_section and ch.id == 0x0050:
                box = struct.unpack_from("<H", ch.payload, 0)[0]
            elif not ch.is_section and ch.id == 0x0011:
                field = struct.unpack_from("<H", ch.payload, 0)[0]
            elif ch.is_section and ch.id == 0x4010 and (box, field) in which:
                for r in ch.children:
                    if not r.is_section and r.id == 0x0061 and struct.unpack_from("<H", r.payload, 0)[0] == 6:
                        r.payload[2:6] = struct.pack("<I", 1)
            elif ch.is_section:
                box = visit(ch, box)
        return box

    visit(tree.root, None)
    return opx.fix_footer(opx.serialize(tree))


@pytest.mark.parametrize("text, width", [("wraps", 75 + 1), ("wraps x", 75 + 8), ("x wraps", 75 + 1),
                                         ("Root with a long name that wraps", 71 + 8)])
def test_a_wrapping_field_counts_its_widest_word_and_the_space_after(chart, text, width):
    """docs/rendering/text.md: a wrapping box alone is as wide as its widest word with the space after it, or one more for
    the last word, plus its insets."""
    from orgharness import trees

    scene = Scene.of(chart.open(_wrapping(trees.build([], texts={1: [text]}), {(1, 0)}), metafile=True))
    box = scene.boxes[0]
    assert box[2] - box[0] - 2 - 16 == width


def test_an_empty_wrapping_field_takes_a_line(chart):
    """docs/rendering/text.md: even when the box's own template leaves the empty field out."""
    from orgharness import trees

    data = trees.build([[], []], texts={2: ["Name", "Title"], 3: ["Other"]})
    plain = [b[3] - b[1] for b in sorted(Scene.of(chart.open(data, metafile=True)).boxes) if b[1] > 250]
    wrapped = [b[3] - b[1] for b in sorted(Scene.of(chart.open(_wrapping(data, {(2, 2)}), metafile=True)).boxes)
               if b[1] > 250]
    assert wrapped == [h + 33 for h in plain]  # one more line, shared by both children


@pytest.mark.parametrize("words, wraps", [(7600, True), (8000, False), (10000, False)])
def test_a_wrapping_text_too_long_to_store_keeps_its_one_line_text(chart, words, wraps):
    """docs/rendering/box-size.md: a name of one-letter words at 1 point. 7,600 words wrap to a 29,698-byte block of
    texts; 8,000 would pass the 30,000 the box's texts may take (0x4D9D6A refuses the store), and 10,000 would make an
    object over 32,767 bytes (0x4F05E5 gives none). Those two keep the first pass's text, the name on one line."""
    texts = {1: [" ".join(["a"] * words), "Title"]}
    edits = generate._wrap_edits([], texts, {(1, 0)}) + generate._run_edits([], texts, {(1, 0): [(0, 9, 1)]})
    scene = Scene.of(chart.open(mutate.edit(trees.build([], texts=texts), edits), metafile=True))
    (box,) = scene.boxes
    names = [t for t in scene.texts if set(t.text) <= {"a", " "}]
    if wraps:
        assert box[3] - box[1] > 1000 and len(names) > 250
    else:
        assert (box[3] - box[1], len(names)) == (55, 1)


@pytest.mark.parametrize("title, opens", [(100, True), (300, False)])
def test_a_chart_whose_box_texts_pass_30000_bytes_is_refused(chart, title, opens):
    """docs/rendering/groups.md: a box's wrapping name of 15,000 one-letter words at 1 point is cut to 29,000 bytes,
    and its texts take 29,802; a Title field of 100 characters keeps them within 30,000, one of 300 doesn't
    (0x4D9D6A), and the program refuses the chart."""
    texts = {1: [" ".join(["a"] * 15000), "b" * title]}
    edits = generate._wrap_edits([], texts, {(1, 0)}) + generate._run_edits([], texts, {(1, 0): [(0, 9, 1)]})
    assert chart.open(mutate.edit(trees.build([], texts=texts), edits)).accepted == opens


def test_a_style_run_is_drawn_after_the_text_before_it(chart):
    """docs/rendering/text.md: Co6's "Other Co-Worker" switches to font 1 at character 8."""
    scene = Scene.of(chart.open(read(os.path.join(REPO, "Samples", "Connectors", "Co6.opx")), metafile=True))
    first = next(t for t in scene.texts if t.text == "Other Co")
    second = next(t for t in scene.texts if t.text == "-Worker")
    assert second.y == first.y and second.x > first.x and first.font["face"] != second.font["face"]


def test_a_deep_top_level_tree_shares_widths_with_every_tree(chart):
    """docs/rendering/box-size.md: in Co6, whose first top box has a subordinate, widening any top box widens all three (the
    second sizing pass); without the subordinate they are carried in turn."""
    base = read(os.path.join(REPO, "Samples", "Connectors", "Co6.opx"))

    def top_widths(tree):
        scene = Scene.of(chart.open(opx.fix_footer(opx.serialize(tree)), metafile=True))
        return [b[2] - b[0] for b in sorted(b for b in scene.boxes if b[1] < 180)]

    assert top_widths(opx.parse(base)) == [244, 244, 244]
    tree = opx.parse(base)
    groups = next(sec for sec, _ in tree.root.walk() if sec.is_section and sec.id == 0x4006)
    starts = [i for i, ch in enumerate(groups.children) if ch.id == 0x0041]
    groups.children = groups.children[:starts[1]]
    for sec, _ in tree.root.walk():
        if sec.is_section and sec.id == 0x4012:
            sec.children = []
    assert top_widths(tree) == [100, 168, 244]


@pytest.mark.parametrize("deep, heights", [(True, [162, 162, 162]), (False, [54, 54, 162])])
def test_a_chart_with_levels_measures_every_box_again_with_the_final_sizes(chart, deep, heights):
    """docs/rendering/box-size.md, read from 0x43F494: in Co6, the last top box given four lines makes all three top boxes that
    tall when the chart has a level below the top (the second sizing pass), and only itself when it hasn't."""
    tree = opx.parse(read(os.path.join(REPO, "Samples", "Connectors", "Co6.opx")))
    groups = next(sec for sec, _ in tree.root.walk() if sec.is_section and sec.id == 0x4006)
    if not deep:
        starts = [i for i, ch in enumerate(groups.children) if ch.id == 0x0041]
        groups.children = groups.children[:starts[1]]
        for sec, _ in tree.root.walk():
            if sec.is_section and sec.id == 0x4012:
                sec.children = []
    top = next(sec for sec in groups.children if sec.is_section and sec.id == 0x4007)
    last = [sec for sec in top.children if sec.is_section and sec.id == 0x4008][2]
    for k, field in enumerate(ch for ch in last.children if ch.id == 0x0060):
        field.payload = bytearray(f"Line {k}".encode() + b"\0")
    scene = Scene.of(chart.open(opx.fix_footer(opx.serialize(tree)), metafile=True))
    assert [b[3] - b[1] for b in sorted(b for b in scene.boxes if b[1] < 200)] == heights


def test_a_stacks_frame_is_nearer_when_every_box_has_a_column_below(chart):
    """docs/rendering/lists-and-stacks.md: the frame is ceil(o/2) outside, not o, when every stacked box has a column below."""
    def margin(tree, styles):
        boxes, scene = _stack_scene(chart, tree, styles)
        left, _, _, _ = _frame(scene)
        return boxes[2][0][0] - left  # B2 is stacked, and the leftmost thing in the stack

    c1 = [[]]
    assert margin([c1, c1], {1: 6, 2: 2, 3: 2}) == margin([c1, []], {1: 6, 2: 2}) - 1  # one nearer, at o = 2


LONG = "Frances Long-Name"


def _filled_boxes(chart, tree, ops, texts):
    """A chart's scene, and each labelled box's fill: the smallest filled rectangle round its label, not a frame's or
    a shadow's."""
    found, scene = _stack_scene(chart, tree, {}, ops, texts)
    fills = {}
    for number, (_, _, text) in found.items():
        fills[number] = min((b for b in scene.boxes if b[0] <= text.x <= b[2] and b[1] <= text.y <= b[3]),
                            key=lambda b: (b[2] - b[0]) * (b[3] - b[1]))
    return fills, scene


def _frame_round(scene, box, inside=None):
    """The innermost frame's side lines round a box's top: the vertical lines spanning it, not spanning `inside`'s."""
    xs = sorted({l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < box[1] < max(l[0][1], l[1][1])
                 and (inside is None or not min(l[0][1], l[1][1]) < inside[1] < max(l[0][1], l[1][1]))})
    left = max((x for x in xs if x <= box[0]), default=xs[0])  # a frame may stand inside its box
    right = min((x for x in xs if x >= box[2]), default=xs[-1])
    return left, right


@pytest.mark.parametrize("ops, near", [((), 0), (("set=0x0053#*:2:u16=4",), -2)])
def test_a_stacked_box_wider_than_its_groups_below_draws_its_frame_nearer(chart, ops, near):
    """docs/rendering/lists-and-stacks.md#exceptions: it counts ceil(W/2) narrower each side, so a stack of one such box
    has its frame at its rectangle (W = 2), or 2 outside it under a double border (W = 8), not W outside; a childless
    box beside it keeps W."""
    texts = {2: ["B2", LONG]}
    boxes, scene = _stack_scene(chart, [[[]]], {1: 6, 2: 6}, ops, texts)
    box = boxes[2][0]
    assert _frame_round(scene, box) == (box[0] + near, box[2] - near)
    boxes, scene = _stack_scene(chart, [[[], []]], {1: 6, 2: 6}, ops, texts)  # over a stack of two
    assert _frame_round(scene, boxes[2][0]) == (boxes[2][0][0] + near, boxes[2][0][2] - near)
    if not ops:
        boxes, scene = _stack_scene(chart, [[[]], []], {1: 6, 2: 6}, ops, {2: ["B2", LONG], 3: ["B3", LONG]})
        assert _frame_round(scene, boxes[2][0]) == (boxes[2][0][0] - 1, boxes[2][0][2] + 1)


@pytest.mark.parametrize("border, outside", [(1, 0), (12, 0), (22, 2), (51, 5)])
def test_a_stacked_box_over_a_column_sizes_its_frame_by_the_whole_border(chart, border, outside):
    """docs/rendering/lists-and-stacks.md#exceptions: a stacked box over a column counts, with the column, ceil(W/2)
    narrower in its frame, whose outer line is then (W - o)/2 outside the box, and the parent stands over the frame's
    middle; the box is placed as if they counted o/2 narrower."""
    ops = ("set=0x0042#1:12:u16=6", "set=0x0042#2:12:u16=2", f"set=0x0053#*:2:u16={border}")
    boxes, scene = _filled_boxes(chart, [[[], []]], ops, {1: ["B1"], 2: ["B2"], 3: ["B3"], 4: ["B4", "Quentin"]})
    box, parent = boxes[2], boxes[1]
    xs = [l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < box[1] < max(l[0][1], l[1][1])]
    assert min(xs) == box[0] - outside
    assert (parent[0] + parent[2]) // 2 == (min(xs) + max(xs)) // 2


@pytest.mark.parametrize("border, outer, whole", [(0, 0, 0), (1, 2, 2), (12, 4, 4), (14, 8, 8), (22, 4, 8), (51, 2, 12)])
def test_a_hung_columns_line_counts_nearer_a_stacked_box(chart, border, outer, whole):
    """docs/rendering/lists-and-stacks.md#exceptions: under a stacked box a style 12 line, 22 left of the box, counts
    outer/2 - 1 nearer it, so the parent stands at the middle, rounded down, of that and the column's right; in style 22
    a box wider than its column puts its frame's outer line (W - o)/2 outside it."""
    for style, name, check in ((12, "N", "parent"), (22, LONG, "frame")):
        ops = ("set=0x0042#1:12:u16=6", f"set=0x0042#2:12:u16={style}", f"set=0x0053#*:2:u16={border}")
        boxes, scene = _filled_boxes(chart, [[[], []]], ops, {1: ["B1"], 2: ["B2", name], 3: ["B3"], 4: ["B4", "Quentin"]})
        box, parent = boxes[2], boxes[1]
        if check == "parent":
            assert (parent[0] + parent[2]) // 2 == box[0] + 46 + whole
        elif outer:
            xs = [l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < box[1] < max(l[0][1], l[1][1])]
            assert min(xs) == box[0] - (whole - outer) // 2


@pytest.mark.parametrize("style, column", [(12, False), (22, True)])
def test_a_hairline_stacked_box_wider_than_its_hung_column_ends_its_frame_at_its_reach(chart, style, column):
    """docs/rendering/lists-and-stacks.md#exceptions: under a hairline, a stacked box wider than its hung column has
    its frame's right line on its own right line in style 12, where the box reaches furthest itself, and on the
    column's line in style 22, the frame a unit narrower than a hairline stack's would be."""
    ops = ("set=0x0042#1:12:u16=6", f"set=0x0042#2:12:u16={style}", "set=0x0053#*:2:u16=10")
    boxes, scene = _filled_boxes(chart, [[[], []]], ops, {1: ["B1"], 2: ["B2", LONG], 3: ["B3"], 4: ["B4", "Quentin"]})
    box, below = boxes[2], boxes[3]
    xs = [l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < box[1] < max(l[0][1], l[1][1])]
    line = [l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < below[1] < max(l[0][1], l[1][1])
            and not below[0] <= l[0][0] <= below[2]]
    assert max(xs) == (max(line) if column else box[2])


@pytest.mark.parametrize("border, across, down", [(0, 30, 39), (1, 32, 40), (10, 31, 40), (12, 34, 41), (22, 38, 41)])
def test_a_text_list_under_a_box_follows_the_borders_below_it(chart, border, across, down):
    """docs/rendering/lists-and-stacks.md#place: a text list under an ordinary box stands off its line far enough for
    the row below its second box to stand its own border's near gap from the line (its first text `across` right of the
    line), and a row after a box with bordered boxes below goes half its outer width less one further down (its text
    `down` below the bordered box)."""
    from orgharness import trees
    ops = ["set=0x0042#1:12:u16=5", "set=0x0042#2:12:u16=5", f"set=0x0053#*:2:u16={border}"]
    labels = {b: [f"B{b}"] for b in range(1, 8)}
    verdict = chart.open(mutate.edit(trees.build([[[], []], [[]], []], texts=labels), ops), metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    text = {t.text: t for t in scene.texts}
    first, last, below = text["B2"], text["B4"], text["B7"]
    line = max(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and l[0][0] < first.x
               and min(l[0][1], l[1][1]) <= first.y <= max(l[0][1], l[1][1]))
    assert first.x - line == across
    bordered = min((b for b in scene.boxes if b[0] <= below.x <= b[2] and b[1] <= below.y <= b[3]), key=lambda b: (b[2] - b[0]) * (b[3] - b[1]))
    assert last.y - bordered[3] == down


def test_a_top_level_text_list_is_centred_a_unit_left(chart):
    """docs/rendering/page.md#centred: a top-level text list over columns, nothing left of its line. The outline runs
    from the line to the widest box's outline, but the chart is centred as if it ran a unit further right: the space
    left of the line is a unit less than the space right of the outline would make it."""
    with open(os.path.join(REPO, "Samples", "Generated", "Style", "TopTextListOverColumn.opx"), "rb") as f:
        verdict = chart.open(f.read(), metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    top = min(min(l[0][1], l[1][1]) for l in scene.lines if l[0][0] == l[1][0])
    line = min(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) == top)
    right = max(b[2] for b in scene.boxes)  # the widest box's right line; its outline is a unit beyond
    assert (line, right) == (461, 816)


@pytest.mark.parametrize("name", ["Style22", "TopTextListThinLine"])
def test_a_top_level_text_list_is_centred_from_its_line_whatever_its_pen(chart, name):
    """docs/rendering/page.md#centred: the same top-level text list with its line 2 wide and 1 wide. The thin line counts
    from a unit right of its x, but the outline starts at the line either way, so the line is at 489 in both."""
    with open(os.path.join(REPO, "Samples", "Generated", "Style", name + ".opx"), "rb") as f:
        verdict = chart.open(f.read(), metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    assert min(l[0][0] for l in scene.lines if l[0][0] == l[1][0]) == 489


def _spanning(scene, y):
    return sorted({l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < y < max(l[0][1], l[1][1])})


# Two listed-stack boxes, each over a column of two, the names as wide as the probes': the stacked boxes narrower
# than the first column's long name.
_LISTED_TEXTS = {b: [f"B{b}", LONG if b % 3 == 1 else f"Box {b}"] for b in range(1, 8)}


@pytest.mark.parametrize("border, outer, whole", [(1, 2, 2), (10, 1, 1), (12, 4, 4), (22, 4, 8)])
def test_a_style_7_frame_over_columns_narrows_on_its_left(chart, border, outer, whole):
    """docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: two style 7 boxes, each over a column of two.
    The columns' boxes stand the whole width inside the frame's right line, and the frame's left line is at the boxes'
    reach, outer/2 inside their rectangles."""
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=7", f"set=0x0053#*:2:u16={border}")
    boxes, scene = _filled_boxes(chart, [[[], []], [[], []]], ops, _LISTED_TEXTS)
    xs = _spanning(scene, boxes[7][1] + 1)  # below the line's join: the frame's lines and the second column's
    assert xs[0] == min(boxes[2][0], boxes[3][0]) + outer // 2
    assert xs[-1] == max(boxes[b][2] for b in (4, 5, 6, 7)) + whole


@pytest.mark.parametrize("border, outer", [(1, 2), (10, 1), (12, 4), (22, 4)])
def test_a_style_9_frame_over_columns_stays_off_its_line(chart, border, outer):
    """docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: two style 9 boxes, each over a column, so the
    last box has groups below. The boxes stand 21 right of the line, as a column's would with a pen of 2, but the
    frame's left line stays the near gap, 22 + outer/2, from it."""
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=9", f"set=0x0053#*:2:u16={border}")
    boxes, scene = _filled_boxes(chart, [[[], []], [[], []]], ops, _LISTED_TEXTS)
    line, frame = _spanning(scene, boxes[2][1] + 1)[:2]
    assert frame - line == 22 + outer // 2
    assert boxes[2][0] - line == boxes[3][0] - line == 21


@pytest.mark.parametrize("name, left", [("OrgPlus7OverPairsHairline", 474), ("OrgPlus9OverPairsThickBorder", 496),
                                        ("OrgPlus9OverPairsHairline", 431)])
def test_a_listed_stack_over_pairs_is_centred_by_its_outline(chart, name, left):
    """docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9 and page.md#centred: a hairline box reaching
    furthest right counts at its reach; a style 9 frame reaching across its line keeps the near gap clear in the
    outline; a hairline style 9 frame reaches a unit further right past pairs reaching past their box. Each puts the
    parent's left edge where the program prints it."""
    with open(os.path.join(REPO, "Samples", "Generated", "Style", name + ".opx"), "rb") as f:
        verdict = chart.open(f.read(), metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    assert min(b[0] for b in scene.boxes if b[1] < 100) == left


def test_a_hairline_frame_round_an_even_stack_starts_past_its_line(chart):
    """docs/rendering/lists-and-stacks.md#exceptions: a hairline stack of two boxes as wide as their parent, 89 wide, so
    the stack's width is even. The frame's outline starts a unit past its left line, as the parent's does, so the chart
    is centred on 566..656 as a lone box would be, not a unit right as an outline from the line would put it."""
    with open(os.path.join(REPO, "Samples", "Generated", "Style", "OrgPlus6HairlineEvenStack.opx"), "rb") as f:
        verdict = chart.open(f.read(), metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    xs = sorted({l[0][0] for l in scene.lines if l[0][0] == l[1][0]})
    assert xs == [566, 611, 656]  # the parent's and the frame's side lines, and the line between them
    assert min(b[0] for b in scene.boxes if b[1] > 150) == 567  # the stacked boxes' fill, inside the frame


_OVER_TEXT_LISTS = ("set=0x0042#*:12:u16=5", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=6")
_OUTER_WHOLE = {1: (2, 2), 12: (4, 4), 13: (6, 6), 14: (8, 8), 22: (4, 8), 51: (2, 12)}


def _text_x(scene, label):
    return next(t for t in scene.texts if t.text == label)


@pytest.mark.parametrize("border", sorted(_OUTER_WHOLE))
@pytest.mark.parametrize("tree, further", [([[[]]], 0), ([[[], []]], 1)])
def test_a_frame_round_text_lists_is_m_outside_them(chart, border, tree, further):
    """docs/rendering/lists-and-stacks.md#a-text-list-below: a stacked box 51 wide over a text list reaching past it.
    Its frame, widened to the list's width from its line, works out at m = W - ceil(o/2) - 2 (at least 0) outside the
    box on the left and m + 1 outside the list's boxes on the right, less by how much further than a single box a list
    of two stands from its line."""
    o, whole = _OUTER_WHOLE[border]
    m = max(0, whole - (o + 1) // 2 - 2)
    ops = _OVER_TEXT_LISTS + (f"set=0x0053#*:2:u16={border}",)
    boxes, scene = _filled_boxes(chart, tree, ops, {})
    left, right = _frame(scene)[:2]  # the outer lines
    assert left == boxes[2][0] - m
    assert right == _text_x(scene, "B3").x + 43 + max(m - further, 0)  # 43: the default border's, m = 0


@pytest.mark.parametrize("border", sorted(_OUTER_WHOLE))
def test_a_text_list_in_a_stack_counts_its_own_border_at_its_right_and_bottom(chart, border):
    """docs/rendering/lists-and-stacks.md#a-text-list-below: beside a childless stacked box, the list's boxes count
    floor(o/2) - 1 nearer than the default border's at their right, so the frame is W - floor(o/2) + 1 outside them
    there; the next stacked box below a list stands 22 below its last text whatever the border."""
    o, whole = _OUTER_WHOLE[border]
    ops = _OVER_TEXT_LISTS + (f"set=0x0053#*:2:u16={border}",)
    boxes, scene = _filled_boxes(chart, [[], [[], []]], ops, {})
    assert _frame(scene)[1] == _text_x(scene, "B4").x + 42 + whole - o // 2 + 1
    boxes, scene = _filled_boxes(chart, [[[], []], [[], []]], ops, {})
    assert boxes[3][1] - _text_x(scene, "B5").y == 22


@pytest.mark.parametrize("border", [13, 22, 51])
def test_a_frame_round_a_text_list_is_as_wide_as_the_list_from_its_line(chart, border):
    """docs/rendering/lists-and-stacks.md#a-text-list-below: a stacked box over a text list of one reaching past it. The
    frame is a column's, d = (W - o)/2 outside the box and the list, widened, the larger half left, to the list's width
    from its line + 2(W - floor(o/2) + 1); the line is floor(width/8) into the box. In style 7 the frame is as wide,
    its right line W - floor(o/2) + 1 outside the list; in style 9 its left line is the near gap from the stack's line,
    less one more than the widening, the box 21 from that line."""
    o, whole = _OUTER_WHOLE[border]
    d, r = (whole - o) // 2, whole - o // 2
    item = "A much longer name"

    def scene(style, name):
        ops = ("set=0x0042#*:12:u16=5", "set=0x0042#0:12:u16=0", f"set=0x0042#1:12:u16={style}", f"set=0x0053#*:2:u16={border}")
        boxes, scene = _filled_boxes(chart, [[[]]], ops, {2: ["B2", name], 3: [item]})
        box = boxes[2]
        # the frame's outer side lines, not a style 7 or 9 stack's line, which starts above it
        xs = sorted({l[0][0] for l in scene.lines if l[0][0] == l[1][0] and box[1] - 20 < min(l[0][1], l[1][1]) < box[1]
                     and max(l[0][1], l[1][1]) > box[3]})
        return box, (xs[0], xs[-1]), _text_x(scene, item).x, scene

    box, (_, right), text, _ = scene(6, item)  # a wide box: no widening
    reach = right - d - text  # the list's right, from its text
    for name in ("B", "Box number two", item):  # boxes 51, 117 and 278 wide
        box, (left, right), text, _ = scene(6, name)
        line = box[0] + (box[2] - box[0]) // 8
        column = text + reach + d - (box[0] - d)
        extra = text + reach - line + 2 * r + 2 - column
        widened = max(0, extra)
        assert (left, right) == (box[0] - d - (widened - widened // 2), text + reach + d + widened // 2)
        box7, (left7, right7), text7, _ = scene(7, name)
        assert (right7 - text7, right7 - left7) == (reach + 1 - o // 2 + whole - 1, right - left)
        box9, (left9, _), _, s9 = scene(9, name)
        stack_line = next(l[0][0] for l in s9.lines if l[0][0] == l[1][0] and l[0][1] < box9[1] < l[1][1] and l[0][0] < box9[0])
        assert box9[0] == stack_line + 21
        assert left9 == stack_line + 22 + o // 2 - max(0, extra + 1)


@pytest.mark.parametrize("border, o", [(1, 2), (12, 4), (14, 8)])
@pytest.mark.parametrize("name", ["N", LONG])
def test_a_stacks_frame_takes_in_a_staggered_rows_outline_point(chart, name, border, o):
    """docs/rendering/lists-and-stacks.md#exceptions: a stacked box over a staggered row whose first box has a box below.
    The subtree counts as reaching floor(o/2) inside the row's outline point, the first box's left edge less half its
    width and o (docs/rendering/rows.md#the-outline), so the frame's left line is W - floor(o/2) outside the point: under
    a single border W = o."""
    ops = ("set=0x0042#*:12:u16=6", "set=0x0042#1:12:u16=1", f"set=0x0053#*:2:u16={border}")
    boxes, scene = _filled_boxes(chart, [[[]], [], []], ops, {2: ["B2", name]})
    first = boxes[2]
    point = first[0] - (first[2] - first[0]) // 2 - o
    assert _frame_round(scene, boxes[1])[0] == point - (o - o // 2)


def test_a_hairline_stacks_frame_ends_w_below_a_stack_further_down(chart):
    """docs/rendering/lists-and-stacks.md#down-the-page: what reaches lowest in the subtree is a stack's box two levels
    down, under a row, so the frame is a unit below its reach, not at its outline."""
    ops = ("set=0x0042#*:12:u16=6", "set=0x0042#1:12:u16=0", "set=0x0053#*:2:u16=10")
    found, scene = _stack_scene(chart, [[[]]], {}, ops)
    assert _frame(scene)[3] == found[3][0][3] + 1


def _hairline_y(scene, box, below):
    """The top of the pen-1 horizontals across a box enclosing a group, above `below`."""
    return min(l[0][1] for l in scene.lines if l[0][1] == l[1][1] and l[0][1] < below
               and min(l[0][0], l[1][0]) <= box[0] + 1 and max(l[0][0], l[1][0]) >= box[2] - 1 and box[1] < l[0][1])


ENCLOSED = ("set=0x0042#*:12:u16=19", "set=0x0042#0:12:u16=0")


@pytest.mark.parametrize("border, o", [(0, 0), (1, 2), (12, 4), (13, 6), (14, 8)])
def test_a_box_enclosing_a_group_in_a_row_draws_its_hairline_half_o_below_the_others(chart, border, o):
    """docs/rendering/lists-and-stacks.md#down-the-page-1: the hairline is ceil(o/2) below the other boxes' rectangles
    under a single border; docs/rendering/box-size.md#stacked-boxes: the enclosing box keeps its own height, one line
    where the box beside it has two."""
    ops = ENCLOSED + ("set=0x0042#1:12:u16=0", f"set=0x0053#*:2:u16={border}")
    boxes, scene = _filled_boxes(chart, [[[]], [], []], ops, {3: ["B3", "N"]})
    assert _hairline_y(scene, boxes[2], boxes[5][1]) == boxes[3][3] + (o + 1) // 2
    assert boxes[2][3] - boxes[2][1] < boxes[3][3] - boxes[3][1]


def test_an_upper_box_enclosing_a_group_in_a_staggered_row_counts_w_short(chart):
    """docs/rendering/rows.md#levels: the lower box stands 16 below the enclosing box's fill, which ends W = 2 short of
    its own rectangle, not 16 + o below that rectangle; docs/rendering/lists-and-stacks.md#down-the-page-1: the hairline
    is one below the lower box."""
    ops = ENCLOSED + ("set=0x0042#1:12:u16=1",)
    boxes, scene = _filled_boxes(chart, [[[]], [], []], ops, {2: ["B2", "N"]})
    assert boxes[3][1] - boxes[2][3] == 16
    assert _hairline_y(scene, boxes[2], boxes[5][1]) == boxes[3][3] + 1


def test_boxes_enclosing_groups_in_a_row_share_the_lowest_hairline(chart):
    """docs/rendering/lists-and-stacks.md#down-the-page-1: the second box, a line shorter, draws its hairline where the
    first draws its own."""
    ops = ENCLOSED + ("set=0x0042#1:12:u16=0",)
    boxes, scene = _filled_boxes(chart, [[[[]]], [[]], []], ops, {2: ["B2", "N"]})
    first = _hairline_y(scene, boxes[2], boxes[5][1])
    assert first == boxes[2][3] + 1
    assert _hairline_y(scene, boxes[3], boxes[6][1]) == first


def test_a_hairline_frame_round_an_even_width_frame_is_w_outside_its_lines(chart):
    """docs/rendering/lists-and-stacks.md#exceptions: the frame round a stacked box over another hairline stack measures
    that stack's even-width frame at its lines, though its outline starts a unit right of the left one."""
    ops = ("set=0x0042#*:12:u16=6", "set=0x0042#1:12:u16=1", "set=0x0053#*:2:u16=10")
    boxes, scene = _filled_boxes(chart, [[[[]]], [[]], []], ops, {2: ["B2", LONG]})
    stacked = sorted((b for n, b in boxes.items() if n > 4 and b[2] <= boxes[2][2]), key=lambda b: b[1])  # B2's below
    outer_frame, inner_frame = _frame_round(scene, stacked[0]), _frame_round(scene, stacked[1])
    assert (inner_frame[1] - inner_frame[0]) % 2 == 0
    assert outer_frame == (inner_frame[0] - 1, inner_frame[1] + 1)


@pytest.mark.parametrize("h", [-1, -3, -4, -8, 0, 8])
def test_a_stacked_boxs_left_shadow_narrows_its_frame(chart, h):
    """docs/rendering/lists-and-stacks.md#exceptions: half the shadow's room on the left narrower again, the smaller half
    on the frame's left. A shadow to the right changes nothing."""
    shadow = ("set=0x0042#*:12:u16=6", "set=0x0092#*:2:u16=1", f"set=0x0092#*:6:i16={h}")
    boxes, scene = _filled_boxes(chart, [[], []], shadow, {1: ["B1", LONG]})
    box = boxes[1]
    s = max(-h, 0)
    assert _frame_round(scene, box) == (box[0] + s // 2, box[2] - (s - s // 2))


def test_a_frames_shadow_counts_in_its_stack(chart):
    """docs/rendering/lists-and-stacks.md#across: a parent stands over the middle of its stack's frame and the frame's
    shadow (8 right; the frame's outline is 1 outside its lines), and a frame ends W below a shadow (5 down) under its
    last box."""
    shadow = ("set=0x0042#*:12:u16=6", "set=0x0092#*:2:u16=1", "set=0x0092#*:6:i16=8")
    boxes, scene = _filled_boxes(chart, [[[]], []], shadow, {1: ["B1", LONG], 2: ["B2", LONG], 4: ["B4", LONG]})
    parent, child = boxes[2], boxes[4]  # B4 is B2's child: boxes are numbered group by group
    left, right = _frame_round(scene, child, parent)
    assert (parent[0] + parent[2]) // 2 == (left - 1 + right + 1 + 8) // 2
    down = ("set=0x0042#*:12:u16=6", "set=0x0092#*:2:u16=1", "set=0x0092#*:4:i16=5")
    _, scene = _filled_boxes(chart, [[], []], down, {1: ["B1", LONG]})
    bottoms = sorted({max(l[0][1], l[1][1]) for l in scene.lines if l[0][0] == l[1][0] and abs(l[0][1] - l[1][1]) > 60})
    assert bottoms[-1] == bottoms[-2] + 5 + 2  # the outer frame, the inner's shadow, W


def test_a_pairs_side_is_a_block_where_the_line_runs(chart):
    """docs/rendering/columns.md: beside a neighbour, a pairs side counts as a block as far out as its subtrees reach at the
    heights its line runs: a wide row under the first of four boxes (crossed by the line) pushes the group off its
    neighbour's row at the first box's height; under the first of two (below the line's end) it doesn't."""
    row3, row5 = [[], [], []], [[], [], [], [], []]

    def gap(tree):
        boxes, _ = _stack_scene(chart, tree, {1: 0, 2: 0, 3: 3, 4: 0})
        neighbour_row = max(boxes[n][0][2] for n in (4, 5, 6))  # B2's row of three
        return boxes[7][0][0] - neighbour_row  # B7: the first box of B3's pairs, at the row's height

    assert gap([row3, [[row5], []]]) == 24
    assert gap([row3, [[row5], [], [], []]]) > 24


def test_a_stacks_width_lines_its_boxes_up_on_the_left(chart):
    """docs/rendering/lists-and-stacks.md: the frame is as wide as the furthest reach left of a box's rectangle plus the furthest right,
    each from any subtree, and each subtree is centred in it: wider than any subtree when one reaches furthest left
    and another furthest right."""
    # B2's pairs and fours reach far left of it; B3's column reaches right of it
    tree = [[[[[], []]]], [[], [[], []], []]]
    boxes, scene = _stack_scene(chart, tree, {1: 6, 2: 3, 3: 4, 4: 2, 5: 2})
    left, right, _, _ = _frame(scene)
    inside = [b for n, (b, _, _) in boxes.items() if n > 1]
    assert (left, right) == (455, 769)
    assert min(b[0] for b in inside) - left == 60 and right - max(b[2] for b in inside) == 61  # not 2 and 1


def test_a_stack_packs_against_its_frame(chart):
    boxes, scene = _stack_scene(chart, [[[], []], [[], [], []]], {1: 0, 2: 6, 3: 0})
    left, right, _, _ = _frame(scene)
    assert boxes[6][0][0] - right == 24  # as from an outline


def test_a_stacked_box_shares_widths_but_not_heights(chart):
    wide, _ = _stack_scene(chart, [[[]], [[]]], {1: 0, 2: 6, 3: 0}, texts={4: ["B4", "W" * 10]})
    assert wide[5][0][2] - wide[5][0][0] == wide[4][0][2] - wide[4][0][0] + 2  # the row box takes its width
    tall, _ = _stack_scene(chart, [[[]], [[]]], {1: 0, 2: 6, 3: 0}, texts={4: ["B4", "second line"]})
    assert tall[5][0][3] - tall[5][0][1] == 51  # but not its height
    short, _ = _stack_scene(chart, [[[]], [[]]], {1: 0, 2: 6, 3: 0}, texts={5: ["B5", "second line"]})
    assert short[4][0][3] - short[4][0][1] == 33  # nor gives it


def test_a_stacks_frame_is_drawn_with_its_boxes_border(chart):
    _, scene = _stack_scene(chart, [[], []], {1: 6}, ["set=0x0053#*:2:u16=14", "set=0x0053#*:10:hex=ff000000",
                                                     "set=0x0053#*:8:u16=4"])
    frame = [pen for line, pen in zip(scene.lines, scene.line_pens) if line[0][0] == line[1][0] == 582]
    assert frame and all(pen["width"] == 8 and pen["colour"] & 0xFFFFFF == 0x0000FF for pen in frame)
    assert len(frame) > 4  # dashed: in pieces


@pytest.mark.parametrize("code, extra", [(0, None), (1, None), (14, None), (1, "W" * 12), (1, "W" * 7)])
def test_a_column_under_a_stacked_box_is_an_eighth_of_its_width_in(chart, code, extra):
    texts = {2: ["B2", extra]} if extra else None
    boxes, scene = _stack_scene(chart, [[[], [], []]], {1: 6, 2: 2}, [f"set=0x0053#*:2:u16={code}"], texts)
    box = boxes[2][0]
    outer = {0: 0, 1: 2, 14: 8}[code]
    line = boxes[3][0][0] - 22 - outer // 2
    assert line == box[0] + (box[2] - box[0]) // 8


# Pairs: the right side's stand-off


@pytest.mark.parametrize("tree, styles, texts, offset", [
    ([[[]], [[]]], {1: 3, 2: 0, 3: 5}, {2: ["B2", "W" * 8], 3: ["B3", "W" * 8]}, 27),
    ([[[]], [[]], []], {1: 3, 2: 0, 3: 5}, {2: ["B2", "W" * 8], 3: ["B3", "W" * 8]}, 23),  # the last box is on the left
    ([[[]], [[]], [], []], {1: 3, 2: 0, 3: 5}, {2: ["B2", "W" * 8], 3: ["B3", "W" * 8]}, 23),  # not the last box
    ([[], [], [], [[]]], {1: 3, 2: 5}, {5: ["B5", "W" * 8]}, 27),  # the last box, though B3 has nothing below
])
def test_only_the_last_pair_box_moves_the_right_side_out(chart, tree, styles, texts, offset):
    boxes, scene = _labelled(chart, tree, styles, texts)
    line = _verticals(scene, boxes[1][3])[0]
    assert boxes[3][0] - line == offset



@pytest.mark.parametrize("tree, styles, texts, right, gap", [
    ([[[]], [[]]], {1: 4, 2: 0, 3: 5}, {2: ["B2", "W" * 8], 3: ["B3", "W" * 8]}, 3, 50),
    ([[[]], [[]], [], [], []], {1: 4, 2: 0, 3: 5}, {2: ["B2", "W" * 8], 3: ["B3", "W" * 8]}, 3, 46),  # an earlier row
    ([[], [], [], [[]]], {1: 4, 2: 5}, {5: ["B5", "W" * 8]}, 5, 50),  # right of the second line
    ([[], [], [], [[]], [], []], {1: 4, 2: 5}, {5: ["B5", "W" * 8]}, 5, 46),  # an earlier row
    ([[], [], [], [], [], [[]]], {1: 4, 2: 5}, {7: ["B7", "W" * 8]}, 7, 50),  # the last row, though not the last box
    ([[], [], [], [], [], [], [], [[]]], {1: 4, 2: 5}, {9: ["B9", "W" * 8]}, 9, 50),
])
def test_only_the_last_row_of_fours_moves_a_right_column_out(chart, tree, styles, texts, right, gap):
    # docs/rendering/columns.md#the-right-columns-can-stand-off-further: 23 + 23 between the columns, or 23 + 27
    boxes, scene = _labelled(chart, tree, styles, texts)
    assert boxes[right][0] - boxes[right - 1][2] == gap


def _fours_lines(chart, tree):
    """Lay out a fours group under a root; return its two lines' x and its first row's boxes, left to right."""
    boxes, scene = _labelled(chart, tree, {1: 4}, {b: [f"B{b}", "Names"] for b in range(1, 30)})  # one width
    stem = [l for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) == boxes[1][3]][0]
    join = max(stem[0][1], stem[1][1])
    row_top = min(b[1] for n, b in boxes.items() if n != 1)
    return _verticals(scene, join), sorted((b for n, b in boxes.items() if n != 1 and b[1] == row_top), key=lambda b: b[0])


@pytest.mark.parametrize("k1", [1, 3])
def test_a_fours_second_line_leaves_out_the_push_from_its_middle_subtrees_reach_left(chart, k1):
    # docs/rendering/columns.md#fours-style-4: with a row of k1 under the first box, the second box's row of three
    # pushes its box further out than a single child does, but the second line stays where the single child puts it
    single, single_row = _fours_lines(chart, [[[] for _ in range(k1)], [[]], []])
    row, row_row = _fours_lines(chart, [[[] for _ in range(k1)], [[], [], []], []])
    assert row[1] - row[0] == single[1] - single[0]
    assert (row_row[1][0] - row[0]) - (single_row[1][0] - single[0]) > 0
    if k1 == 3:
        assert row[1] < row_row[2][2]  # through the third box


def _vertical_spans(scene):
    """The vertical connecting lines as (x, top, bottom): those that aren't a box's side."""
    spans = {(l[0][0], min(l[0][1], l[1][1]), max(l[0][1], l[1][1])) for l in scene.lines if l[0][0] == l[1][0]}
    return sorted(v for v in spans if not any(v[0] in (b[0], b[2]) and b[1] <= v[1] and v[2] <= b[3] for b in scene.boxes))


def test_a_style_8_trunk_of_one_box_over_a_group_counts_only_down_to_its_joining_line(chart):
    # docs/rendering/columns.md#trunks-styles-8-and-15: two boxes left of a trunk, the first over a style 8 group of one
    # box over a box, the second over a row of two: the boxes stand a row's 24 apart, the row 12 from the trunk below
    boxes, scene = _labelled(chart, [[[[]]], [[], []]], {1: 8, 2: 8})
    second = sorted((b for b in boxes.values() if b[1] == boxes[2][1]), key=lambda b: b[0])
    assert second[1][0] - second[0][2] == 24


def test_a_style_8_trunk_of_one_box_over_a_group_counts_again_below_its_box(chart):
    # docs/rendering/columns.md#trunks-styles-8-and-15: as above, but the first box's trunk of one is over a style 15
    # trunk of one, and the second box over a box over pairs of one: the pairs box stands 23 from the first trunk two
    # rows down, so the two boxes stand 46 apart
    boxes, scene = _labelled(chart, [[[[]]], [[[]]]], {1: 8, 2: 8, 3: 15, 5: 3})
    second = sorted((b for b in boxes.values() if b[1] == boxes[2][1]), key=lambda b: b[0])
    assert second[1][0] - second[0][2] == 46
    lowest = sorted((b for b in boxes.values() if b[1] == max(v[1] for v in boxes.values())), key=lambda b: b[0])
    assert lowest[1][0] - _centre(second[0]) == 23


def test_a_fours_of_threes_second_line_keeps_a_line_above_clear(chart):
    # docs/rendering/columns.md#fours-beside-a-neighbour: the third of five pairs boxes over fours of three whose last
    # box has a box below: the pairs line stands 22 from the fours' second line, which only counts towards the reach
    # for boxes beside it
    wide = {b: [f"B{b}", "Frances Long-Name"] for b in (7, 8, 9)}  # the fours' boxes
    boxes, scene = _labelled(chart, [[], [], [[], [], [[]]], [], []], {1: 3, 2: 4}, wide)
    spans = _vertical_spans(scene)
    pairs = max(spans, key=lambda v: v[2] - v[1])[0]
    join = min(spans)[1]
    assert pairs - max(v[0] for v in spans if v[1] == join) == 22


def _centre(box):
    return (box[0] + box[2]) // 2


@pytest.mark.parametrize("trunk, crosses", [(5, False), (4, True)])
def test_a_trunks_outer_column_keeps_its_subtree_clear_of_the_trunk(chart, trunk, crosses):
    # docs/rendering/columns.md#trunks-styles-8-and-15: the row under the first box, in the outer column, may not cross
    # the trunk where it runs, down to the last box's middle; with one row of boxes it hangs below that and does
    tree = [[[], [], [], []]] + [[] for _ in range(trunk - 1)]
    boxes, scene = _labelled(chart, tree, {1: 8}, {1: ["B1", "Manager"]})
    line = _verticals(scene, boxes[1][3])[0]
    row_right = boxes[trunk + 5][2]
    assert (row_right > line) if crosses else (line - row_right == 23)


@pytest.mark.parametrize("below", [0, 2, 5])
def test_a_style_16_line_to_one_box_reaches_twice_as_far_whatever_is_below(chart, below):
    # docs/rendering/columns.md#how-far-a-line-reaches: the pairs side beside it stands 24 past x − 1 + 2, not x − 1 + 1
    texts = {1: ["B1", "Frances Long-Name"], 2: ["B2", "Carla"], 3: ["B3", "G"], 4: ["B4", "Dominique Smith"],
             5: ["B5", "G"], 6: ["B6", "Frances Long-Name"], 7: ["B7", "A"]}
    boxes, scene = _labelled(chart, [[[[]]], [[[]]]], {1: 3, 2: 16, 3: below, 4: 4}, texts)
    line = _verticals(scene, boxes[2][3])[0]
    assert boxes[6][0] - line == 25


@pytest.mark.parametrize("right, style, reach", [([[], []], 4, 24), ([[], []], 0, 24), ([[[]], []], 0, 24),
                                                  ([[[]], [[]]], 0, 24), ([[[]], []], 4, 25), ([[[]], []], 8, 25),
                                                  ([[], [[]]], 3, 25)])
def test_a_style_16_line_to_one_box_over_a_group_reaches_twice_only_for_a_column_routine_group_with_groups_below(
        chart, right, style, reach):
    # docs/rendering/columns.md#how-far-a-line-reaches: the first box right of the pairs line stands 24 from the
    # style 16 line (x − 1 + 1) beside a row or childless pairs and fours, 25 (twice) beside pairs, fours or a trunk
    # one of whose boxes has a group below
    texts = {1: ["B1", "Frances Long-Name"], 2: ["B2", "Carla"], 3: ["B3", "G"], 4: ["B4", "Dominique Smith"]}
    boxes, scene = _labelled(chart, [[[[]]], right], {1: 3, 2: 16, 4: style}, texts)
    line = _verticals(scene, boxes[2][3])[0]
    assert boxes[6][0] - line == reach


@pytest.mark.parametrize("right, styles, first, beside", [([[[], []]], {}, 7, 25), ([[[], [], []]], {}, 7, 25),
                                                            ([[[], []]], {5: 3}, 7, 25), ([[[[], []]]], {}, 8, None)])
def test_a_style_16_line_to_one_box_over_a_group_reaches_twice_below_the_box(chart, right, styles, first, beside):
    # docs/rendering/columns.md#how-far-a-line-reaches: from below the box down to its subtree's bottom, the line
    # counts x − 1 + 2⌊w/2⌋, so a row there beside it stands 24 past that; a row lower than the subtree doesn't
    boxes, scene = _labelled(chart, [[[[]]], right], {1: 3, 2: 16, **styles}, {})
    line = _verticals(scene, boxes[2][3])[0]
    if beside is None:
        assert boxes[first][0] - line < 24  # lower than the subtree, it may come nearer the line than its block would let it
    else:
        assert boxes[first][0] - line == beside


@pytest.mark.parametrize("tree, styles, beside, row_right, past", [
    ([[[[], []]], [[[]]]], {1: 3, 2: 16, 4: 3, 5: 3}, 8, 6, 47),                  # below the box: kept
    ([[[[], [], []]], [[]]], {1: 3, 2: 16, 4: 3}, 8, 7, None),                     # at the line, beside its box: not
    ([[[[[], []]]], [[[]]]], {1: 3, 2: 12, 3: 16, 5: 3, 6: 3}, 9, 7, 47),          # at the line, under a column: kept
    ([[[[[], []]]], [[[]]]], {1: 3, 2: 3, 3: 16, 5: 3, 6: 3}, 9, 7, 47),           # under pairs of one: kept
    ([[[[[], []]]], [[[]]]], {1: 3, 2: 0, 3: 16, 5: 3, 6: 3}, 9, 7, None),         # under a row: not
    ([[[[[], []]]], [[[]]]], {1: 3, 2: 22, 3: 16, 5: 3, 6: 3}, 9, 7, 70)])         # under style 22: its own past that
def test_a_style_16_overhang_is_kept_below_its_boxes_and_at_its_line_only_beyond_its_parents_group(
        chart, tree, styles, beside, row_right, past):
    # docs/rendering/columns.md#overhang: the space kept runs 22 + ⌊w/2⌋ past the subtree's furthest outline, here a
    # row under the style 16 box, and a box packed against it stands 24 further: 47 past the row. A style 22 column
    # above keeps its own overhang below its box too, 23 past the style 16 one's
    boxes, scene = _labelled(chart, tree, styles, {})
    if past is None:
        assert boxes[beside][0] - boxes[row_right][2] != 47
    else:
        assert boxes[beside][0] - boxes[row_right][2] == past


def _line_beside(scene, box):
    """The vertical line nearest a box on its left that runs past the box's middle."""
    middle = (box[1] + box[3]) // 2
    return max(l[0][0] for l in scene.lines
               if l[0][0] == l[1][0] and l[0][0] < box[0] and min(l[0][1], l[1][1]) <= middle <= max(l[0][1], l[1][1]))


@pytest.mark.parametrize("tree, style, texts, gap", [
    ([[[]], []], 2, {4: ["B4"]}, 22),                          # a row narrower than the box: nearer
    ([[[]], []], 2, {4: ["B4", "Dominique Smit"]}, 22),        # 8 inside it still is
    ([[[]], []], 2, {4: ["B4", "Dominique Smith"]}, 23),       # as wide as the box: not
    ([[[], []], []], 2, {}, 22),                               # a row of two narrow boxes
    ([[[]], [], []], 2, {}, 23),                               # the second box has nothing below
    ([[[]], []], 12, {4: ["B4"]}, 22),                         # style 12 alike
    ([[[]], []], 12, {4: ["B4", "Dominique Smith"]}, 23)])
def test_a_column_is_nearer_when_what_is_below_each_box_but_the_last_stays_inside_it(chart, tree, style, texts, gap):
    # docs/rendering/columns.md#when-the-boxes-are-nearer: whatever the group below, it counts when it doesn't reach
    # out to the box's left edge
    boxes, scene = _labelled(chart, tree, {1: style}, {2: ["B2", "Dominique Smith"], **texts})
    assert boxes[2][0] - _line_beside(scene, boxes[2]) == gap


@pytest.mark.parametrize("texts, off", [({6: ["B6"]}, 28), ({6: ["B6", "Dominique Smith"]}, 29)])
def test_a_pairs_right_side_over_a_nearer_column_stands_off_from_where_its_boxes_less_the_near_gap_start(
        chart, texts, off):
    # docs/rendering/columns.md#the-right-side-can-stand-off-further: the column's boxes stand 50 from the right box,
    # or 51 when the row below its first box is as wide as it and so not nearer; the side is at the line + that − 23 + 1
    boxes, scene = _labelled(chart, [[], [[[]], []]], {1: 3, 2: 2}, {4: ["B4", "Dominique Smith"], **texts})
    line = _verticals(scene, boxes[1][3])[0]
    assert boxes[3][0] - line == off
    assert boxes[4][0] - boxes[3][0] == off + 22


def _outlined(chart, tree, styles, texts=None):
    """Lay out a tree whose boxes keep the texts given (the rest empty); return its outlines, top to bottom and left to
    right, its vertical lines as (x, top, bottom), and the scene."""
    from orgharness import trees

    verdict = chart.open(trees.build(tree, texts=texts or {}, styles=styles), metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    lines = sorted({(l[0][0], min(l[0][1], l[1][1]), max(l[0][1], l[1][1])) for l in scene.lines
                    if l[0][0] == l[1][0] and l[0][1] != l[1][1]})
    return sorted(scene.boxes, key=lambda b: (b[1], b[0])), lines, scene


_BESIDE_ROW = [[[[], []]], [[[]]]]  # a root row: B2 over B4 over B5 and B6, beside B3 over B7 over B8


def test_a_column_is_outlined_a_row_at_a_time(chart):
    # docs/rendering/columns.md#packing-against-other-columns: the row under the column's second box reaches past where
    # B10 stands, but lower down; B10 stays 24 from the column's first box (Generated/Style/ColumnRowsBesideRow)
    boxes, _ = _labelled(chart, [[[], [[], [], []], []], [[]]], {2: 2})
    assert boxes[10][0] - boxes[4][2] == 24
    assert boxes[9][2] > boxes[10][0]


def test_fours_of_one_over_a_column_packs_beside_a_row_a_row_at_a_time(chart):
    # docs/rendering/columns.md#packing-against-other-columns (Generated/Style/FoursOverColumnBesideRow)
    boxes, _ = _labelled(chart, _BESIDE_ROW, {4: 4, 5: 2})
    assert boxes[7][0] - boxes[6][2] == 24


def test_fours_of_one_over_a_row_packs_beside_a_row_a_row_at_a_time(chart):
    # docs/rendering/columns.md#packing-against-other-columns: empty boxes but a wide one over the row of two
    # (Generated/Style/FoursOverRowBesideRow)
    boxes, _, _ = _outlined(chart, _BESIDE_ROW, {4: 4}, {4: ["Director of Finance"]})
    row, fours = [b for b in boxes if b[1] == boxes[-1][1]][:2], [b for b in boxes if b[1] == boxes[3][1]][1]
    assert fours[0] - row[1][2] == 24


@pytest.mark.parametrize("styles, gap, line", [({4: 2}, 47, 25), ({4: 2, 5: 2}, 45, 23), ({4: 2, 5: 5}, 45, 23)])
def test_a_columns_line_counts_below_its_last_box_down_to_its_subtree(chart, styles, gap, line):
    # docs/rendering/columns.md#how-far-a-line-reaches: the line ends at B7's middle, but beside B6, lower down, it
    # counts x + 1 - 2 half pens over a row as wide as B7, x + 1 over a column or text list inside it
    # (Generated/Style/ColumnLineBelowLastBoxOverRow, ...OverColumn, ...OverTextList)
    boxes, scene = _labelled(chart, _BESIDE_ROW, styles)
    x = _verticals(scene, boxes[3][3])[-1]
    assert boxes[7][0] - boxes[6][2] == gap and x - boxes[6][2] == line


def test_a_text_lists_line_counts_x_plus_1_beside_and_below_a_box_over_a_text_list(chart):
    # docs/rendering/columns.md#how-far-a-line-reaches: B6 stands 23 from B3's list's line, which ends above it
    # (Generated/Style/TextListOverTextListBesideRow)
    boxes, scene = _labelled(chart, _BESIDE_ROW, {4: 5, 5: 5})
    x, top, bottom = next(l for l in _outlined(chart, _BESIDE_ROW, {4: 5, 5: 5}, {b: [f"B{b}"] for b in range(1, 9)})[1]
                          if l[1] == boxes[3][3] and l[0] > boxes[3][0])
    assert x - boxes[6][2] == 23 and bottom < boxes[6][1]


@pytest.mark.parametrize("tree, beside, gap", [([[[]], [[]], []], 5, 24), ([[[]], [[[], []]], []], 2, 46)])
def test_a_fours_box_right_of_its_line_in_the_last_row_clears_the_subtree_beside_it(chart, tree, beside, gap):
    # docs/rendering/columns.md#packing-against-other-columns: B3 clears B2's column as a bounding box, 24 from its box;
    # with a row below B3's column box reaching behind B3 it doesn't, and stands 46 from B2
    # (Generated/Style/FoursLastRowClearsBeside, FoursLastRowReachingBehind)
    boxes, _ = _labelled(chart, tree, {1: 4, 2: 2, 3: 2})
    assert boxes[3][0] - boxes[beside][2] == gap


def test_a_fours_right_column_stands_off_by_the_programs_measure_of_what_is_below(chart):
    # docs/rendering/columns.md#the-right-side-can-stand-off-further: fours of two, the second over a column whose box
    # is over a row of one (Generated/Style/FoursOfTwoOverColumnOverRow)
    boxes, lines, _ = _outlined(chart, [[], [[[]]]], {1: 4, 2: 2}, {3: ["Product Manager"], 5: ["QA"]})
    line = next(x for x, top, bottom in lines if top < boxes[1][1] < bottom and boxes[1][2] < x < boxes[2][0])
    assert boxes[2][0] - line == 29


def test_an_empty_text_list_boxs_line_counts_down_to_its_middle(chart):
    # docs/rendering/lists-and-stacks.md#lines: the line is drawn to the empty box's first line's top, above the
    # column's box beside it, but counts to the box's middle: 25 from that box (Generated/Style/EmptyTextListBesideColumn)
    boxes, lines, _ = _outlined(chart, [[[[]], [[]]]], {3: 2, 4: 5})
    column = boxes[-1]
    x, top, bottom = max(l for l in lines if l[1] == boxes[2][3])
    assert x - column[2] == 25 and bottom < column[1]


def test_a_stack_mixing_boxes_over_columns_with_wider_boxes_is_framed_as_over_columns(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: Chief Executive, wider than its row of one, and an empty box over
    # a column: the frame's lines are 9 outside the wide box, the right one a unit past the column's box
    # (Generated/Style/StackMixingColumnsAndWiderBoxes)
    boxes, lines, _ = _outlined(chart, [[[[]], [[]]]], {2: 6, 4: 2}, {3: ["Chief Executive"]})
    wide, column = boxes[2], boxes[-1]
    frame = [x for x, top, bottom in lines if top < wide[1] and bottom > column[3]]
    assert frame == [wide[0] - 9, wide[2] + 9] and frame[1] == column[2] + 1


def test_a_right_box_clears_the_subtree_beside_it_only_down_to_its_own(chart):
    # docs/rendering/columns.md#packing-against-other-columns: the row two levels under the left box hangs below all of
    # the right box's subtree, so the right box stays the near gap from the line though the row reaches past it
    boxes, scene = _labelled(chart, [[[[], [], []]], [[]]], {1: 3}, {1: ["B1", "Manager"]})
    line = _verticals(scene, boxes[1][3])[0]
    assert boxes[3][0] - line == 23 and boxes[7][2] > boxes[3][0]


def test_a_fours_parent_counts_the_first_line_moved_with_its_packed_column(chart):
    # docs/rendering/columns.md#fours-style-4: the second box is packed out by the row beside it, and the parent stands
    # midway between the second line and where the first line would be had it moved out with that column
    boxes, scene = _labelled(chart, [[[], []], [[]], []], {1: 4}, {1: ["B1", "Manager"]})
    assert boxes[3][0] - boxes[2][2] > 46
    assert _centre(boxes[1]) == (boxes[3][0] - 23 + boxes[4][2] + 23) // 2


@pytest.mark.parametrize("name, inside", [("Bo", -7), ("Box", -5), ("Boxo", -3), ("Boxoo", -1), ("Boxooo", 1),
                                          ("Boxoooo", 2), ("Boxooooo", 2)])
def test_a_style_9_frame_over_a_text_list_within_its_box_goes_as_far_in_as_the_list_lets_it(chart, name, inside):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: under border 0x33 the frame's left line is
    # ⌊width/8⌋ − 13 from the box's rectangle, as over a list reaching past the box, until 2 inside it
    from orgharness import mutate, trees

    data = mutate.edit(trees.build([[[]]], texts={1: ["B1"], 2: [name], 3: ["B3"]}, styles={1: 9, 2: 5}),
                       ["set=0x0053#*:2:u16=51"])
    scene = Scene.of(chart.open(data, metafile=True))
    box = next(r for r, p, b in scene.fills if 200 < r[1] < 260)
    frame = [l for l, p in zip(scene.lines, scene.line_pens)
             if p and p["width"] == 2 and l[0][1] == l[1][1] == box[1] - 11]
    left = min(min(l[0][0], l[1][0]) for l in frame)
    assert left - box[0] == inside
    assert inside == min(2, (box[2] - box[0]) // 8 - 13)


def test_a_fields_trailing_spaces_dont_count(chart):
    # docs/rendering/text.md#which-lines-a-box-has: "Box " is sized and drawn as "Box"; leading spaces are kept
    from orgharness import trees

    def laid(texts):
        scene = Scene.of(chart.open(trees.build([[], []], texts=texts), metafile=True))
        return sorted(r for r, p, b in scene.fills), sorted(t.text for t in scene.texts if t.y > 60)

    spaced = laid({1: ["Box "], 2: ["Bo x  "], 3: ["Box two  ", "VP "]})
    assert spaced == laid({1: ["Box"], 2: ["Bo x"], 3: ["Box two", "VP"]})
    assert "Box" in spaced[1]
    assert laid({1: ["Box"], 2: ["  Box"], 3: ["A"]})[1] != laid({1: ["Box"], 2: ["Box"], 3: ["A"]})[1]


@pytest.mark.parametrize("border, name, tree, offset", [
    (13, "B", [[[], []], []], 23), (14, "B", [[[], []], []], 25), (22, "B", [[[], []], []], 25),
    (22, "Box", [[[], []], []], 23), (22, "Boxoo", [[[], []], []], 21), (23, "B", [[[], []], []], 27),
    (51, "B", [[[], []], []], 29), (51, "Boxoo", [[[], []], []], 23),
    (22, "B", [[[], []]], 21),  # the last box's column doesn't push
])
def test_a_style_9_box_over_a_column_keeps_its_columns_line_clear_of_the_line(chart, border, name, tree, offset):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a box over a column, but the last, keeps its
    # column's line, ⌊width/8⌋ into it, 23 + W from the line the stack hangs from; the boxes move out for a narrow one
    from orgharness import mutate, trees

    texts = {i: [f"B{i}"] for i in range(1, 6)}
    texts[2] = [name]
    data = mutate.edit(trees.build(tree, texts=texts, styles={1: 9, 2: 2}), [f"set=0x0053#*:2:u16={border}"])
    scene = Scene.of(chart.open(data, metafile=True))
    root = min((r for r, p, b in scene.fills), key=lambda r: r[1])
    box = next(r for r, p, b in scene.fills if 190 < r[1] < 215)
    line = next(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) == root[3])
    assert box[0] - line == offset

# Drawing shapes (docs/rendering/shapes.md)


def _shape_lines(scene, near):
    """The printed lines with an end within the box `near` (l, t, r, b)."""
    l, t, r, b = near
    return sorted(tuple(sorted(line)) for line in scene.lines
                  if any(l <= x <= r and t <= y <= b for x, y in line))


def test_a_rectangles_border_is_drawn_inside_its_edges(chart):
    scene = _scene(chart, "Generated", "Draw", "Rectangle.opx")  # stored 190, 300, 490, 450
    assert _shape_lines(scene, (180, 290, 500, 460)) == [((191, 301), (191, 449)), ((191, 301), (489, 301)),
                                                         ((191, 449), (489, 449)), ((489, 301), (489, 449))]


@pytest.mark.parametrize("name, corner", [("ZeroX.opx", (7, 97)), ("ZeroY.opx", (176, 7))])
def test_a_shape_at_the_page_edge_is_drawn_6_in(chart, name, corner):
    # stored at x 0 (or y 0), the rectangle's border is drawn as if it were stored at 6: one inside that
    scene = _scene(chart, "Rectangle", name)
    assert corner in {p for line in scene.lines for p in line}


@pytest.mark.parametrize("name, outline, texts", [
    ("Shadow/ShadowNone.opx", (864, 59, 929, 102), [(869, 89, "Text")]),  # sized to its text: 1 wider than stored
    ("Height1.opx", (864, 59, 928, 152), [(869, 89, "Tex"), (869, 122, "t")]),  # wraps within its stored width
    ("Height2.opx", (864, 59, 928, 135), [(869, 89, "Tex"), (869, 122, "t")]),  # and grows down to fit
])
def test_a_text_box_is_sized_by_its_text(chart, name, outline, texts):
    scene = _scene(chart, "TextBox", name)
    l, t, r, b = outline
    assert {((l, t), (r, t)), ((r, t), (r, b)), ((r, b), (l, b)), ((l, b), (l, t))} <= {
        line for line in scene.lines} | {(line[1], line[0]) for line in scene.lines}
    assert [(x.x, x.y, x.text) for x in scene.texts if x.x > 800] == texts


@pytest.mark.parametrize("thickness", [1, 2, 4, 6, 8, 12])
def test_an_arrowed_line_stops_two_and_a_half_pens_short(chart, thickness):
    tree = opx.parse(read(LINE))
    line = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    for end in (0, 1):
        _insert_after(line, 0x0083, 0x0094, struct.pack("<7H", 14, 0, 0, 0, end, 0, 0))
    _insert_after(line, 0x0083, 0x0056, struct.pack("<5HI", 14, 1, thickness, 0, 0, 0)[:14])
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    y = 299 + thickness // 2  # the stored top + half the pen
    back = int(2.5 * thickness)
    drawn = [(l, c) for l, c, p in zip(scene.lines, scene.line_clips, scene.line_pens)
             if p and p["width"] == thickness and l[0][1] == l[1][1] == y]
    assert drawn == [(((190 + back, y), (490 - back, y)), (190 + back, y - 100, 490 - back, y + 100))]


def test_a_dashed_line_on_a_slope_is_cut_by_whole_pen_widths(chart):
    scene = _scene(chart, "Lines", "Style", "DashedWide.opx")  # 12 wide, from (804, 118) to (1131, 69)
    pieces = sorted(l for l, p in zip(scene.lines, scene.line_pens) if p and p["width"] == 12)
    # 36 on and 24 off along the line, then solid once a dash no longer fits, to the length truncated
    assert pieces == [((804, 118), (839, 113)), ((863, 110), (898, 104)), ((922, 101), (958, 95)),
                      ((982, 92), (1017, 86)), ((1041, 83), (1076, 78)), ((1076, 78), (1130, 70))]


# Assistants (style 25) and the silent position (docs/rendering/assistants-and-co-managers.md)


@pytest.mark.parametrize("name, tree", [("Assistant", ["A"]), ("AssistantAndSubordinate", ["A", []])])
def test_trees_builds_assistants_as_the_program_does(chart, name, tree):
    from orgharness import trees

    built = trees.build(tree, texts={1: ["Name", "Title", "Comment1", "Comment2"]})
    want = Scene.of(chart.open(read(os.path.join(REPO, "Samples", "Generated", "Structure", f"{name}.opx")), metafile=True))
    got = Scene.of(chart.open(built, metafile=True))
    assert sorted(got.boxes) == sorted(want.boxes) and sorted(got.lines) == sorted(want.lines)


def _assistant_boxes(chart, tree, texts=None):
    from orgharness import trees

    def count(t):
        if t == "A":
            return 1
        if isinstance(t, tuple):
            return 1 + sum(count(c) for c in t[1])
        return 1 + sum(count(c) for c in t) + (1 if any(c == "A" or isinstance(c, tuple) for c in t) else 0)

    labels = {b: [f"B{b}"] for b in range(1, count(tree) + 1)}
    labels.update(texts or {})
    scene = Scene.of(chart.open(trees.build(tree, texts=labels), metafile=True))
    found = {}
    for t in scene.texts:
        if t.text.startswith("B") and t.text[1:].isdigit():
            for box in scene.boxes:
                if box[0] <= t.x <= box[2] and box[1] <= t.y <= box[3]:
                    found[int(t.text[1:])] = box
    return found, scene


def test_assistants_hang_their_boxes_own_gap_below_the_parent(chart):
    # The program writes an assistant's 0x0054 with offset 10 at 0, so it comes 0 + 1 + 22 + 1 below its parent
    boxes, _ = _assistant_boxes(chart, ["A", "A", "A"])
    assert boxes[2][1] - boxes[1][3] == 24
    line = boxes[2][2] + 23
    assert boxes[3][0] == line + 23 and boxes[4][0] == boxes[2][0]  # pairs either side of the line
    assert boxes[4][1] == boxes[2][3] + 16


def test_a_silent_positions_groups_hang_below_the_assistants(chart):
    # B2 the assistant with children B4, B5; B3 the silent position; B6 the subordinate below it
    boxes, scene = _assistant_boxes(chart, [("A", [[], []]), []])
    line = (boxes[1][0] + boxes[1][2]) // 2
    assert boxes[6][1] == max(boxes[4][3], boxes[5][3]) + 46  # below the assistant's subtree
    assert (boxes[6][0] + boxes[6][2]) // 2 == line  # centred on the line
    assert boxes[5][2] + 23 == line  # the assistant's subtree clears the line, which runs on to B6
    middle = (boxes[2][1] + boxes[2][3]) // 2
    assert ((line, middle), (line, boxes[6][1])) in scene.lines  # on from the assistant's middle


def test_a_missing_face_is_replaced_by_the_last_family_offered(chart):
    from windowsharness import fonts

    data = read(os.path.join(REPO, "Samples", "Plus", "Level2.opx"))  # font 0's name is garbage
    order = dict(fonts.FAMILIES)
    try:
        faces = {t.font["face"] for t in Scene.of(chart.open(data, metafile=True)).texts}
        assert b"Verdana" in faces  # the last listed that isn't a symbol font
        fonts.FAMILIES.clear()
        fonts.FAMILIES.update({k: order[k] for k in order if k != "Verdana"})
        faces = {t.font["face"] for t in Scene.of(chart.open(data, metafile=True)).texts}
        assert b"Trebuchet MS" in faces and b"Verdana" not in faces
    finally:
        fonts.FAMILIES.clear()
        fonts.FAMILIES.update(order)


def test_co_managers_rise_to_a_second_line_split_at_the_stem(chart):
    scene = Scene.of(chart.open(read(os.path.join(REPO, "Samples", "Generated", "Structure", "CoManagers.opx")), metafile=True))
    clipped = {line: clip for line, clip in zip(scene.lines, scene.line_clips)}
    # each co-manager's rise from its outline bottom, clipped there and 100 past the line, as a stem is
    assert clipped[((509, 320), (509, 343))] == (409, 320, 609, 443)
    assert clipped[((715, 320), (715, 343))] == (615, 320, 815, 443)
    # and the line between their centres, in two pieces split at the parent's stem (612), unclipped
    assert clipped[((509, 343), (612, 343))] is None and clipped[((612, 343), (715, 343))] is None


# Connectors (docs/rendering/connectors.md)

CONNECTOR = os.path.join(REPO, "Samples", "Generated", "Connector", "BottomToBottom.opx")


def _with_connector(data, start, end, group, start_side, end_side, width=2, style=1, offsets=None, end_group=None):
    """data with one connector from box `start` to box `end` of `group` (or `end_group`), its line solid (or
    `style`) `width` wide, with the sample's offsets of 18 or `offsets`."""
    import copy

    tree = opx.parse(data)
    section = copy.deepcopy(next(s for s, _ in opx.parse(read(CONNECTOR)).root.walk() if s.is_section and s.id == 0x4012))
    record = next(c for c in section.children if c.id == 0x0055)
    record.payload[2:14] = struct.pack("<6H", start, group, start_side, end, group if end_group is None else end_group,
                                       end_side)
    if offsets:
        record.payload[14:26] = struct.pack("<3I", *offsets)
    for c in section.children:
        if c.id == 0x0056:
            c.payload[2:6] = struct.pack("<HH", style, width)
    section.children = [c for c in section.children if c.id != 0x0088]
    canvas = _canvas(tree)
    canvas.children = [c for c in canvas.children if not (c.is_section and c.id == 0x4012)]
    at = next(i for i, c in enumerate(canvas.children) if c.is_section and c.id == 0x4006) + 1
    canvas.children.insert(at, section)
    return opx.fix_footer(opx.serialize(tree))


def _connector_ends(chart, data):
    """The connector's pieces (the lines that aren't box edges or the group's own lines), as a set of segments."""
    from orgharness.app import WHOLE_CHART

    scene = Scene.of(chart.open(data, metafile=True, area=WHOLE_CHART))
    return {tuple(sorted(l)) for l in scene.lines}


LEFT, TOP, RIGHT, BOTTOM = 1, 2, 3, 4


def test_a_connector_moves_4_off_the_sides_a_pairs_group_uses_by_position(chart):
    from orgharness import trees

    # boxes 5 and 6 are a pairs group whose first box has an odd number: the left of the first and the right of
    # the second are taken, by position, not by number
    data = trees.build([[[], []], [], []], styles={1: 0, 2: 3})
    plain = _connector_ends(chart, data)
    across = _connector_ends(chart, _with_connector(data, 5, 6, 2, LEFT, RIGHT)) - plain
    assert ((240, 389), (258, 389)) in across and ((668, 389), (686, 389)) in across  # middles are 385
    inner = _connector_ends(chart, _with_connector(data, 5, 6, 2, RIGHT, BOTTOM)) - plain
    assert ((440, 385), (458, 385)) in inner


def test_a_connector_moves_4_off_a_rows_tops(chart):
    from orgharness import trees

    data = trees.build([[], [], []])  # boxes 2 and 3 in a row, centres 406 and 612; their tops are taken
    plain = _connector_ends(chart, data)
    tops = _connector_ends(chart, _with_connector(data, 2, 3, 1, TOP, TOP)) - plain
    assert ((410, 264), (410, 282)) in tops and ((608, 264), (608, 282)) in tops  # both move inwards
    bottoms = _connector_ends(chart, _with_connector(data, 2, 3, 1, BOTTOM, BOTTOM)) - plain
    assert ((410, 320), (410, 338)) in bottoms and ((612, 320), (612, 338)) in bottoms  # the start only


def test_connector_offsets_go_to_the_paths_movable_segments(chart):
    """docs/rendering/connectors.md: the offsets go to the movable segments in order; of two ends on the same kind of side the outer
    takes the first; boxes one above another are gone round on the right; a bottom above a top meets below it."""
    from orgharness import trees

    # A column of three below one box: boxes 3 and 4 have outlines 543..725 across, 366..404 and 420..458 down.
    column = trees.build([[[], [], []]], styles={1: 0, 2: 2})
    plain = _connector_ends(chart, column)
    bottoms = _connector_ends(chart, _with_connector(column, 3, 4, 2, BOTTOM, BOTTOM, offsets=(10, 30, 25))) - plain
    assert bottoms == {((634, 404), (634, 429)), ((634, 429), (755, 429)), ((755, 429), (755, 468)),
                       ((634, 468), (755, 468)), ((634, 458), (634, 468))}  # the lower bottom is the outer: 10; the other 25; round at 725 + 30
    side = _connector_ends(chart, _with_connector(column, 3, 4, 2, LEFT, TOP, offsets=(10, 30, 25))) - plain
    assert side == {((634, 410), (634, 420)), ((513, 410), (634, 410)), ((513, 389), (513, 410)),
                    ((513, 389), (543, 389))}  # drawn from the top: 10 out, then the side's stub at the second, 30

    row = trees.build([[], [], []])  # boxes 2 and 3 in a row, tops at 282, both taken
    plain = _connector_ends(chart, row)
    tops = _connector_ends(chart, _with_connector(row, 2, 3, 1, TOP, TOP, offsets=(10, 30, 25))) - plain
    assert ((410, 272), (608, 272)) in tops  # the first offset, not the outer of 10 and 25

    # Box 4 (a top-level box, bottom 320) above box 5 (a level lower, top 366): they face each other.
    levels = trees.build([[[]], [], []], styles={1: 0, 2: 0})
    plain = _connector_ends(chart, levels)
    facing = _connector_ends(chart, _with_connector(levels, 4, 5, 1, BOTTOM, TOP, offsets=(25, 7, 12), end_group=2))
    assert ((410, 345), (818, 345)) in facing - plain  # 25 below the bottom


@pytest.mark.parametrize("width", [1, 2, 6, 12])
def test_an_arrowed_connector_stops_a_pen_width_short(chart, width):
    data = mutate.edit(read(os.path.join(REPO, "Samples", "Generated", "Arrow", "ConnectorBoth.opx")),
                       [f"set=0x0056#*:2:u16=1"])
    tree = opx.parse(data)
    for s, _ in tree.root.walk():
        if s.is_section and s.id == 0x4012:
            for c in s.children:
                if c.id == 0x0056:
                    c.payload[4:6] = struct.pack("<H", width)
    scene = Scene.of(chart.open(opx.fix_footer(opx.serialize(tree)), metafile=True))
    starts = {min(l[0][1], l[1][1]) for l, p in zip(scene.lines, scene.line_pens)
              if p and p["width"] == width and l[0][0] == l[1][0] == 498}
    assert 320 + width in starts  # the box's bottom is at 320


def _hidden_segments(chart, data, lines_section):
    """For each segment number, the lines that go when only that segment is hidden."""
    def drawn(d):
        scene = Scene.of(chart.open(d, metafile=True))
        edges = set()
        for l, t, r, b in scene.boxes:
            edges |= {((l, t), (r, t)), ((r, t), (r, b)), ((r, b), (l, b)), ((l, b), (l, t))}
        return {tuple(sorted(l)) for l in scene.lines if l not in edges and (l[1], l[0]) not in edges}

    every = drawn(data)
    found = {}
    for k in range(20):
        tree = opx.parse(data)
        section = [s for s, _ in tree.root.walk() if s.is_section and s.id == 0x400C][lines_section]
        section.children = [opx.Item(id=0x0056, offset=0, payload=bytearray(struct.pack("<4H", 14, 0, 2, k) + bytes(6)))]
        gone = every - drawn(opx.fix_footer(opx.serialize(tree)))
        if gone:
            found[k] = sorted(gone)
    return found


def test_co_managers_segments_follow_the_rows(chart):
    found = _hidden_segments(chart, read(os.path.join(REPO, "Samples", "Generated", "Structure", "CoManagers.opx")), 1)
    assert sorted(found) == list(range(9))
    assert found[5] == [((509, 320), (509, 343))] and found[8] == [((612, 343), (715, 343))]  # rises, then pieces


def test_fours_number_a_piece_a_row_on_each_line(chart):
    from orgharness import trees

    found = _hidden_segments(chart, trees.build([[[], [], [], [], []]], styles={1: 0, 2: 4}), 2)
    assert sorted(found) == [0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11]  # 9: the second line has no box in the second row


def test_a_shape_is_kept_6_inside_the_page(chart):
    base = read(os.path.join(REPO, "Samples", "Generated", "Draw", "Rectangle.opx"))  # 300 wide
    for left, border in ((3, 7), (2000, 1217)):
        data = mutate.edit(base, [f"set=0x0083#0:8:u32={left}", f"set=0x0083#0:12:u32={left + 300}"])
        xs = {x for l in Scene.of(chart.open(data, metafile=True)).lines for x, _ in l}
        assert border in xs  # its border at 6 + 1 from the left, or 6 + 1 inside the right


def test_trees_builds_co_managers_as_the_program_does(chart):
    from orgharness import trees

    built = trees.build(["M", "M"], texts={1: ["Name", "Title", "Comment1", "Comment2"]})
    want = Scene.of(chart.open(read(os.path.join(REPO, "Samples", "Generated", "Structure", "CoManagers.opx")), metafile=True))
    got = Scene.of(chart.open(built, metafile=True))
    assert sorted(got.boxes) == sorted(want.boxes) and sorted(got.lines) == sorted(want.lines)


def test_groups_below_co_managers_hang_from_the_second_line(chart):
    from orgharness import trees

    def rows(scene):
        tops = sorted({b[1] for b in scene.boxes})
        return [sorted((b for b in scene.boxes if b[1] == t), key=lambda b: b[0]) for t in tops]

    one = Scene.of(chart.open(trees.build(["M", "M", []]), metafile=True))
    (parent,), co, (child,) = rows(one)
    stem = (parent[0] + parent[2]) // 2
    second = co[0][3] + 23  # offset 12 + o/2 below the co-managers
    assert child[1] == second + 45 and (child[0] + child[2]) // 2 == stem
    two = Scene.of(chart.open(trees.build(["M", "M", [], []]), metafile=True))
    assert ((stem, second), (stem, second + 22)) in two.lines  # the stem: offset 10 down from the second line
    deep = Scene.of(chart.open(trees.build(["M", "M", [[], []], []]), metafile=True))
    (parent,), co, below, _ = rows(deep)
    # centred on the stem by its own row, though its first box's children spread out to the left
    assert (below[0][0] + below[-1][2]) // 2 == (parent[0] + parent[2]) // 2


# Text shadows and the stepped box shadows (docs/rendering/text.md and docs/rendering/drawing.md)


@pytest.mark.parametrize("kind, v, h, main, copies", [
    (1, 2, 2, (574, 120), [(576, 122)]),
    (1, -2, -2, (574, 122), [(572, 120)]),  # the text moves down when the shadow goes up
    (2, 3, 1, (574, 120), [(574, 121), (574, 122), (575, 123)]),  # steps of k/n, truncated
    (7, -1, 3, (574, 121), [(575, 121), (576, 121), (577, 120), (573, 121), (572, 121), (571, 122)]),
])
def test_a_text_shadow_is_drawn_as_stepped_copies(chart, kind, v, h, main, copies):
    from orgharness import trees

    texts = [(t.x, t.y) for t in Scene.of(chart.open(
        _text_shadow(trees.build([], texts={1: ["Name"]}), kind, v, h), metafile=True)).texts if t.text == "Name"]
    assert texts == copies + [main]


@pytest.mark.parametrize("kind, v, h, near, far", [
    (5, 3, 1, [(565, 90), (565, 91), (566, 92)], [(565, 88), (565, 87), (564, 86)]),  # raised: moved, truncated
    (7, 3, 1, [(658, 141), (658, 142), (659, 143)], [(565, 88), (565, 87), (564, 86)]),  # frame: grown
])
def test_raised_shadows_step_both_ways(chart, kind, v, h, near, far):
    from orgharness import trees

    scene = Scene.of(chart.open(_with_shadows(trees.build([], texts={1: ["Name"]}), kind, v, h), metafile=True))
    corners = {}
    for line, pen in zip(scene.lines, scene.line_pens):
        corners.setdefault(pen["colour"] & 0xFFFFFF, set()).update(line)
    for x, y in near:  # the shadow colour (black by default) towards the offsets
        assert (x, y) in corners[0] or any(p[0] == x and p[1] == y for p in corners[0])
    for x, y in far:  # the highlight (white) away from them
        assert (x, y) in corners[0xFFFFFF]


def test_a_hairline_box_reaches_one_past_its_outline(chart):
    from orgharness import trees

    data = mutate.edit(trees.build([[], [], []], texts={b: ["Name", "Title"] for b in range(1, 5)}),
                       ["set=0x0053#*:2:u16=10"])
    boxes = sorted(Scene.of(chart.open(data, metafile=True)).boxes)
    row = [b for b in boxes if b[1] == 213]
    assert [b[0] - a[2] for a, b in zip(row, row[1:])] == [23, 23]  # 22 + 2 x floor(1/2) + the 1 it reaches
    top = next(b for b in boxes if b[1] == 85)
    assert row[0][1] - top[3] == 45  # levels: 1 below the outline, then the usual gaps


def _corner(width, height, factor):
    """The program's corner size (0x42D580): the shorter side x the factor (at most 0.4), truncated, rounded up to even."""
    size = int(min(abs(width), abs(height)) * min(factor, 0.4))
    return size + size % 2


def _shape_inset(shape, m):
    """What a shape adds to each inset (0x440CD6): k = 0.3 x 0.25 for rounded, 0.5 x 0.2 for an octagon."""
    k = {1: 0.25 * 0.3, 2: 0.2 * 0.5}[shape]
    return int(m * k / (1 - 2 * k))


def _outline(scene):
    """A single box's outline: from its rectangle, round rectangle (whose right and bottom are one past) or octagon."""
    if scene.round_rects:
        (l, t, r, b, _, _), = scene.round_rects
        return l, t, r - 1, b - 1
    if scene.boxes:
        return scene.boxes[0]
    q = next(q for q, brush in zip(scene.polygons, scene.polygon_brushes) if brush["style"] == 0)
    return min(p[0] for p in q), min(p[1] for p in q), max(p[0] for p in q), max(p[1] for p in q)


@pytest.mark.parametrize("lines", [["A"], ["Name", "Title"], ["A wider line of text", "B", "C", "D"]])
@pytest.mark.parametrize("shape", [1, 2])
def test_a_shaped_box_grows_each_inset_by_a_share_of_its_shorter_side(chart, lines, shape):
    from orgharness import trees

    def outline(s):
        data = mutate.edit(trees.build([], texts={1: lines}), [f"set=0x0053#*:4:u16={s}"])
        return _outline(Scene.of(chart.open(data, metafile=True)))

    l, t, r, b = outline(0)
    e = _shape_inset(shape, min(r - l, b - t) - 2)  # the natural size, inside the default border's outline
    sl, st, sr, sb = outline(shape)
    assert (sr - sl, sb - st) == (r - l + 2 * e, b - t + 2 * e)


@pytest.mark.parametrize("width, height", [(180, 36), (180, 60), (300, 20), (40, 120), (500, 90)])
@pytest.mark.parametrize("shape", [1, 2])
def test_an_empty_shaped_box_grows_as_wide_and_loses_as_much_height(chart, width, height, shape):
    from orgharness import trees

    data = mutate.edit(trees.build([], texts={1: [""]}), [f"set=0x0053#*:4:u16={shape}",
                                                          f"set=0x0054#*:6:u16={width}", f"set=0x0054#*:8:u16={height}"])
    l, t, r, b = _outline(Scene.of(chart.open(data, metafile=True)))
    w, h = max(width, 34), max(height, 25)
    e = _shape_inset(shape, min(w, h))
    assert (r - l, b - t) == (w + 2 * e + 2, max(h - 2 * e, 25 + 2 * e) + 2)


@pytest.mark.parametrize("name, outer, inset", [("Border2", 2, 0), ("Border10", 4, 5), ("Border6", 2, 7)])
def test_a_rounded_boxs_corners(chart, name, outer, inset):
    scene = _scene(chart, "Generated", "Shape", f"Rounded{name}.opx")
    (l, t, r, b, ew, eh), = scene.round_rects
    r, b = r - 1, b - 1  # RoundRect's right and bottom are one past the outline
    assert ew == eh == 2 * _corner(r - l + outer, b - t + outer, 0.25)  # the fill: the outline grown by the pen
    # The border's arcs: a circle the line's own rectangle's corner x 2 across; a double border's inner line is
    # drawn first and its outer line's circle is the inner's grown by the inset.
    inner = (l + inset, t + inset, r - inset, b - inset)
    d = 2 * _corner(inner[2] - inner[0], inner[3] - inner[1], 0.25)
    tl = sorted((a for a in scene.arcs if a[4] == a[0] + (a[2] - a[0]) // 2 and a[5] == a[1]), key=lambda a: -a[0])
    assert tl[0][:4] == (*inner[:2], inner[0] + d, inner[1] + d)
    if inset:
        assert tl[1][:4] == (l, t, l + d + 2 * inset, t + d + 2 * inset)
    h = d // 2
    # The top edge runs from the right arc's end to one short of the left arc's start.
    assert ((inner[2] - h, inner[1]), (inner[0] + h - 1, inner[1])) in scene.lines


def test_an_octagonal_boxs_corners_are_cut_from_each_outline(chart):
    scene = _scene(chart, "Generated", "Shape", "OctagonBorder10.opx")
    fill, outer, inner = [q for q, _ in sorted(zip(scene.polygons, scene.polygon_brushes), key=lambda x: (x[1]["style"], x[0][0][0]))]
    assert fill == outer and [p["width"] for p in scene.polygon_pens if p["style"] == 0] == [4, 2]
    for q in (outer, inner):
        l, t, r, b = min(p[0] for p in q), min(p[1] for p in q), max(p[0] for p in q), max(p[1] for p in q)
        c = _corner(r - l, b - t, 0.2)
        assert q == [(l, t + c), (l + c, t), (r - c, t), (r, t + c), (r, b - c), (r - c, b), (l + c, b), (l, b - c), (l, t + c)]


def test_a_dotted_octagon_draws_its_cuts_solid_and_its_edges_clear_of_them(chart):
    scene = _scene(chart, "Generated", "Shape", "OctagonDotted.opx")
    lines = list(zip(scene.lines, scene.line_clips))
    (l, t, r, b) = _outline(scene)
    c = _corner(r - l, b - t, 0.2)
    assert lines[0] == (((l, t + c), (l + c, t)), (l - 100, t - 100, l + c, t + c))  # a cut, clipped to its corner
    assert lines[1] == (((l + c + 2, t), (l + c + 4, t)), (l + c + 2, t - 100, l + c + 4, t + 100))  # a unit clear


@pytest.mark.parametrize("border, name, shape", [(0, "N", 2), (1, "Name", 2), (22, "N", 1), (51, "Name", 1), (0, "Name", 2)])
def test_a_column_leaves_a_shaped_parent_clear_of_its_corner(chart, border, name, shape):
    from orgharness import trees

    data = mutate.edit(trees.build([[]], styles={1: 2}, texts={1: [name], 2: ["Q"]}),
                       [f"set=0x0053#*:2:u16={border}", f"set=0x0053#*:4:u16={shape}"])
    scene = Scene.of(chart.open(data, metafile=True))
    if shape == 1:
        l, t, r, b, _, _ = min(scene.round_rects, key=lambda q: q[1])
        r, b = r - 1, b - 1
    else:
        q = min((q for q, br in zip(scene.polygons, scene.polygon_brushes) if br["style"] == 0), key=lambda q: q[1][1])
        l, t, r, b = min(p[0] for p in q), min(p[1] for p in q), max(p[0] for p in q), max(p[1] for p in q)
    grow = {0: 0, 1: 1, 22: 2, 51: 1}[border]  # half the outer width, rounded up
    width, height = r - l + 2 * grow, b - t + 2 * grow
    corner = _corner(width, height, 0.25 if shape == 1 else 0.2)
    x = l - grow + (corner + 3 if corner > width // 8 else width // 8)
    assert any(a[0] == bb[0] == x and min(a[1], bb[1]) in (b, b + 1, b + 2) for a, bb in scene.lines)


@pytest.mark.parametrize("name, steps", [
    ("LineShadowDrop", {0x223311: [(2, 3)]}),
    ("LineShadowBlock", {0x223311: [(0, 1), (1, 2), (2, 3)]}),  # k/n of the offsets, truncated
    ("LineShadowFrame", {0x223311: [(0, 1), (1, 2), (2, 3)], 0x556644: [(0, -1), (-1, -2), (-2, -3)]}),
    # a connector's frame keeps its end on the box: the copies don't move along the end's (vertical) piece
    ("ConnectorShadowFrame", {0x223311: [(0, 0), (1, 0), (2, 0)], 0x556644: [(0, 0), (-1, 0), (-2, 0)]}),
])
def test_an_arrowhead_has_its_lines_shadow(chart, name, steps):
    # Colours stored red, blue, green: 11 22 33 is COLORREF 0x223311, 44 55 66 is 0x556644.
    scene = _scene(chart, "Generated", "Arrow", name + ".opx")
    by_colour = {}
    for points, brush in zip(scene.polygons, scene.polygon_brushes):
        by_colour.setdefault(brush["colour"] & 0xFFFFFF, []).append(points[0])
    (tip,) = by_colour.pop(0)
    assert {c: sorted(p) for c, p in by_colour.items()} == \
        {c: sorted((tip[0] + dx, tip[1] + dy) for dx, dy in s) for c, s in steps.items()}


@pytest.mark.parametrize("left, top, right, bottom, end", [
    (200, 150, 400, 250, 1), (200, 150, 400, 250, 0), (200, 150, 300, 350, 1), (200, 150, 230, 400, 0), (150, 120, 471, 133, 1),
])
def test_an_arrowheads_corners_are_5w_from_the_tip_at_30_degrees(chart, left, top, right, bottom, end):
    import math

    data = read(os.path.join(REPO, "Samples", "Generated", "Draw", "LineDiagonal.opx"))
    t = opx.parse(data)
    for s, _ in t.root.walk():
        if s.is_section and s.id == 0x400E:
            s.children[0].payload[4:20] = struct.pack("<4i", left, top, right, bottom)
    data = mutate.edit(opx.fix_footer(opx.serialize(t)), [f"insert=0x0083:0x0094:0e000000000000000{end}0000000000"])
    scene = Scene.of(chart.open(data, metafile=True))
    (head,) = scene.polygons
    (line,) = [l for l in scene.lines if l[0][0] != l[1][0] and l[0][1] != l[1][1]]  # the one sloped line
    # The line stops short of the head, so it is the tip and the line's other, unheaded end the program passes.
    tip = head[0]
    far = max(line, key=lambda p: (p[0] - tip[0]) ** 2 + (p[1] - tip[1]) ** 2)
    (x1, y1), (x2, y2) = (far, tip) if end else (tip, far)
    w, sign = 2, 1 if end else -1
    spread, angle = math.asin((5 * w // 2) / (5 * w)), math.atan2(y2 - y1, x1 - x2)

    def trunc(v):
        return round(v) if abs(v - round(v)) < 1e-9 else int(v)

    corners = [(tip[0] + sign * trunc(5 * w * math.cos(angle + d)), tip[1] - sign * trunc(5 * w * math.sin(angle + d)))
               for d in (spread, -spread)]
    assert head == [tip] + corners


@pytest.mark.parametrize("border, outer, dx, dy, width, height", [
    (1, 2, -260, 0, 101, 134), (1, 2, 261, 0, 99, 134), (1, 2, -221, 0, 140, 134), (1, 2, -220, 0, 140, 134),
    (1, 2, 0, 300, 140, 100), (0x0A, 1, -300, 0, 141, 134), (0x0D, 6, -260, 0, 140, 134), (0x16, 4, 0, 230, 140, 101),
])
def test_an_anchored_shape_clear_of_its_box_keeps_its_distance_from_the_boxs_edge(chart, border, outer, dx, dy, width, height):
    data = read(os.path.join(REPO, "Samples", "Generated", "Draw", "Rectangle.opx"))
    anchor = struct.pack("<HHHiiii", 22, 0, 1, dx, dy, width, height)[:22].hex()
    scene = Scene.of(chart.open(mutate.edit(data, [f"insert=0x0083:0x0097:{anchor}", f"set=0x0053#1:2:u16={border}"]), metafile=True))
    (l, t, r, b), = scene.boxes
    # The rectangle's border lines are drawn 1 inside its 300 x 150 rectangle.
    left = min(min(p[0] for p in line) for line in scene.lines if line[0][1] == line[1][1] and abs(line[0][0] - line[1][0]) >= 290) - 1
    top = min(line[0][1] for line in scene.lines if line[0][1] == line[1][1] and abs(line[0][0] - line[1][0]) >= 290) - 1
    second = outer - outer // 2
    cx, cy = (l + second + r - outer // 2) // 2, (t + second + b - outer // 2) // 2  # the box's rectangle's centre
    now_w, now_h = r - l + outer, b - t + outer  # the box's size: its outline + its outer width

    def along(centre, offset, size, then, now):
        start = centre + offset - size // 2
        box = centre - then // 2
        if start + size < box:
            return start - int((now - then) / 2)
        if start > box + then:
            return start + int((now - then) / 2)
        return start

    assert (left, top) == (along(cx, dx, 300, width, now_w), along(cy, dy, 150, height, now_h))


@pytest.mark.parametrize("box, style, thickness", [((134, 207, 410, 597), 3, 1), ((134, 207, 410, 597), 4, 1),
                                                   ((220, 140, 600, 383), 3, 2), ((150, 150, 400, 330), 4, 6)])
def test_a_patterned_line_on_a_slope_ends_with_one_line_from_the_pen(chart, box, style, thickness):
    import math

    tree = opx.parse(read(os.path.join(REPO, "Samples", "Generated", "Draw", "LineDiagonal.opx")))
    line = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    line.children[0].payload[4:20] = struct.pack("<4i", *box)
    _insert_after(line, 0x0083, 0x0056, struct.pack("<5HI", 14, style, thickness, 0, 0, 0)[:14])
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    (l, t, r, b), = scene.boxes
    drawn = [line for line, p in zip(scene.lines, scene.line_pens) if p and p["width"] == thickness
             and not all(l <= x <= r and t <= y <= b for x, y in line)]  # not the box's border
    (x1, y1), (x2, y2) = (box[1], box[0]), (box[2], box[3])  # stored top, left, right, bottom; drawn left to right down
    # the line painter (0x42C754): pieces while n - k is beyond the distance, then one line from the pen to n
    length = math.hypot(x2 - x1, y2 - y1)
    ux, uy, n, w = (x2 - x1) / length, (y2 - y1) / length, int(length), thickness
    on, off = (w if style == 3 else 3 * w), 2 * w
    keep = 3 if w < 3 else on
    at, pen, want = 0, (x1, y1), []
    point = lambda a: (x1 + int(a * ux), y1 + int(a * uy))
    while n - keep > at:
        at += on
        want.append((pen, point(at)))
        pen = point(at)
        at += off
        if n - keep < at:
            break
        pen = point(at)
    want.append((pen, point(n)))
    assert drawn == want


@pytest.mark.parametrize("shape, inset", [(1, 11), (2, 16)])
def test_a_shaped_wrapping_box_grows_again_from_its_wrapped_texts_height(chart, shape, inset):
    """docs/rendering/text.md, read from 0x442CA2: wrapped to four 33-high lines (132), e is worked out again from that height,
    floor(132 x k / (1 - 2k)): 11 rounded and 16 octagonal, larger than the 7 and 10 its natural 82-high size gives."""
    from orgharness import trees

    data = trees.build([[], []], texts={2: ["The quick brown fox jumps over", "Title"], 3: ["Sibling of 180ish"]})
    data = mutate.edit(_wrapping(data, {(2, 0)}), [f"set=0x0053#*:4:u16={shape}"])
    scene = Scene.of(chart.open(data, metafile=True))
    assert _shape_inset(shape, 4 * 33) == inset > _shape_inset(shape, 82)
    lines = sorted(t.y for t in scene.texts if t.y > 300 and t.text in ("The quick", "brown fox", "jumps over", "Title"))
    if shape == 1:
        (l, t, r, b, _, _), = [q for q in scene.round_rects if q[1] > 300][:1]
    else:
        q = next(q for q, br in zip(scene.polygons, scene.polygon_brushes) if br["style"] == 0 and min(p[1] for p in q) > 300
                 and min(p[0] for p in q) < 500)
        t, b = min(p[1] for p in q), max(p[1] for p in q) + 1
    # one unit of border, the 8 inset and e above the first line (its top is its baseline less the 25 ascent)
    assert lines[0] - 25 - t == 1 + 8 + inset and len(lines) == 4


@pytest.mark.parametrize("style, boxes", [(3, [[]]), (4, [[]]), (5, [[], []])])
def test_a_lines_reach_when_packing_follows_its_style_not_only_its_pen(chart, style, boxes):
    """docs/rendering/columns.md: beside a neighbour's row, a pairs or fours line reaches x - 1 whatever its pen, so the layout
    doesn't change with the pen; a text list's line follows the column's rule, x + 1 - floor(w/2), so it does."""
    from orgharness import trees

    def layout(w):
        tree, styles = ([boxes, [[], [], []]], {1: 0, 2: style, 3: 0}) if style != 5 else ([[[], [], []], boxes], {1: 0, 2: 0, 3: 5})
        data = trees.build(tree, styles=styles, texts={k: [f"Box {k}"] for k in range(1, 20)})
        return sorted(Scene.of(chart.open(mutate.edit(data, [f"set=0x0056#*:4:u16={w}"]), metafile=True)).boxes)

    same = [layout(w) == layout(2) for w in (1, 4, 8)]
    assert same == ([True] * 3 if style != 5 else [False] * 3)


@pytest.mark.parametrize("thickness, pen", [(0, 1), (1, 1), (3, 2), (5, 4), (12, 12), (13, 12), (14, 12)])
def test_a_drawn_lines_pen_is_its_thickness_rounded_down_to_even(chart, thickness, pen):
    """docs/rendering/shapes.md: a drawn line's (and a connector's) pen is even, between 1 and 12; group lines keep theirs."""
    tree = opx.parse(read(LINE))
    line = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    _insert_after(line, 0x0083, 0x0056, struct.pack("<5HI", 14, 1, thickness, 0, 0, 0)[:14])
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    assert {p["width"] for l, p in zip(scene.lines, scene.line_pens) if p and l[0][1] == l[1][1] and l[0][1] > 250} == {pen}


@pytest.mark.parametrize("pen", [1, 2, 4, 12])
def test_a_line_with_an_arrowhead_is_kept_its_heads_room_inside_the_page(chart, pen):
    """docs/rendering/shapes.md: a line with an arrowhead stored at the top of the page is kept 6 + floor(2.5 x pen) + 1 inside."""
    tree = opx.parse(read(LINE))
    line = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    top, left, right, bottom = struct.unpack_from("<4i", line.children[0].payload, 4)
    line.children[0].payload[4:20] = struct.pack("<4i", 2, left, right, 2 + bottom - top)
    _insert_after(line, 0x0083, 0x0094, struct.pack("<7H", 14, 0, 0, 0, 1, 0, 0))
    _insert_after(line, 0x0083, 0x0056, struct.pack("<5HI", 14, 1, pen, 0, 0, 0)[:14])
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    ys = {l[0][1] for l, p in zip(scene.lines, scene.line_pens) if p and p["width"] == pen and l[0][1] == l[1][1]
          and abs(l[0][0] - l[1][0]) > 200}
    assert ys == {6 + int(2.5 * pen) + 1 + pen // 2}


@pytest.mark.parametrize("kind, v, h, dx, dy", [(0, 0, 0, 0, 0), (2, 4, -4, 4, 0), (2, -4, -4, 4, 4), (5, 3, 3, 3, 3),
                                                 (1, -6, 3, 0, 6), (3, 4, 4, 0, 0), (4, 4, 4, 4, 0)])
def test_a_text_box_is_kept_on_the_page_with_its_shadows_room(chart, kind, v, h, dx, dy):
    """docs/rendering/shapes.md: a text box stored at the top left corner is kept in by the room its shadow reserves (docs/rendering/reach.md)."""
    tree = opx.parse(read(os.path.join(REPO, "Samples", "TextBox", "Shadow", "ShadowBottomLeftBevel.opx")))
    shape = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    top, left, right, bottom = struct.unpack_from("<4i", shape.children[0].payload, 4)
    shape.children[0].payload[4:20] = struct.pack("<4i", 2, 2, 2 + right - left, 2 + bottom - top)
    for ch in shape.children:
        if ch.id == 0x0092:
            ch.payload[2:8] = struct.pack("<Hhh", kind, v, h)
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    (x, y), = [(t.x, t.y) for t in scene.texts if t.text == "Text"]
    assert (x, y) == (12 + dx, 37 + dy)  # 12, 37 with no shadow: the rectangle at 8 (docs/rendering/shapes.md, 🟡)


def test_a_shape_stored_above_the_page_is_read_as_far_below_it(chart):
    """docs/rendering/shapes.md: the stored edges are unsigned, so a top of -50 puts the line at the bottom of the page."""
    tree = opx.parse(read(LINE))
    line = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    top, left, right, bottom = struct.unpack_from("<4i", line.children[0].payload, 4)
    line.children[0].payload[4:20] = struct.pack("<4i", -50, left, right, -50 + bottom - top)
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    ys = [l[0][1] for l in scene.lines if l[0][1] == l[1][1] and abs(l[0][0] - l[1][0]) > 200]
    assert ys and min(ys) > 1000


@pytest.mark.parametrize("border, outer", [(10, 1), (12, 4), (13, 6), (14, 8)])
def test_a_text_box_is_kept_on_the_page_with_its_whole_border(chart, border, outer):
    """docs/rendering/shapes.md: a text box at the top left corner keeps its whole border pen 6 inside: its outline's top-left at
    6 + floor(o/2), its rectangle at 6 + o."""
    tree = opx.parse(read(os.path.join(REPO, "Samples", "Layout", "Text.opx")))
    shape = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    top, left, right, bottom = struct.unpack_from("<4i", shape.children[0].payload, 4)
    shape.children[0].payload[4:20] = struct.pack("<4i", 2, 2, 2 + right - left, 2 + bottom - top)
    for ch in shape.children:
        if ch.id == 0x0053:
            ch.payload[2:4] = struct.pack("<H", border)
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    corners = [p for line, pen in zip(scene.lines, scene.line_pens) if pen and pen["width"] == outer for p in line]
    assert (min(p[0] for p in corners), min(p[1] for p in corners)) == (6 + outer // 2,) * 2


@pytest.mark.parametrize("kind, edges, drawn", [(0, 0, False), (1, None, True), (2, None, True), (2, 0, True), (0, None, True)])
def test_a_text_box_without_a_border_gets_one_with_a_shadow(chart, kind, edges, drawn):
    """docs/rendering/shapes.md: border style 0 draws no border, unless the text box has a shadow record or the border record's
    summary of one (offset 6), when it gets a 2-wide border."""
    tree = opx.parse(read(os.path.join(REPO, "Samples", "TextBox", "Shadow", "ShadowBottomLeftBevel.opx")))
    shape = next(s for s, path in _sections(tree) if path[-1] == 0x400E)
    for ch in shape.children:
        if ch.id == 0x0053:
            ch.payload[2:4] = struct.pack("<H", 0)
            if edges is not None:
                ch.payload[6:8] = struct.pack("<H", edges)
        if ch.id == 0x0092:
            ch.payload[2:8] = struct.pack("<Hhh", kind, 4, 4)
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    box = [line for line in scene.lines if line[0][0] > 800 and line[1][0] > 800]  # the text box is right of the chart
    assert bool(box) == drawn


@pytest.mark.parametrize("group, gap", [
    ([[], []], 46),             # no groups below: the undrawn second line counts
    ([[[]], []], 24),           # groups below: packed by the needs, which stop at the boxes
    ([[], [], []], 46),         # three boxes: the second line counts
    ([[], [], [[]]], 24),       # three with groups below: the second line only counts towards the reach
])
def test_a_small_fours_group_beside_a_row(chart, group, gap):
    """docs/rendering/columns.md: the gap from a fours group's last box to the first box of a row beside it."""
    from orgharness import trees

    data = trees.build([group, [[], [], []]], styles={1: 0, 2: 4, 3: 0}, texts={k: [f"Box {k}"] for k in range(1, 20)})
    boxes = sorted(b for b in Scene.of(chart.open(data, metafile=True)).boxes if b[1] == 280)
    last = boxes[len(group) - 1]
    assert boxes[len(group)][0] - last[2] == gap


def test_a_shaped_box_wraps_within_its_natural_insets_and_starts_a_wide_line_at_its_inset(chart):
    """docs/rendering/text.md: a rounded box grown again to e = 8 (from 6) wraps its text within the insets its natural size
    gave, so "a b c d e" fits on a line, and that line, wider than the space the grown insets leave, starts at the
    inset rather than being centred."""
    from orgharness import trees

    data = trees.build([[], []], texts={1: ["a b c d e f", "Boss"], 2: ["Kid"], 3: ["Other kid"]})
    data = mutate.edit(_wrapping(data, {(1, 0)}), ["set=0x0053#*:4:u16=1"])
    scene = Scene.of(chart.open(data, metafile=True))
    (l, t, r, b, _, _), = [q for q in scene.round_rects if q[1] < 100]
    first = next(x for x in scene.texts if x.text == "a b c d e")
    assert first.x == l + 1 + 8 + 8
    assert any(x.text == "f" for x in scene.texts)


@pytest.mark.parametrize("path, top, drawn", [
    ("Generated/Draw/Rectangle.opx", -1, (7, 1577)),     # partly above: stretched the page's height (the border inside)
    ("Generated/Draw/Rectangle.opx", -151, (1429, 1577)),  # wholly above: at the bottom
    ("Layout/Text.opx", -40, (35, 35)),                  # a text box partly above: moved down
    ("Layout/Text.opx", -43, None),                      # sized wholly above: not drawn
])
def test_a_shape_stored_above_the_page(chart, path, top, drawn):
    """docs/rendering/shapes.md: stored edges below 0."""
    tree = opx.parse(read(os.path.join(REPO, "Samples", path)))
    shape = next(s for s, p in _sections(tree) if p[-1] == 0x400E)
    t, left, right, bottom = struct.unpack_from("<4i", shape.children[0].payload, 4)
    shape.children[0].payload[4:20] = struct.pack("<4i", top, 300, 300 + right - left, top + bottom - t)
    scene = Scene.of(chart.open(opx.serialize(tree), metafile=True))
    if path.endswith("Text.opx"):
        ys = [x.y for x in scene.texts if x.text == "Text"]
        assert (ys[0], ys[0]) == drawn if drawn else ys == []
    else:
        ys = [p[1] for line in scene.lines if line[0][0] == line[1][0] == 301 for p in line]  # the rectangle's left edge
        assert (min(ys), max(ys)) == drawn


def test_a_pairs_groups_last_box_keeps_its_own_push(chart):
    """docs/rendering/columns.md (dbl_a): pairs of four with pairs of four below the first, pairs of two below the third and a row
    of two below the fourth: the fourth box stands one unit right of the second, and its branch stops at the side."""
    from orgharness import trees

    p4, p2, r2 = [[], [], [], []], [[], []], [[], []]
    data = trees.build([[p4, [], p2, r2]], styles={1: 0, 2: 3, 3: 3, 5: 3, 6: 0}, texts={k: [f"B{k}"] for k in range(1, 20)})
    scene = Scene.of(chart.open(data, metafile=True))
    right = sorted((b for b in scene.boxes if b[0] > 650 and b[1] in (280, 511)), key=lambda b: b[1])
    second, fourth = right
    assert fourth[0] - second[0] == 1
    y = (fourth[1] + fourth[3]) // 2
    assert any(max(l[0][0], l[1][0]) == second[0] and l[0][1] == l[1][1] == y for l in scene.lines)


def test_a_boxs_insets_come_from_the_master_template(chart):
    """docs/rendering/box-size.md: with every template's margins set to 4 before the program opens the chart, it keeps the box's
    own template (3) at 8 when it saves, but lays the box out with the master's (id 0) insets of 4."""
    from orgharness import trees

    data = trees.build([[]], texts={1: ["Name", "Title"], 2: ["Name", "Title"]})
    data = mutate.edit(data, [f"set=0x0023#*:{o}:u16=4" for o in (2, 4, 6, 8)])
    scene = Scene.of(chart.open(data, metafile=True))
    top = min(scene.boxes, key=lambda b: b[1])
    name = next(t for t in scene.texts if t.text == "Name" and t.y < top[3])
    assert name.y - 25 - top[1] == 1 + 4  # one unit of border, then the top inset of 4, then the ascent


@pytest.mark.parametrize("margin, anchor, stems", [(0, 500, [500]), (200, 500, [500]), (0, 900, None)])
def test_an_uncentred_charts_stem_is_at_the_anchor_x(chart, margin, anchor, stems):
    """docs/rendering/page.md: with centre horizontally clear, the top boxes' stem is at the anchor x (margins not added);
    a chart that would reach past the right margin is kept one inside it."""
    from orgharness import trees

    data = trees.build([[], []], texts={1: ["Boss"], 2: ["A"], 3: ["B"]})
    data = mutate.edit(data, ["set=0x0022#0:10:u16=0", f"set=0x0022#0:12:u32={margin}", f"set=0x0022#0:36:u32={anchor}"])
    scene = Scene.of(chart.open(data, metafile=True))
    top = min(scene.boxes, key=lambda b: b[1])
    if stems:
        assert [(top[0] + top[2]) // 2] == stems
    else:
        assert max(b[2] for b in scene.boxes) <= 1224 - 1


def test_an_empty_box_joins_the_sharing_across_trees(chart):
    """docs/rendering/box-size.md: in Co6 (which has a level below its top boxes) with its widest top box emptied, all three top
    boxes take the empty box's stored width (180, outline 182)."""
    tree = opx.parse(read(os.path.join(REPO, "Samples", "Connectors", "Co6.opx")))
    groups = next(sec for sec, _ in tree.root.walk() if sec.is_section and sec.id == 0x4006)
    top = next(sec for sec in groups.children if sec.is_section and sec.id == 0x4007)
    last = [sec for sec in top.children if sec.is_section and sec.id == 0x4008][2]
    for field in (ch for ch in last.children if ch.id == 0x0060):
        field.payload = bytearray(b"\0")
    scene = Scene.of(chart.open(opx.fix_footer(opx.serialize(tree)), metafile=True))
    assert [b[2] - b[0] for b in sorted(b for b in scene.boxes if b[1] < 200)] == [182, 182, 182]


def test_a_top_level_lines_reach_follows_its_pen(chart):
    """docs/rendering/columns.md: a top-level column's line reaches x + 1 - floor(w/2) on its left, so the centred chart moves
    one unit left with a hairline and one right with an 8-wide pen."""
    data = read(os.path.join(REPO, "Samples", "Generated", "Style", "Style23.opx"))

    def left(w):
        scene = Scene.of(chart.open(mutate.edit(data, [f"set=0x0056#*:4:u16={w}"]), metafile=True))
        return min(b[0] for b in scene.boxes)

    base = left(2)
    assert (left(1) - base, left(4) - base, left(8) - base) == (-1, 0, 1)


@pytest.mark.parametrize("name, texts", [
    ("TwoFieldsOnALine", {"Name": 536, "Title": 623}),     # shares of 75 (Name), 1 apart: Title centred in the second
    ("FieldsSpread", {"A": 515, "Bee": 673}),              # the box is wider: the shares fill its text width
])
def test_several_fields_on_a_line_take_equal_shares(chart, name, texts):
    """docs/rendering/text.md: a template line of several fields splits the text width into equal shares, 1 apart."""
    scene = _scene(chart, "Generated", "Text", f"{name}.opx")
    assert {t.text: t.x for t in scene.texts if t.text in texts} == texts


def _stored_shape(data):
    shape = next(item for item, _ in opx.parse(data).root.walk() if item.id == 0x0083)
    return struct.unpack("<4i", bytes(shape.payload[4:20]))


@pytest.mark.parametrize("edges, saved", [
    ((300, 190, 490, 303), (300, 190, 490, 310)),   # 3 tall: made 10 tall, from its top
    ((300, 190, 194, 450), (300, 190, 200, 450)),   # 4 wide: made 10 wide, from its left
    ((300, 190, 200, 310), (300, 190, 200, 310)),   # 10 each way is kept
])
def test_a_thin_diagonal_line_is_made_10_each_way(chart, edges, saved):
    """docs/format/records/0x0083-shape.md: the loader (0x44803B) widens a diagonal line under 10 either way to 10, from its top left."""
    data = read(os.path.join(REPO, "Samples", "Generated", "Draw", "LineDiagonal.opx"))
    verdict = chart.open(mutate.edit(data, [f"set=0x0083#0:{4 + 4 * i}:i32={v}" for i, v in enumerate(edges)]), save=True)
    assert _stored_shape(verdict.saved) == saved


@pytest.mark.parametrize("name, edges", [
    ("LineDiagonal", (300, 190, 199, 309)),   # under 10 both ways
    ("LineStraight", (299, 190, 199, 301)),   # a horizontal line under 10 wide
    ("Rectangle", (300, 190, 490, 309)),      # a rectangle under 10 tall
    ("Rectangle", (300, 190, 199, 450)),      # or wide
])
def test_a_shape_under_10_is_refused(chart, name, edges):
    """docs/format/records/0x0083-shape.md: the loader (0x44803B) can't keep these, and the file doesn't open."""
    data = read(os.path.join(REPO, "Samples", "Generated", "Draw", f"{name}.opx"))
    assert not chart.open(mutate.edit(data, [f"set=0x0083#0:{4 + 4 * i}:i32={v}" for i, v in enumerate(edges)])).accepted


def test_a_horizontal_line_10_wide_is_kept(chart):
    data = read(os.path.join(REPO, "Samples", "Generated", "Draw", "LineStraight.opx"))
    edges = (299, 190, 200, 301)
    assert _stored_shape(chart.open(mutate.edit(data, [f"set=0x0083#0:{4 + 4 * i}:i32={v}" for i, v in enumerate(edges)]),
                                    save=True).saved) == edges


@pytest.mark.parametrize("name, widths, lines", [
    ("WrapOctagonRoot", [85], ["The", "quick", "brown", "fox", "jumps", "over", "Boss"]),
    ("WrapRoundedRoot", [63, 111], ["a b c d e", "f", "Boss"]),
])
def test_a_shaped_wrapping_box_wraps_at_the_width_its_level_had(name, widths, lines):
    """docs/rendering/text.md: the measure (0x440DAD) wraps a shaped box in its second pass at the width the level table
    (0x44050A) gives its level less its insets; measured again, a box that set its level's width itself gets its own
    width before widening back. The text is drawn as last wrapped. The octagonal root sets its level's width, so it
    wraps at its own text width both times (85: sent once); the rounded root wraps at its own (63), then at the width
    its children set (139 less 28)."""
    chart = OrgChart()
    sent = []
    # The wrap width is the low word of the lParam of message 0x472, pushed just before it.
    chart.emu.watch(0x441C27, lambda e: sent.append(struct.unpack("<I", e.read(e.reg("esp") + 4, 4))[0] & 0xFFFF))
    scene = Scene.of(chart.open(read(os.path.join(REPO, "Samples", "Generated", "Text", f"{name}.opx")), metafile=True))
    assert sent == widths
    root = min(scene.texts, key=lambda t: t.y).y  # the title
    assert [t.text for t in sorted(scene.texts, key=lambda t: t.y) if t.y > root and t.text not in ("Kid", "Other kid")] == lines


def test_a_box_measures_its_text_at_least_18_wide(chart):
    """docs/rendering/box-size.md: the measure gives a box's text at least 18 (0x4428CF) before its shape's corners are worked out:
    an octagonal box holding only an x is 34 wide before growing, so grows by 4 a side (not the 3 its own 14 gives)."""
    scene = _scene(chart, "Generated", "Shape", "OctagonNarrowText.opx")
    xs = [x for poly in scene.polygons for x, _ in poly]
    assert max(xs) - min(xs) == 44


@pytest.mark.parametrize("text", ["x", "i"])
@pytest.mark.parametrize("shares, width", [((1, 1), 36), ((1, 0), 36), ((0, 1), 36), ((0, 0), 182)])
def test_a_sharing_box_measures_its_text_at_least_18_wide(chart, text, shares, width):
    """docs/format/records/0x0054-box-layout.md: with either sizing flag (0x0051 offsets 10 and 12) set, a box's text counts as at least
    18 wide (0x4428CF), so a box holding a short word has an outline of 18 + 16 + 2; with both clear the stored width
    (180) holds."""
    data = mutate.edit(trees.build([], texts={1: [text]}), [f"set=0x0051#0:10:u16={shares[0]}", f"set=0x0051#0:12:u16={shares[1]}"])
    box = Scene.of(chart.open(data, metafile=True)).boxes[0]
    assert box[2] - box[0] == width


@pytest.mark.parametrize("fmt, shown", [(2, "Ludwig van Beethoven"), (4, "L. van Beethoven"), (7, "van Beethoven"),
                                        (15, "van Beethoven, Ludwig")])
def test_a_name_fields_companion_holds_the_formatted_name(fmt, shown):
    """docs/format/name-formats.md: the measure lays the name formatter's output out into the Name field's companion slot (4 here,
    the first spare one), and the field's own slot (0) keeps the name as typed. The slot's laid-out text is a structure
    whose offset 24 is the text's length."""
    chart = OrgChart()
    lengths = {}

    def store(e):
        esp = e.reg("esp")
        ret, _, slot, text = struct.unpack("<IIII", e.read(esp, 16))
        if ret in (0x441A60, 0x441B23):  # the measure's stores of a field's own text, and of the formatter's output
            lengths[slot] = struct.unpack("<I", e.read(text + 24, 4))[0]

    chart.emu.watch(0x4D9D6A, store)
    assert chart.open(_named("Ludwig van Beethoven", fmt)).accepted
    assert (lengths[0], lengths[4]) == (len("Ludwig van Beethoven"), len(shown))


def _column(chart, style, border=None, tree=([], [], [])):
    """A root over a group of the given style, every box's border optionally set; returns the scene, the root's
    outline and the group's boxes' outlines, top down."""
    edits = [f"set=0x0042#1:12:u16={style}"] + ([f"set=0x0053#*:2:u16={border}"] if border is not None else [])
    data = mutate.edit(trees.build(list(tree), texts={1: ["Root"], 2: ["A"], 3: ["Bee"], 4: ["C"]}), edits)
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    rows = sorted(scene.boxes, key=lambda b: (b[1], b[0]))
    return scene, rows[0], rows[1:]


def _branch(scene, box):
    """The horizontal branch to a column's box at its middle: its length, and the x of its end away from the box."""
    y = (box[1] + box[3]) // 2
    for a, b in scene.horizontal():
        if a[1] == y:
            for end, other in ((a, b), (b, a)):
                if end[0] in (box[0], box[2]) and not box[0] < other[0] < box[2]:
                    return abs(other[0] - end[0]), other[0]
    raise AssertionError(f"no branch to {box}")


def _column_line(scene, root, boxes):
    """The x of the vertical line beside a column's boxes: where the branches to them end."""
    (x,) = {_branch(scene, b)[1] for b in boxes}
    return x


@pytest.mark.parametrize("border", [None, 1, 22, 51])
def test_style_16_mirrors_style_2(chart, border):
    """docs/rendering/columns.md#the-org-plus-columns: style 16's line is as far in from the parent's right as style
    2's is from its left, and its boxes' right edges stand the near gap left of it."""
    scene2, root2, boxes2 = _column(chart, 2, border)
    scene16, root16, boxes16 = _column(chart, 16, border)
    line2, line16 = _column_line(scene2, root2, boxes2), _column_line(scene16, root16, boxes16)
    assert root16[2] - line16 == line2 - root2[0]
    assert {line16 - b[2] for b in boxes16} == {b[0] - line2 for b in boxes2}


def test_style_16_under_a_borderless_box_keeps_style_2s_line(chart):
    """docs/rendering/columns.md#the-org-plus-columns: without a border, the line of style 16 isn't mirrored: it comes
    down where style 2's does, the parent's left + ⌊width ÷ 8⌋, and the boxes hang left of it."""
    scene, root, boxes = _column(chart, 16, border=0)
    line = _column_line(scene, root, boxes)
    assert line == root[0] + (root[2] - root[0]) // 8
    assert {line - b[2] for b in boxes} == {22}


@pytest.mark.parametrize("style", [12, 22])
def test_styles_12_and_22_hang_the_line_from_under_the_parents_centre(chart, style):
    """docs/rendering/columns.md#the-org-plus-columns: a stem from the parent's centre down to the height of a row's
    joining line, a horizontal to the column's line, and the boxes lined up with the parent: their left edges with
    its left (12), or their right edges with its right (22; one left of it when the parent's rectangle is an odd
    width)."""
    scene, root, boxes = _column(chart, style)
    joining = root[3] + 23  # where a row's joining line would be: offset 10 (22) + half the outline below the parent
    line = _column_line(scene, root, boxes)
    stem = (root[0] + root[2]) // 2
    assert ((stem, root[3]), (stem, joining)) in scene.lines
    assert any({a, b} == {(stem, joining), (line, joining)} for a, b in scene.lines)
    if style == 12:
        assert {b[0] for b in boxes} == {root[0]} and {b[0] - line for b in boxes} == {23}
    else:
        odd = (root[2] - root[0] - 2) % 2  # the parent's rectangle is its outline less the border's unit each side
        assert {b[2] for b in boxes} == {root[2] - odd} and {line - b[2] for b in boxes} == {23}


def test_a_mirrored_column_stands_nearer_only_with_one_box(chart):
    """docs/rendering/columns.md#the-org-plus-columns: a column of style 2 whose boxes all but the last have a column
    of their own style below stands half a pen nearer its line (22, not 23); one of style 16 doesn't."""
    for style, gap in ((2, 22), (16, 23)):
        edits = [f"set=0x0042#1:12:u16={style}", f"set=0x0042#2:12:u16={style}"]
        verdict = chart.open(mutate.edit(trees.build([[[]], []]), edits), metafile=True)
        rows = sorted(Scene.of(verdict).boxes, key=lambda b: (b[1], b[0]))
        assert _branch(Scene.of(verdict), rows[3])[0] == gap  # root, its first child, that one's child, the second


@pytest.mark.parametrize("shape", [1, 2])
@pytest.mark.parametrize("lines", [["N", "a", "b", "c", "d"], ["A much longer name"]])
def test_style_16_leaves_a_shaped_parent_by_the_smaller_of_its_two_offsets(chart, shape, lines):
    """docs/rendering/columns.md#style-16: under a rounded or octagonal parent, style 16's line is in from the right of
    the parent's outline grown by half its outer width (rounded up) by the width ÷ 8 when the corner is at least that,
    and otherwise by the corner + 3: the other way round from style 2."""
    data = mutate.edit(trees.build([[[], []]], styles={2: 16}, texts={1: ["R"], 2: lines, 3: ["Q"], 4: ["Quentin"]}),
                       ["set=0x0053#*:2:u16=1", f"set=0x0053#*:4:u16={shape}"])
    scene = Scene.of(chart.open(data, metafile=True))
    if shape == 1:
        l, t, r, b, _, _ = sorted(scene.round_rects, key=lambda q: q[1])[1]
        r, b = r - 1, b - 1
    else:
        quads = sorted((q for q, br in zip(scene.polygons, scene.polygon_brushes) if br["style"] == 0), key=lambda q: q[0][1])
        q = quads[1]
        l, t, r, b = min(p[0] for p in q), min(p[1] for p in q), max(p[0] for p in q), max(p[1] for p in q)
    width, height = r - l + 2, b - t + 2  # the border's outer width is 1: grown by 1 each side
    corner = _corner(width, height, 0.25 if shape == 1 else 0.2)
    x = l - 1 + width - (width // 8 if corner >= width // 8 else corner + 3)
    assert any(a[0] == bb[0] == x and min(a[1], bb[1]) in (b, b + 1, b + 2) for a, bb in scene.lines)


# docs/rendering/page.md#centred: the program centres the chart on its outline, which pagination reads at 0x4D2F8C


def _page_outline(data):
    """The chart's outline on the page, (left, right), as pagination centres it, and the printed scene. The hook
    stays on the emulator, so each call has a program of its own."""
    chart, seen = OrgChart(), []

    def hook(emu):
        obj, = struct.unpack("<I", emu.read(emu.reg("ebp") - 0x64, 4))
        o = struct.unpack("<16i", emu.read(obj, 64))  # the width at +0, the origin's page x at +0x20, its offset at +0x28
        seen.append((o[8] - o[10], o[8] - o[10] + o[0]))

    chart.emu.watch(0x4D2FAE, hook)
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted and seen
    return seen[0], Scene.of(verdict)


@pytest.mark.parametrize("border, outer", [(0, 0), (0x01, 2), (0x0A, 1), (0x0C, 4), (0x0E, 8), (0x16, 4), (0x1F, 2)])
def test_a_boxs_outline_is_its_outer_lines_outer_edges(border, outer):
    """docs/rendering/page.md#centred: a single box's outline, which the chart is centred on, runs to the outer edges
    of its border's outer line, ⌊o/2⌋ left of the line's centre and o − ⌊o/2⌋ right of it."""
    (left, right), scene = _page_outline(mutate.edit(trees.build([], texts={1: ["Bo"]}), [f"set=0x0053#*:2:u16={border}"]))
    (box,) = scene.boxes
    assert (left, right) == (box[0] - outer // 2, box[2] + outer - outer // 2)


def _chain(styles, pen):
    tree = []
    for _ in range(len(styles) - 1):
        tree = [tree]
    texts = {i: ["Frances Long-Name" if i % 2 else "Bo", "VP"] for i in range(1, len(styles) + 2)}
    return mutate.edit(trees.build(tree, texts=texts),
                       [f"set=0x0042#{k}:12:u16={s}" for k, s in enumerate(styles)] + [f"set=0x0056#*:4:u16={pen}"])


@pytest.mark.parametrize("pen", [1, 2, 4, 6, 8])
def test_a_top_level_mirrored_line_reaches_half_its_pen_further(pen):
    """docs/rendering/columns.md#how-far-a-line-reaches: a top-level box hung left of its line (style 16) over a
    column: the outline reaches 23 + ⌊w/2⌋ right of the box, as the line's reach of x − 1 + 2⌊w/2⌋ gives."""
    (left, right), scene = _page_outline(_chain([16, 2], pen))
    top = min(scene.boxes, key=lambda b: b[1])
    assert right - top[2] == 23 + pen // 2


@pytest.mark.parametrize("pen", [1, 3, 4, 6, 8])
def test_a_hung_columns_overhang_is_kept_the_gap_and_half_its_pen_beyond_it(pen):
    """docs/rendering/columns.md#overhang: a style 12 column hung under a style 2 column's box: what its boxes reach
    left of the line above is kept clear left of their own line too, offset 14 + ⌊w/2⌋ beyond the outline, so the
    chart's outline reaches 22 + 3⌊w/2⌋ left of the hung line."""
    (left, right), scene = _page_outline(_chain([2, 12], pen))
    lower = max(scene.boxes, key=lambda b: b[1])
    top = min(b[1] for b in scene.boxes)
    (line,) = {a[0] for a, b in scene.lines if a[0] == b[0] < lower[0] and min(a[1], b[1]) > top}
    assert line - left == 22 + 3 * (pen // 2)


@pytest.mark.parametrize("style", [12, 22])
@pytest.mark.parametrize("border, pen", [(0, 2), (0x01, 1), (0x01, 2), (0x0A, 2), (0x0C, 2), (0x0E, 2), (0, 8)])
def test_a_hung_line_clears_a_hung_group_below_by_the_gap_whatever_the_border(chart, style, border, pen):
    """docs/rendering/columns.md#styles-12-and-22: a hung line over boxes with hung groups of their own stands offset
    14 + ⌊w/2⌋ beyond those groups' lines, whatever the boxes' borders, though their near gap grows with the border."""
    data = mutate.edit(trees.build([[[], []], [[], []], [], []], texts={i: [f"Box {i}", "T"] for i in range(1, 10)}),
                       [f"set=0x0042#*:12:u16={style}", f"set=0x0053#*:2:u16={border}", f"set=0x0056#*:4:u16={pen}"])
    scene = Scene.of(chart.open(data, metafile=True))
    top = min(b[1] for b in scene.boxes)
    boxes = [b for b in scene.boxes if b[1] > top]
    edge = min(b[0] for b in boxes) if style == 12 else max(b[2] for b in boxes)
    lines = sorted({a[0] for a, b in scene.lines if a[0] == b[0] and abs(a[1] - b[1]) > 50
                    and (a[0] < edge - 4 if style == 12 else a[0] > edge + 4)}, reverse=style == 12)
    inner, outer = lines[:2]
    assert abs(inner - outer) == 22 + pen // 2


# docs/rendering/columns.md#trunks-styles-8-and-15: styles 8 and 15 hang their rows from joining lines across a trunk


def _trunk_scene(chart, style, tree, border=None):
    edits = [f"set=0x0042#*:12:u16={style}"] + ([f"set=0x0053#*:2:u16={border}"] if border is not None else [])
    data = mutate.edit(trees.build(tree, texts={i: [f"Box {i}", "T"] for i in range(1, 12)}), edits)
    scene = Scene.of(chart.open(data, metafile=True))
    rows = sorted(scene.boxes, key=lambda b: (b[1], b[0]))
    return scene, rows[0], rows[1:]


@pytest.mark.parametrize("style, per_row", [(15, 2), (8, 4)])
def test_a_trunk_has_its_boxes_the_near_gap_either_side(chart, style, per_row):
    """docs/rendering/columns.md#trunks-styles-8-and-15: the trunk comes down from the parent's centre; the boxes nearest it stand the
    near gap (23) either side, the others of a half 24 further out, as in a row; each row's joining line crosses the
    trunk."""
    scene, root, boxes = _trunk_scene(chart, style, [[], [], [], [], []])
    trunk = (root[0] + root[2]) // 2
    first = [b for b in boxes if b[1] == boxes[0][1]]
    left, right = [b for b in first if b[2] < trunk], [b for b in first if b[0] > trunk]
    assert len(left) == len(right) == per_row // 2
    assert trunk - left[-1][2] == 23 and right[0][0] - trunk == 23
    if per_row == 4:
        assert left[1][0] - left[0][2] == 24 and right[1][0] - right[0][2] == 24
    line = first[0][1] - 23
    assert any(a[1] == b[1] == line and min(a[0], b[0]) <= trunk <= max(a[0], b[0]) for a, b in scene.lines)


@pytest.mark.parametrize("style", [8, 15])
def test_a_trunks_lone_box_goes_left_of_it(chart, style):
    """docs/rendering/columns.md#trunks-styles-8-and-15: with one box, or two in style 8, every box is left of the trunk, the nearest
    the near gap from it."""
    for tree in ([[]], [[], []]) if style == 8 else ([[]],):
        scene, root, boxes = _trunk_scene(chart, style, tree)
        trunk = (root[0] + root[2]) // 2
        assert max(b[2] for b in boxes) == trunk - 23


@pytest.mark.parametrize("border, outer", [(None, 2), (0, 0), (0x0C, 4)])
def test_a_trunks_later_rows_hang_the_vertical_gap_and_half_the_border_lower(chart, border, outer):
    """docs/rendering/columns.md#trunks-styles-8-and-15: each later row's joining line is offset 16 (14) + ⌊o/2⌋ below the rectangles
    of the row above, and its boxes hang as far below it as the first row's below theirs."""
    scene, root, boxes = _trunk_scene(chart, 15, [[], [], []], border)
    rows = sorted({b[1] for b in boxes})
    horizontals = {a[1] for a, b in scene.lines if a[1] == b[1]}
    first = max(y for y in horizontals if y < rows[0])  # the first row's joining line
    line = max(b[3] for b in boxes if b[1] == rows[0]) + 14 + outer // 2
    assert line in horizontals
    assert rows[1] - line == rows[0] - first


# docs/rendering/lists-and-stacks.md: text lists, and style 18, the mirrored one


def test_style_18_hangs_a_text_list_left_of_its_line(chart):
    """docs/rendering/lists-and-stacks.md#style-18: the line under a text-list parent is where style 5's is, its text's
    left + ⌈its width ÷ 8⌉, and the branches run 23 left of it to the items' right."""
    for style in (5, 18):
        data = mutate.edit(trees.build([[], [], []], texts={i: [f"Box {i}", "T"] for i in range(1, 5)}), [f"set=0x0042#*:12:u16={style}"])
        scene = Scene.of(chart.open(data, metafile=True))
        verticals = {a[0] for a, b in scene.lines if a[0] == b[0]}
        branches = [(a, b) for a, b in scene.lines if a[1] == b[1]]
        (line,) = verticals
        assert all(abs(a[0] - b[0]) == 23 for a, b in branches)
        ends = {min(a[0], b[0]) if style == 18 else max(a[0], b[0]) for a, b in branches}
        assert all((x < line) == (style == 18) for x in ends)


@pytest.mark.parametrize("border", [0, 0x0A, 0x0C])
def test_a_text_lists_text_stands_where_the_default_border_puts_it(chart, border):
    """docs/rendering/lists-and-stacks.md: a text list's boxes are placed as if they had the default border, whatever
    theirs; only their lines' ends follow their own border."""
    def texts(edits):
        data = mutate.edit(trees.build([[], [], []], texts={i: [f"Box {i}", "T"] for i in range(1, 5)}), ["set=0x0042#*:12:u16=5"] + edits)
        return sorted((t.text, t.x, t.y) for t in Scene.of(chart.open(data, metafile=True)).texts if t.text.startswith("Box"))
    assert texts([f"set=0x0053#*:2:u16={border}"]) == texts([])


# docs/rendering/rows.md#staggered-rows: style 1, every second box a level lower

def _staggered(chart, tree, edits=(), texts=None):
    texts = texts or {i: [f"Box {i}", "T"] for i in range(1, 12)}
    data = mutate.edit(trees.build(tree, texts=texts), ["set=0x0042#*:12:u16=1", *edits])
    return data, Scene.of(chart.open(data, metafile=True))


def _drop(scene, box):
    """The x of the vertical line that comes down onto a box's top from above it."""
    return next(a[0] for a, b in scene.lines
                if a[0] == b[0] and box[0] < a[0] < box[2] and max(a[1], b[1]) == box[1] and min(a[1], b[1]) < box[1])


@pytest.mark.parametrize("border, outer", [(None, 2), (0, 0), (0x0A, 1), (0x0C, 4), (0x16, 4)])
def test_a_staggered_rows_lower_boxes_hang_the_vertical_gap_and_the_border_lower(chart, border, outer):
    """docs/rendering/rows.md#staggered-rows: the second, fourth… boxes hang offset 16 (14) + o below the upper boxes'
    rectangles, and each lower box's drop stands the near gap from the upper boxes either side: 22 + ⌈o/2⌉ right of
    the one on its left, 22 + ⌊o/2⌋ left of the one on its right."""
    _, scene = _staggered(chart, [[], [], [], [], []], [f"set=0x0053#*:2:u16={border}"] if border is not None else [])
    boxes = sorted(scene.boxes, key=lambda b: (b[1], b[0]))[1:]
    upper = [b for b in boxes if b[1] == boxes[0][1]]
    lower = [b for b in boxes if b[1] > boxes[0][1]]
    assert (len(upper), len(lower)) == (3, 2)
    assert {b[1] - upper[0][3] for b in lower} == {14 + outer}
    for k, box in enumerate(lower):
        drop = _drop(scene, box)
        assert (drop - upper[k][2], upper[k + 1][0] - drop) == (22 + outer - outer // 2, 22 + outer // 2)


@pytest.mark.parametrize("below", [0, 2, 16])
def test_a_staggered_rows_outline_reaches_a_box_width_left_of_its_first_box(below):
    """docs/rendering/rows.md#staggered-rows: when the first box has a group below it, the outline pagination centres
    reaches its left edge − ⌊width/2⌋ − o, moved left by as far as the line down from it is right of its drop. A
    column's (style 2) own reach is further left, and nothing is packed against the point."""
    texts = {i: ["Frances Long-Name", "VP"] for i in range(1, 6)}
    data = mutate.edit(trees.build([[[]], [], []], texts=texts), [f"set=0x0042#*:12:u16={below}", "set=0x0042#1:12:u16=1"])
    (left, _), scene = _page_outline(data)
    first = sorted(scene.boxes, key=lambda b: (b[1], b[0]))[1]
    stem = next(a[0] for a, b in scene.lines
                if a[0] == b[0] and min(a[1], b[1]) == first[3] and first[0] <= a[0] <= first[2])
    point = first[0] - (first[2] - first[0]) // 2 - 2 - (stem - _drop(scene, first))
    if below == 2:
        assert left < point  # the column's own reach, behind its line
    else:
        assert left == point


# docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: stacks beside a column's line


@pytest.mark.parametrize("style", [7, 9])
@pytest.mark.parametrize("code, outer, whole", [(None, 2, 2), (10, 1, 1), (12, 4, 4), (22, 4, 8)])
def test_a_listed_stack_hangs_beside_a_line_joined_halfway_down(chart, style, code, outer, whole):
    """The line comes down to ⌊(first top + last bottom − W)/2⌋, and a horizontal runs from it to the frame, the gap
    + the half of o on the frame's side away: left of the line in style 7, right in 9."""
    ops = [f"set=0x0053#*:2:u16={code}"] if code is not None else []
    boxes, scene = _stack_scene(chart, [[], [], []], {1: style}, ops)
    first, last = boxes[2][0], boxes[4][0]
    join = (first[1] + last[3] - whole) // 2
    (branch,) = {tuple(sorted(l)) for l in scene.lines if l[0][1] == l[1][1] == join}
    near = 22 + (outer - outer // 2 if style == 7 else outer // 2)
    line = next(a[0] for a, b in scene.lines if a[0] == b[0] and max(a[1], b[1]) == join)
    edge = line - near if style == 7 else line + near
    assert {branch[0][0], branch[1][0]} == {line, edge}
    if outer:
        frame = {a[0] for a, b in scene.lines if a[0] == b[0] and a[0] != line}
        assert edge in frame  # the frame's near line
    # the boxes' rectangles are lined up
    assert len({boxes[b][0][0] for b in (2, 3, 4)}) == 1


def test_an_enclosed_stack_starts_2_below_a_hairline_under_its_parents_text(chart):
    """docs/rendering/lists-and-stacks.md#enclosed-stack-style-19: a pen-1 hairline under the parent's text, and the
    first stacked box's fill 2 below it, whatever the border."""
    for code in (None, 12, 22):
        ops = [f"set=0x0053#*:2:u16={code}"] if code is not None else []
        boxes, scene = _stack_scene(chart, [[], []], {1: 19}, ops)
        first = boxes[2][0]
        hairlines = [l for l in scene.lines if l[0][1] == l[1][1] == first[1] - 2]
        assert hairlines, code


# docs/rendering/assistants-and-co-managers.md#other-assistant-styles


def _assistant_scene(chart, style, tree=("A", "A", "A", [], []), edits=()):
    """The boxes top down, the parent (the box holding "Chief") and the scene."""
    from orgharness import trees

    texts = {i: [f"Box {i}", "VP"] for i in range(2, 20)}
    texts[1] = ["Chief", "VP"]
    data = mutate.edit(trees.build(list(tree), texts=texts, styles={1: style}), list(edits))
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    boxes = sorted(scene.boxes, key=lambda b: (b[1], b[0]))
    label = next(t for t in scene.texts if t.text == "Chief")
    manager = next(b for b in boxes if b[0] <= label.x <= b[2] and b[1] <= label.y <= b[3])
    return boxes, manager, scene


@pytest.mark.parametrize("style, left", [(24, 3), (32, 0), (26, 2)])
def test_a_chain_stands_beside_its_parent_at_its_height(chart, style, left):
    """Chains: the assistants' tops are level with the parent's, the larger half left of it in 26, and a link at their
    middle joins each two neighbours, from outline to outline, stopping a unit off the parent's on its left."""
    boxes, manager, scene = _assistant_scene(chart, style)
    level = [b for b in boxes if b[1] == manager[1]]
    assert len(level) == 4
    assert sum(b[2] < manager[0] for b in level) == left
    middle = (level[0][1] + level[0][3]) // 2
    links = sorted({tuple(sorted((a[0], b[0]))) for a, b in scene.lines if a[1] == b[1] == middle})
    assert len(links) == 3
    edges = sorted(level)
    expected = [(a[2] + (1 if a == manager else 0), b[0] - (1 if b == manager else 0)) for a, b in zip(edges, edges[1:])]
    assert links == expected


@pytest.mark.parametrize("style", [23, 29])
def test_one_sided_assistants_stand_a_row_each_beside_the_stem(chart, style):
    """Styles 23 and 29: each assistant a row of its own, all left (23) or right (29) of the parent's stem, 16 apart."""
    boxes, manager, scene = _assistant_scene(chart, style)
    helpers = [b for b in boxes if manager[3] < b[1] and b[3] < boxes[-1][1]]
    centre = (manager[0] + manager[2]) // 2
    assert len(helpers) == 3
    assert all((b[0] > centre) == (style == 29) for b in helpers)
    assert [b[1] - a[3] for a, b in zip(helpers, helpers[1:])] == [16, 16]


@pytest.mark.parametrize("code, whole", [(None, 2), (10, 1), (12, 4), (22, 8)])
def test_stacked_assistants_frame_stands_a_whole_border_further_out(chart, code, whole):
    """Style 28: a stack whose frame stands W further outside its boxes than a stack's (style 6) does."""
    from orgharness import trees

    edits = [f"set=0x0053#*:2:u16={code}"] if code is not None else []

    def gaps(scene):
        stacked = min((b for b in scene.boxes if b[3] - b[1] < 70), key=lambda b: b[1])
        xs = sorted({a[0] for a, b in scene.lines if a[0] == b[0] and abs(a[1] - b[1]) > 100})
        return stacked[0] - xs[0], xs[-1] - stacked[2]

    _, _, assistants = _assistant_scene(chart, 28, ("A", "A", []), edits)
    data = mutate.edit(trees.build([[], []], texts={i: [f"Box {i}", "VP"] for i in range(1, 4)}, styles={1: 6}), edits)
    stack = Scene.of(chart.open(data, metafile=True))
    (al, ar), (sl, sr) = gaps(assistants), gaps(stack)
    assert (al - sl, ar - sr) == (whole, whole)


def test_the_sides_a_boxs_lines_take_by_internal_style(emulator):
    """docs/rendering/connectors.md#which-sides-are-taken: 0x44EFF8 jumps through an index byte per internal style
    (0x44F119) into its cases (0x44F0D1)."""
    cases = {0x44F021: "top", 0x44F030: "pairs", 0x44F062: "right", 0x44F071: "left", 0x44F07F: "left and right",
             0x44F097: "top and bottom", 0x44F13C: "none"}
    index = emulator.read(0x44F119, 35)
    taken = {i: cases[emulator.u32(0x44F0D1 + 4 * b)] for i, b in enumerate(index)}
    internal = {0: 0, 1: 2, 2: 6, 3: 5, 4: 3, 5: 13, 6: 14, 7: 9, 8: 8, 9: 4, 12: 12, 15: 15, 16: 16, 18: 18, 19: 19,
                22: 22, 23: 23, 24: 24, 25: 25, 26: 26, 28: 33, 29: 29, 32: 32, 33: 28, 34: 34}  # file code: internal
    by_file = {code: taken[i] for code, i in internal.items()}
    assert by_file == {0: "top", 1: "top", 8: "top", 15: "top", 3: "pairs", 4: "pairs", 25: "pairs",
                       2: "left", 5: "left", 12: "left", 29: "left", 16: "right", 18: "right", 22: "right", 23: "right",
                       24: "left and right", 26: "left and right", 32: "left and right", 34: "top and bottom",
                       6: "none", 7: "none", 9: "none", 19: "none", 28: "none", 33: "none"}


@pytest.mark.parametrize("border", [13, 14, 22, 51])
def test_a_frame_round_a_narrow_box_keeps_clear_of_its_columns_line(chart, border):
    """docs/rendering/lists-and-stacks.md#exceptions: a stacked box over a column of one box. In styles 7 and 9 the
    frame's left line is at most W - floor(o/2) + 2 left of the column's line, though the boxes stand off the stack's
    line as before; in style 6 the frame round a box 51 or 65 wide is as wide either way, the subtree counted from
    2 + (W - o)/2 left of the line, and centred under the parent."""
    o, whole = _OUTER_WHOLE[border]

    def scene(style, name):
        ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=0", f"set=0x0042#1:12:u16={style}", f"set=0x0053#*:2:u16={border}")
        boxes, scene = _filled_boxes(chart, [[[]]], ops, {2: ["B2", name], 3: ["B3"]})
        box = boxes[2]
        line = box[0] + (box[2] - box[0]) // 8  # a stacked box's column line
        assert any(l[0][0] == l[1][0] == line and box[1] < min(l[0][1], l[1][1]) < box[3] for l in scene.lines)
        xs = sorted({l[0][0] for l in scene.lines if l[0][0] == l[1][0] and box[1] - 20 < min(l[0][1], l[1][1]) < box[1]
                     and max(l[0][1], l[1][1]) > box[3]})
        return line, xs[0], xs[-1]

    for style in (7, 9):
        line, left, _ = scene(style, "B")
        assert left <= line - 2 - (whole - o // 2)
    widths = set()
    for name in ("B", "Box"):
        line, left, right = scene(6, name)
        widths.add(right - left)
    assert len(widths) == 1



def _plain(chart, tree, styles, edits=()):
    """Lay out a tree of "x" boxes (the root "A Manager"); return its boxes by level, each level's left to right, keyed
    by their top, and the scene."""
    from orgharness import mutate, trees

    data = mutate.edit(trees.build(tree, texts={1: ["A", "Manager"], **{i: ["x"] for i in range(2, 40)}}, styles=styles), list(edits))
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    rows = {}
    for box in sorted(scene.boxes):
        rows.setdefault(box[1], []).append(box)
    return rows, scene


def _branch_end(scene, box):
    """Where the branch from a box's right side to a line right of it ends."""
    middle = (box[1] + box[3]) // 2
    return max(max(l[0][0], l[1][0]) for l in scene.lines
               if l[0][1] == l[1][1] and abs(l[0][1] - middle) <= 1 and min(l[0][0], l[1][0]) == box[2])


@pytest.mark.parametrize("style", [2, 12])
def test_a_column_overhang_is_not_kept_by_its_parents_neighbours_in_fours(chart, style):
    # docs/rendering/columns.md#overhang: the row under the column's box reaches past the column's line, but the fours
    # column beside the parent box packs against the line, 24 from the first box's row, not against the kept space
    rows, scene = _plain(chart, [[[[], []], [[[], []]], []]], {2: 4, 4: style})
    level = rows[410]
    assert level[2][0] - level[1][2] == 46


@pytest.mark.parametrize("tree, styles, right", [
    ([[[[], []], [[[], []]], []]], {1: 4, 3: 16}, True),         # a style 16 column of two, the row beside on its right
    ([[[[[], []]], [[], []], []]], {1: 4, 5: 2}, False)])        # a style 2 column of two, the row beside on its left
def test_a_columns_line_counts_down_to_its_last_boxs_bottom(chart, tree, styles, right):
    # docs/rendering/columns.md#how-far-a-line-reaches: the row starts below the column's last box's middle, where the
    # line ends, but above its bottom, and still stands 24 from the line: 47 from the column's boxes
    rows, scene = _plain(chart, tree, styles)
    last, row = rows[477][0], rows[507]
    assert (row[0][0] - last[2] if right else last[0] - row[-1][2]) == 47


@pytest.mark.parametrize("style", [2, 16])
def test_a_column_under_a_text_list_box_has_its_line_its_texts_width_over_8_plus_1_in(chart, style):
    # docs/rendering/lists-and-stacks.md#below-a-text-list-box: the root's text, "Manager", is 112 wide, so the box is
    # 126 and its text starts 7 in; the column's line is 112 / 8 + 1 = 15 in, 8 right of the text, not 14
    rows, scene = _plain(chart, [[], []], {1: style}, ["set=0x0042#0:12:u16=5"])
    text = next(t for t in scene.texts if t.text == "Manager")
    top = sorted(rows)[-2]  # the column's first box
    lines = {l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < top < max(l[0][1], l[1][1])}
    assert lines == {text.x + 8}


@pytest.mark.parametrize("border", [None, 10, 14])
@pytest.mark.parametrize("column", [2, 12, 16, 22])
@pytest.mark.parametrize("tree", [[[], []], [[[], []], []]])
def test_a_top_level_style_19_group_is_laid_out_as_a_style_6_stack(chart, border, column, tree):
    # docs/rendering/lists-and-stacks.md#enclosed-stack-style-19: a top-level style 19 group is a stack, and over a
    # column of two, of leaves or with a row below the first, it and everything in it are the style 6 one's
    edits = [f"set=0x0053#*:2:u16={border}"] if border is not None else []
    drawn = []
    for style in (6, 19):
        rows, scene = _plain(chart, tree, {1: column}, [f"set=0x0042#0:12:u16={style}"] + edits)
        drawn.append((sorted(scene.boxes), sorted(str(l[:2]) for l in scene.lines)))
    assert drawn[0] == drawn[1]


def test_a_style_7_frame_beside_a_style_22_column_is_narrowed_but_its_boxes_keep_their_place(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: the frame is a unit narrower each side, so the root's outline
    # starts a unit left of the frame's left line, and the column's line stays W = 2 inside its right line
    rows, scene = _plain(chart, [[], []], {1: 22}, ["set=0x0042#0:12:u16=7"])
    root = rows[min(rows)][0]
    frame = [l for l in scene.lines if l[0][1] == l[1][1] == root[1] - 1][0]
    left, right = min(frame[0][0], frame[1][0]), max(frame[0][0], frame[1][0])
    column = rows[max(rows)][0]
    line = max(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and column[2] < l[0][0] < right)
    assert (left - root[0], right - line) == (1, 2)


@pytest.mark.parametrize("border, outer", [(0, 0), (10, 1), (1, 2), (14, 8), (22, 4), (51, 2)])
def test_a_hung_line_under_a_stacked_box_clears_what_is_below_by_its_outline(chart, border, outer):
    # docs/rendering/columns.md#styles-12-and-22: under a stacked box, a style 12 line clears the row below its first box
    # by the gap + 1 beyond the row's outline, its rectangle + floor(o/2) - 1: 22 + floor(o/2) from the rectangle
    rows, scene = _plain(chart, [[[], []], []], {1: 12}, ["set=0x0042#0:12:u16=6", f"set=0x0053#*:2:u16={border}"])
    levels = sorted(rows)
    first, row = rows[levels[1]][0], rows[levels[2]]
    middle = (first[1] + first[3]) // 2
    line = max(l[0][0] for l in scene.lines if l[0][0] == l[1][0] < first[0] and min(l[0][1], l[1][1]) <= middle <= max(l[0][1], l[1][1]))
    assert row[0][0] - line == 22 + outer // 2


@pytest.mark.parametrize("column", [2, 22])
def test_a_top_level_style_9_stack_is_centred_as_with_the_default_pen(chart, column):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a pen of 4 moves the frame's left line a unit
    # in, but the chart's outline keeps the near gap from where the default pen puts it, so over a style 2 or 22
    # column, whose lines don't reach that far, the boxes don't move
    boxes = []
    for pen in (2, 4):
        rows, scene = _plain(chart, [[], []], {1: column}, ["set=0x0042#0:12:u16=9", f"set=0x0056#*:4:u16={pen}"])
        boxes.append(sorted(scene.boxes))
    assert boxes[0] == boxes[1]


def test_a_hairline_stack_frame_is_on_a_box_reaching_past_its_style_16_column(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: under a hairline, a stacked box reaching furthest right itself
    # over a style 16 column measures its frame at its reach, so the frame's right line is on the box's
    rows, scene = _plain(chart, [[], []], {1: 16}, ["set=0x0042#0:12:u16=6", "set=0x0053#*:2:u16=10"])
    root = rows[min(rows)][0]
    right = max(max(l[0][0], l[1][0]) for l in scene.lines if l[0][1] == l[1][1] == root[1] - 1)
    assert right == root[2]


@pytest.mark.parametrize("name, left, right", [("Manager", 558, 686), ("Manag", 571, 674), ("Managers", 551, 693)])
def test_a_hairline_listed_frames_outline_reaches_its_right_line(chart, name, left, right):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a top-level style 9 stack under a hairline, over
    # a column of two: the chart is centred on an outline reaching the frame's right line, not a unit inside it as a
    # box's would, which moves it a unit left when the outline's width comes out odd
    from orgharness import mutate, trees

    texts = {1: ["A", name], **{i: ["x"] for i in range(2, 40)}}
    data = mutate.edit(trees.build([[], []], texts=texts, styles={1: 2}),
                       ["set=0x0042#0:12:u16=9", "set=0x0053#*:2:u16=10"])
    verdict = chart.open(data, metafile=True)
    scene = Scene.of(verdict)
    root = min(scene.boxes, key=lambda b: b[1])
    frame = [l for l in scene.lines if l[0][1] == l[1][1] == root[1] - 1][0]
    assert (root[0], max(frame[0][0], frame[1][0])) == (left, right)


_OVERHANG_ABOVE = [[[[]], [[], [], []], []], [[]]]        # a column of three whose second box's row reaches behind it
_OVERHANG_LAST = [[[[]], [[], [], []]], [[]]]             # a column of two whose last box's row does
_OVERHANG_MIRROR = [[[]], [[[]], [[], [], []], []]]       # the mirror image of the first, the column on the right


@pytest.mark.parametrize("pen", [1, 2, 4, 8])
@pytest.mark.parametrize("tree, styles, right, base", [
    (_OVERHANG_ABOVE, {2: 16, 5: 16}, True, 23),
    (_OVERHANG_ABOVE, {2: 22, 5: 22}, True, 23),
    (_OVERHANG_MIRROR, {2: 2, 3: 2}, False, 23),
    (_OVERHANG_MIRROR, {2: 12, 3: 12}, False, 23),
    (_OVERHANG_LAST, {2: 16, 5: 16}, True, None)])
def test_a_columns_line_reaches_only_x_minus_1_above_a_box_whose_subtree_reaches_behind_it(chart, tree, styles, right, base, pen):
    # docs/rendering/columns.md#how-far-a-line-reaches: above the second box, whose row reaches behind it towards the
    # line, the line counts to x - 1 whatever its pen, so the box beside it at the first box's height stands 23 from
    # it; with the row under the last box the line reaches as usual, 22 + 1 + half its pen
    rows, scene = _plain(chart, tree, styles, [f"set=0x0056#*:4:u16={pen}"])
    left, other = rows[313][0], rows[313][-1]
    lines = [l[0][0] for l in scene.lines if l[0][0] == l[1][0] and left[2] < l[0][0] < other[0] and abs(l[0][1] - l[1][1]) > 60 and min(l[0][1], l[1][1]) > left[1] - 30]
    gap = other[0] - max(lines) if right else min(lines) - left[2]
    assert gap == (base if base is not None else 23 + pen // 2)


@pytest.mark.parametrize("pen", [1, 2])
def test_a_columns_block_runs_down_to_the_bottom_of_its_subtrees(chart, pen):
    # docs/rendering/columns.md#packing-against-other-columns: beside a style 2 column box whose only box below is a
    # style 16 box, the style 16 box beside it two levels down stays 24 past the column box
    rows, scene = _plain(chart, [[[[]]], [[[]]]], {2: 2, 3: 16, 5: 16}, [f"set=0x0056#*:4:u16={pen}"])
    assert rows[410][1][0] - rows[313][0][2] == 24


@pytest.mark.parametrize("count, style, gap", [(5, 22, 69), (5, 2, 46), (4, 22, 46)])
def test_a_fours_second_line_keeps_a_middle_subtree_clear_where_the_first_line_runs(chart, count, style, gap):
    # docs/rendering/columns.md#fours-style-4: with five boxes the first line runs down past the third box's subtree, so
    # the fourth box stands 46 past it (past its style 22 line's reach, 23 right of the box); with four it doesn't
    tree = [[[[], [], [[]]] + [[] for _ in range(count - 3)]]]
    rows, scene = _plain(chart, tree, {0: 4, 1: 22, 2: 4, 3: 4, 4: style})
    level = rows[410]
    assert level[3][0] - rows[507][0][2] == gap


def test_a_fours_parent_stands_over_its_middle_columns(chart):
    # docs/rendering/columns.md#fours-style-4: the second box's pairs below reaches 41 left, pushing its column out; the
    # parent stays over the middle of the two middle columns, not midway between the lines
    rows, scene = _plain(chart, [[[[], [[]], [], [], []]]], {0: 12, 1: 12, 2: 3, 3: 4, 4: 4})
    parent, level = rows[313][0], rows[410]
    assert (parent[0] + parent[2]) // 2 == (level[1][0] + level[2][2]) // 2


@pytest.mark.parametrize("below, branch", [([[]], 23), ([[[], []]], 15)])
def test_a_fours_second_line_leaves_out_what_the_last_rows_subtree_reaches_left(chart, below, branch):
    # docs/rendering/columns.md#fours-style-4: the second box is pushed 8 by the row under the first; a single box under
    # it moves the second line with it, but a row under that box reaching 30 left of it takes the push off the line
    rows, scene = _plain(chart, [[[[], []], below, []]], {2: 4})
    assert _branch_end(scene, rows[313][2]) - rows[313][2][2] == branch


@pytest.mark.parametrize("style, off", [(22, 24), (2, 26), (0, 23)])
def test_a_fours_last_box_clears_the_box_beside_as_if_unpushed(chart, style, off):
    # docs/rendering/columns.md#the-last-box-keeps-its-own-push: the fifth box's subtree reaches right of it (22: the
    # line, 23; 2: its box, 25); the sixth, the last, moves its column out by that − 22, however far the first box's
    # pairs pushed the first column
    rows, scene = _plain(chart, [[[[[], []], [], [], [], [[]], [[]]]]], {3: 4, 4: 3, 5: style})
    level = rows[410]
    line = _line_beside(scene, level[1])
    assert level[1][0] - line == off


def test_a_fours_last_box_below_its_column_keeps_its_own_push(chart):
    # docs/rendering/columns.md#the-last-box-keeps-its-own-push: the row under the sixth box reaches 30 left of it and
    # packs against the style 22 line beside; the sixth box alone moves out, the second stays at its column
    rows, scene = _plain(chart, [[[[], [], [], [], [[]], [[], []]]]], {0: 16, 1: 12, 3: 4, 4: 22})
    assert rows[477][1][0] - rows[410][1][0] == 30


@pytest.mark.parametrize("border, gap", [(10, 25), (1, 25), (12, 26), (13, 27), (14, 28), (22, 26), (24, 28)])
def test_a_column_line_counts_its_parents_border_toward_a_box_on_its_left(chart, border, gap):
    # docs/rendering/columns.md#how-far-a-line-reaches: a row of two boxes, each over a column of one. Toward the
    # first box's column box, the second box's line counts floor(o/2) - 1 further right, so the box stands
    # 24 + floor(o/2) from it, rectangle to line, and 25 under a hairline
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=0", f"set=0x0053#*:2:u16={border}")
    boxes, scene = _filled_boxes(chart, [[[]], [[]]], ops, {})
    second, column_box = boxes[3], boxes[4]
    line = next(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and second[0] < l[0][0] < second[2]
                and max(l[0][1], l[1][1]) > second[3] + 20)
    assert line - column_box[2] == gap


@pytest.mark.parametrize("border", [10, 1])
@pytest.mark.parametrize("style", [3, 5])
def test_a_stack_under_a_pairs_or_text_list_box_counts_as_a_box_down_the_page(chart, border, style):
    # docs/rendering/lists-and-stacks.md#down-the-page: a stack under the first box of pairs or a text list, inside
    # a stack. What comes after it stands as far below its frame's bottom line as it would below a box's rectangle: a
    # unit further than at the frame's line under a hairline
    def after(sub):
        ops = ("set=0x0042#*:12:u16=%d" % sub, "set=0x0042#0:12:u16=6", f"set=0x0042#1:12:u16={style}",
               f"set=0x0053#*:2:u16={border}")
        _, scene = _stack_scene(chart, [[[]], [], []], {}, ops)
        label = _text_x(scene, "B5")
        below = min((b for b in scene.boxes if b[0] <= label.x <= b[2] and b[1] <= label.y <= b[3]),
                    key=lambda b: (b[2] - b[0]) * (b[3] - b[1]))
        nxt = _text_x(scene, "B4" if style == 3 else "B3").y
        bottom = max(l[0][1] for l in scene.lines if l[0][1] == l[1][1] and below[3] <= l[0][1] < nxt - (40 if style == 3 else 5)
                     and min(l[0][0], l[1][0]) <= below[0] and max(l[0][0], l[1][0]) >= below[2]) if sub == 6 else below[3]
        return nxt - bottom
    assert after(6) == after(0)


def _fill_of(scene, label):
    """The smallest filled rectangle round a label: its box's fill."""
    text = _text_x(scene, label)
    return min((b for b in scene.boxes if b[0] <= text.x <= b[2] and b[1] <= text.y <= b[3]),
               key=lambda b: (b[2] - b[0]) * (b[3] - b[1]))


@pytest.mark.parametrize("border, gap", [(10, 22), (1, 23), (12, 24), (13, 25), (14, 26), (22, 24), (24, 26)])
def test_what_hangs_below_a_text_list_box_stands_its_own_borders_gap_from_the_line(chart, border, gap):
    # docs/rendering/lists-and-stacks.md#place: a text list of two under a box, the first over a row of one box as
    # wide as it. The list's box moves out until the row's box stands 22 + floor(o/2) from the line
    ops = ("set=0x0042#*:12:u16=0", "set=0x0042#1:12:u16=5", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[[]], []], {}, ops)
    root, below = _fill_of(scene, "B1"), _fill_of(scene, "B4")
    line = min(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and root[0] < l[0][0] < root[2]
               and min(l[0][1], l[1][1]) >= root[3] - 4 and abs(l[0][1] - l[1][1]) > 40)
    assert below[0] - line == gap


def _list_line(scene, first, last):
    """The x of a text list's line: the vertical line left of its first text, running down to its last text."""
    a, b = _text_x(scene, first), _text_x(scene, last)
    verticals = [l for l in scene.lines if l[0][0] == l[1][0] and l[0][0] < a.x]

    def at(x, y):
        return any(l[0][0] == x and min(l[0][1], l[1][1]) <= y <= max(l[0][1], l[1][1]) for l in verticals)
    return max(l[0][0] for l in verticals if at(l[0][0], a.y - 10) and at(l[0][0], b.y - 10))


@pytest.mark.parametrize("border", [0, 10, 1, 12, 13, 14, 22])
@pytest.mark.parametrize("tree", [[[], []], [[], [[]]]])
def test_a_text_list_stands_off_its_line_as_with_the_default_border(chart, border, tree):
    # docs/rendering/lists-and-stacks.md#place: a text list of two under a box, with nothing below or a row below its
    # last box. Its boxes stand 23 from the line, the gap + 1, whatever their own border: each text 30 right of it
    ops = ("set=0x0042#*:12:u16=0", "set=0x0042#1:12:u16=5", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, tree, {}, ops)
    line = _list_line(scene, "B2", "B3")
    assert [_text_x(scene, b).x - line for b in ("B2", "B3")] == [30, 30]


@pytest.mark.parametrize("border, outer", [(0, 0), (10, 1), (1, 2), (12, 4), (14, 8), (22, 4)])
def test_a_text_list_box_counts_what_hangs_below_at_that_groups_own_border(chart, border, outer):
    # docs/rendering/lists-and-stacks.md#place: a text list of two under a box, the first over a group of one hanging
    # left of its line, past the box. The box moves out until that group stands its own near gap from the list's line:
    # a style 16 column's box 22 + floor(o/2), a style 18 text list's box 23, as with the default border
    def distance(style):
        ops = ("set=0x0042#*:12:u16=0", "set=0x0042#1:12:u16=5", f"set=0x0042#2:12:u16={style}", f"set=0x0053#*:2:u16={border}")
        _, scene = _stack_scene(chart, [[[]], []], {}, ops, {4: ["Frances Long-Name"]})
        line = _list_line(scene, "B2", "B3")
        return (_fill_of(scene, "Frances Long-Name")[0] if style == 16 else _text_x(scene, "Frances Long-Name").x - 7) - line
    assert distance(16) == 22 + outer // 2
    assert distance(18) == 23


@pytest.mark.parametrize("border, nearer", [(1, True), (13, True), (14, False), (22, False)])
def test_a_text_lists_boxes_are_nearer_by_the_outer_edge_of_what_is_below(chart, border, nearer):
    # docs/rendering/columns.md#when-the-boxes-are-nearer: a stacked box over a text list of two, the first over a row
    # of one narrow box. That box's rectangle starts 4 inside the list box's left edge, but it counts at its border's
    # outer edge, o - floor(o/2) outside it: inside under a border of 6, not under one of 8, outer width 4 with a gap
    # and inner line (border 22) or not. Not inside, the list's boxes stand where they would with nothing below
    def distance(tree):
        ops = ("set=0x0042#*:12:u16=0", "set=0x0042#0:12:u16=6", "set=0x0042#1:12:u16=5", f"set=0x0053#*:2:u16={border}")
        _, scene = _stack_scene(chart, tree, {}, ops, {4: ["x"]})
        return _text_x(scene, "B2").x - _list_line(scene, "B2", "B3")
    assert distance([[[]], []]) == distance([[], []]) - (1 if nearer else 0)


@pytest.mark.parametrize("border", [13, 14, 22])
def test_a_frame_round_a_text_list_measures_it_from_its_line_as_its_boxes_stand(chart, border):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: a stacked box over a text list of two, the first with a long
    # name over one narrow box, as a row or as a column. Either way the list's boxes are nearer their line, so the frame
    # measures the list half the pen nearer and comes out the same
    def frame(style):
        ops = (f"set=0x0042#*:12:u16={style}", "set=0x0042#0:12:u16=6", "set=0x0042#1:12:u16=5", f"set=0x0053#*:2:u16={border}")
        _, scene = _stack_scene(chart, [[[]], []], {}, ops, {2: [LONG], 4: ["x"]})
        left, right, _, _ = _frame(scene)
        return right - left
    assert frame(0) == frame(2)


@pytest.mark.parametrize("sub", [0, 6])
def test_a_hairline_stacked_box_setting_the_right_beside_groups_further_left_counts_at_its_reach(chart, sub):
    # docs/rendering/lists-and-stacks.md#exceptions: a hairline stacked box over pairs of one, whose box hangs left of
    # it over a row or a stack. The stacked box reaches furthest right itself, so the stack's width counts it at its
    # reach, not one short: the frame's right line is on the box's right edge, the pairs' box a unit inside its left
    ops = (f"set=0x0042#*:12:u16={sub}", "set=0x0042#0:12:u16=6", "set=0x0042#1:12:u16=3", "set=0x0053#*:2:u16=10")
    boxes, scene = _filled_boxes(chart, [[[]]], ops, {})
    left, right, _, _ = _frame(scene)
    assert (right, left) == (boxes[1][2], boxes[2][0] - 1)


@pytest.mark.parametrize("border, root", [(12, 570), (13, 569), (14, 567), (22, 565), (24, 563)])
def test_a_stack_frame_below_a_box_counts_in_the_outline_as_a_box_would(chart, border, root):
    # docs/rendering/page.md#centred: a box over a text list of two, the first over a stack of one. The stack's frame,
    # furthest right, counts floor(o/2) - 1 beyond its reach in the outline the chart is centred on, which puts the
    # root's rectangle at these lefts; counted at its reach, the chart would stand further right
    ops = ("set=0x0042#*:12:u16=6", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=5", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[[]], []], {}, ops)
    assert _fill_of(scene, "B1")[0] == root


def _frame_lines_round(scene, box):
    """The frame side lines nearest round a box's fill: (left, right)."""
    xs = sorted({l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) <= box[1] and max(l[0][1], l[1][1]) >= box[3]})
    return max(x for x in xs if x <= box[0]), min(x for x in xs if x >= box[2])


@pytest.mark.parametrize("nested", [True, False])
def test_a_hairline_frame_round_a_frame_in_a_row_keeps_its_neighbour_as_a_frame_round_boxes(chart, nested):
    # docs/rendering/lists-and-stacks.md#exceptions: in a row under a hairline stacked box, the first box over a stack
    # whose box has a stack below. Its frame's right is set by the frame inside it, yet in the row it counts a unit
    # past its right line, as a frame round boxes alone does: the next box's frame stands 23 from it either way
    tree = [[[[]]], [[]], []] if nested else [[[]], [[]], []]
    ops = ("set=0x0042#*:12:u16=6", "set=0x0042#1:12:u16=0", "set=0x0053#*:2:u16=10")
    _, scene = _stack_scene(chart, tree, {}, ops)
    first, second = _fill_of(scene, "B5"), _fill_of(scene, "B7" if nested else "B6")
    outer = _frame_lines_round(scene, first)
    assert _frame_lines_round(scene, second)[0] - outer[1] == 23


@pytest.mark.parametrize("top", [0, 6])
def test_a_hairline_frame_round_an_even_width_below_a_box_clears_a_line_from_its_left_line(chart, top):
    # docs/rendering/lists-and-stacks.md#exceptions: a hairline text list of two, the first over a stack of one box 51
    # wide. The frame is 52 wide, so its outline starts a unit past its left line, but it clears the list's line from
    # that line: 22 from it, as a box below stands its rectangle
    ops = ("set=0x0042#*:12:u16=6", f"set=0x0042#0:12:u16={top}", "set=0x0042#1:12:u16=5", "set=0x0053#*:2:u16=10")
    _, scene = _stack_scene(chart, [[[]], []], {}, ops)
    left, right = _frame_lines_round(scene, _fill_of(scene, "B4"))
    assert (right - left, left - _list_line(scene, "B2", "B3")) == (52, 22)


def _outer_frame(scene, box):
    """The outermost frame lines spanning a box's top and bottom: (left, right)."""
    xs = sorted({l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < box[1] and max(l[0][1], l[1][1]) > box[3]})
    return xs[0], xs[-1]


def test_hairline_frames_nested_three_deep_stand_a_unit_apart(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: a hairline stacked box over a row of one box over a stack over a
    # stack. Each frame setting the right below a box it reaches past counts at its line, so each frame is a unit
    # outside the one inside it on both sides
    ops = ("set=0x0042#*:12:u16=6", "set=0x0042#1:12:u16=0", "set=0x0053#*:2:u16=10")
    _, scene = _stack_scene(chart, [[[[]]]], {}, ops, {2: ["B2", "N"]})
    frames = [_frame_lines_round(scene, _fill_of(scene, b)) for b in ("B4", "B3")] + [_outer_frame(scene, _fill_of(scene, "B1"))]
    assert [f[0] for f in frames] == [frames[0][0] - i for i in range(3)]
    assert [f[1] for f in frames] == [frames[0][1] + i for i in range(3)]


@pytest.mark.parametrize("border, outside", [(10, 0), (1, 1), (12, 2), (13, 3), (14, 5)])
def test_a_frame_round_a_text_list_counts_what_hangs_below_at_its_outline(chart, border, outside):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: a stacked box over a text list of two, the first over a
    # row of one box reaching past the list. The frame's right is d outside that box counted at its outline,
    # floor(o/2) - 1 beyond its reach
    ops = ("set=0x0042#*:12:u16=0", "set=0x0042#0:12:u16=6", "set=0x0042#1:12:u16=5", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[[]], []], {}, ops)
    below = _fill_of(scene, "B4")
    assert _outer_frame(scene, _fill_of(scene, "B1"))[1] - below[2] == outside


@pytest.mark.parametrize("border, whole", [(10, 1), (1, 2), (14, 8)])
def test_a_text_list_with_a_box_below_its_last_box_ends_the_frame_w_below_it(chart, border, whole):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: a stacked box over a text list of one over a row of one.
    # The list's own border doesn't count at its bottom, since something hangs below its last box: the frame's bottom
    # line is W below that box
    ops = ("set=0x0042#*:12:u16=0", "set=0x0042#0:12:u16=6", "set=0x0042#1:12:u16=5", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[[]]], {}, ops)
    below = _fill_of(scene, "B3")
    bottom = max(l[0][1] for l in scene.lines if l[0][1] == l[1][1])
    assert bottom - below[3] == whole


@pytest.mark.parametrize("border, sides", [(10, (1, -1)), (1, (0, 0)), (14, (0, 0))])
def test_a_stacked_box_wider_than_its_row_is_narrowed_by_w_the_smaller_half_left(chart, border, sides):
    # docs/rendering/lists-and-stacks.md#exceptions: a stacked box over a row of one narrower box counts W narrower,
    # floor(W/2) on the left and the rest on the right: under a hairline its frame is a unit outside it on the left and
    # a unit inside it on the right, and with an even W at its rectangle
    ops = ("set=0x0042#*:12:u16=0", "set=0x0042#0:12:u16=6", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[]], {}, ops, {1: ["Bo", "Manager"], 2: ["x"]})
    box = _fill_of(scene, "Bo")
    left, right = _outer_frame(scene, box)
    assert (box[0] - left, right - box[2]) == sides


@pytest.mark.parametrize("border, outside", [(10, 0), (1, 1), (12, 2), (13, 3), (14, 4)])
def test_a_stacked_box_over_a_column_through_a_row_of_one_counts_as_over_a_column(chart, border, outside):
    # docs/rendering/lists-and-stacks.md#exceptions: a stacked box over a row of one box over a column of one over a
    # column of one, reaching past it. It counts as over a column, so the frame is floor(W/2) outside the column
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=6", "set=0x0042#1:12:u16=0", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[[[]]]], {}, ops, {1: ["Bo", "Manager"], 2: ["x"], 3: ["x"], 4: ["x"]})
    lowest = max((b for b in scene.boxes), key=lambda b: b[3])
    assert _outer_frame(scene, _fill_of(scene, "Bo"))[1] - lowest[2] == outside


def test_a_parent_over_a_hairline_frame_whose_right_an_outline_sets_stands_over_its_middle(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: a box over a hairline stack of one, over a row whose first box has
    # a stack in a stack below and whose last box, childless, reaches furthest right. Measured at that box's outline,
    # the reaches' middle is the frame's middle, rounded down, with no extra unit for the hairline
    ops = ("set=0x0042#*:12:u16=6", "set=0x0042#0:12:u16=0", "set=0x0042#2:12:u16=0", "set=0x0053#*:2:u16=10")
    _, scene = _stack_scene(chart, [[[[[]]], [[]], []]], {}, ops, {3: ["B3", "N"]})
    parent, stacked = _fill_of(scene, "B1"), _fill_of(scene, "B2")
    left, right = _outer_frame(scene, stacked)
    centre = parent[0] + (parent[2] - parent[0]) // 2
    assert centre == (left + right) // 2


@pytest.mark.parametrize("border, inside", [(1, 0), (12, 1), (13, 2), (14, 3)])
def test_a_narrow_stacked_box_over_a_longer_column_is_centred_by_its_narrowed_reach(chart, border, inside):
    # docs/rendering/lists-and-stacks.md#exceptions: a top-level stack of one narrow box over a column of one box over
    # a column of three. The box is centred as if its subtree reached 1 left of the column's line, or 2 floor(o/2) - 1
    # inside its rectangle where that is further right: under outer widths 6 and 8 it stands 1 and 2 further left in its
    # frame than the line alone would put it
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=6", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[[], [], []]], {}, ops, {b: ["x"] for b in range(1, 6)})
    root = min(scene.boxes, key=lambda b: b[1])
    left = min(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and min(l[0][1], l[1][1]) < root[1])
    assert root[0] - left == inside


def _stacked_column(chart, tree, border, pen):
    """A top-level stack (style 6) over columns (style 2): the second level's first box's left less the stacked
    box's column line, and less the frame's left line."""
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=6", f"set=0x0053#*:2:u16={border}", f"set=0x0056#*:4:u16={pen}")

    def count(t):
        return 1 + sum(count(c) for c in t)

    _, scene = _stack_scene(chart, tree, {}, ops, {b: ["x"] for b in range(1, count(tree) + 1)})
    levels = sorted({b[1] for b in scene.boxes})
    root = next(b for b in scene.boxes if b[1] == levels[0])
    first = min((b for b in scene.boxes if b[1] == levels[1]), key=lambda b: b[0])
    line = min(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and root[0] < l[0][0] < root[2]
               and min(l[0][1], l[1][1]) >= root[3] - 4)
    frame = min(min(l[0][0], l[1][0]) for l in scene.lines if l[0][1] == l[1][1] and l[0][1] < root[1])
    return first[0] - line, first[0] - frame


@pytest.mark.parametrize("tree, border, pen, moved", [
    ([[[], []], []], 14, 4, -2), ([[[], []], []], 14, 6, -3), ([[[], []], []], 14, 8, -2),
    ([[[], []], []], 1, 4, -2), ([[[], []], []], 1, 6, -1), ([[[], []], []], 1, 8, 0),
    ([[[[]]], [[]]], 14, 6, 0), ([[[[]]], [[]]], 14, 8, 4), ([[[[]]], [[]]], 12, 6, 2), ([[[[]]], [[]]], 12, 8, 6),
])
def test_a_column_is_only_as_near_as_the_column_below_its_box_stays_inside_it(chart, tree, border, pen, moved):
    # docs/rendering/columns.md#when-the-boxes-are-nearer: a column whose first box has a column below stands nearer
    # its line by the least of half the pen and how far that column's reach (its line's drawn edge, or a childless
    # box's outline less the gap and half the pen) stays inside the box's outline; past it, it moves out as far.
    # `moved` is against the same chart with pen 1
    assert _stacked_column(chart, tree, border, pen)[0] - _stacked_column(chart, tree, border, 1)[0] == moved


@pytest.mark.parametrize("pen, frame", [(2, 28), (3, 28), (5, 27), (7, 27), (10, 31), (12, 33), (16, 37)])
def test_a_stack_frame_over_a_column_clears_the_columns_reach_with_its_lines_pen(chart, pen, frame):
    # docs/rendering/lists-and-stacks.md#exceptions: a top-level stack of one narrow box over a column of one box over
    # a column of three, under border 12. The frame clears the column's reach: its line's drawn edge, and from pen 10
    # the second column's line's edge less the gap and half the pen. `frame` is how far left of the first column
    # box the frame's left line is; that box itself stands nearer the line as the pen grows
    assert _stacked_column(chart, [[[], [], []]], 12, pen)[1] == frame


@pytest.mark.parametrize("tree, inside", [
    ([[[], []], []], -1), ([[[]], [[], []]], 0), ([[[], [], []]], -1), ([[[[]]], [[]]], 0), ([[[], []], [[]], []], -1),
])
def test_a_column_whose_boxes_all_have_columns_below_reaches_only_half_the_pen_inside_its_line(chart, tree, inside):
    # docs/rendering/columns.md#how-far-a-column-reaches: under border 12 with the default pen, a style 6 stack of
    # one 34-wide box over a column. A childless box in that column reaches the gap and half the pen left of its
    # outline, past the line, and the frame keeps clear of it; a column whose every box has a column below reaches
    # only half the pen inside the line, so the frame is a unit nearer, and the box in it, centred as if its
    # subtree reached no further, stays put. `inside` is the frame's left line less the stacked box's left
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=6", "set=0x0053#*:2:u16=12")

    def count(t):
        return 1 + sum(count(c) for c in t)

    _, scene = _stack_scene(chart, tree, {}, ops, {b: ["x"] for b in range(1, count(tree) + 1)})
    stacked = min(b[0] for b in scene.boxes)  # the stacked box stands furthest left
    frame = min(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and abs(l[0][1] - l[1][1]) > 200)
    assert frame - stacked == inside


@pytest.mark.parametrize("tree, border, width", [
    ([[[], []], []], 13, 89), ([[[]], [[], []]], 13, 87), ([[[], []], []], 23, 97), ([[[]], [[], []]], 23, 95),
])
def test_a_stack_frame_over_a_text_list_is_as_wide_as_the_programs_measure_of_the_list(chart, tree, border, width):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: a top-level style 6 stack of one box over a text list of
    # two, each with a text list below. The program measures the list from its line's reach to its items' rectangles;
    # a first item with a list of two reaches 2 further left than one with a list of one, so the frame's lines,
    # that measure + 2W − o apart, are a unit further out each side
    ops = ("set=0x0042#*:12:u16=5", "set=0x0042#0:12:u16=6", f"set=0x0053#*:2:u16={border}")

    def count(t):
        return 1 + sum(count(c) for c in t)

    _, scene = _stack_scene(chart, tree, {}, ops, {b: ["x"] for b in range(1, count(tree) + 1)})
    tall = max(abs(l[0][1] - l[1][1]) for l in scene.lines if l[0][0] == l[1][0])
    frame = sorted(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and abs(l[0][1] - l[1][1]) == tall)
    assert frame[-1] - frame[0] == width


@pytest.mark.parametrize("border, clear", [(10, 0), (1, 1), (12, 3), (14, 7)])
def test_a_style_9_box_over_a_text_list_beside_the_line_moves_the_boxes_one_past_its_frames_widening(chart, border, clear):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: a style 9 stack of a narrow box over a text list of one,
    # and a childless box, under a box. The boxes stand off the line by one more than the box's own style 6 frame
    # would be widened, by as much under a hairline: their rectangles `clear` further than a nearer column's box's 21
    ops = ("set=0x0042#*:12:u16=0", "set=0x0042#1:12:u16=9", "set=0x0042#2:12:u16=5", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[[]], []], {}, ops, {2: ["x"], 3: ["x"], 4: ["Frances Long-Name 0"]})
    root, box = _fill_of(scene, "B1"), _fill_of(scene, "x")
    line = min(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and root[0] < l[0][0] < root[2]
               and min(l[0][1], l[1][1]) >= root[3] - 4 and abs(l[0][1] - l[1][1]) > 40)
    assert box[0] - line == 21 + clear


@pytest.mark.parametrize("below, border, width, first, second", [
    (2, 1, 89, 1, 0), (2, 10, 87, 1, 1), (2, 12, 95, 1, 1), (2, 14, 108, 3, 3), (2, 22, 112, 5, 5),
    (2, 24, 125, 7, 7), (2, 31, 114, 6, 6), (5, 0, 85, 0, 0), (5, 12, 85, 1, 0)])
def test_an_enclosed_stack_is_measured_and_centred_by_each_boxs_subtree(chart, below, border, width, first, second):
    # docs/rendering/lists-and-stacks.md#enclosed-stack-style-19: a style 19 stack of two boxes, each over a column
    # (or text list) whose box has a column of one, or of two. The enclosure runs from the boxes' rectangles W inside
    # it, or a column's reach if further left, to the furthest right; each box is centred in it by its own subtree,
    # halves rounded toward zero, so under border 1 the first box, whose subtree is a unit narrower, stands a unit
    # right of the second. Fills are measured from the enclosing box's fill
    ops = (f"set=0x0042#*:12:u16={below}", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=19", f"set=0x0053#*:2:u16={border}")
    _, scene = _stack_scene(chart, [[[[]]], [[[], []]]], {}, ops, {b: ["x"] for b in range(1, 9)})
    fills = sorted(scene.boxes, key=lambda b: (b[1], b[0]))
    root = fills[0]
    stacked = sorted((b for b in fills[1:] if b[0] < root[0] + 10), key=lambda b: b[1])
    assert (root[2] - root[0], stacked[0][0] - root[0], stacked[1][0] - root[0]) == (width, first, second)


@pytest.mark.parametrize("tree", [[[[[]]], []], [[[[]]], [[[], []]]]])
def test_a_hairline_stack_frames_outline_starts_a_unit_past_its_line(chart, tree):
    # docs/rendering/lists-and-stacks.md#exceptions: a hairline style 6 stack of two wide boxes, one or both over a
    # column within it. The stack's width is even in one and odd in the other, yet the chart is centred alike: the
    # frame's outline starts a unit past its left line either way
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=6", "set=0x0053#*:2:u16=10")
    texts = {b: ["Wide Wide Wide Name" if b in (2, 3) else "x", "VP"] for b in range(1, 9)}
    _, scene = _stack_scene(chart, tree, {}, ops, texts)
    root = sorted(scene.boxes, key=lambda b: (b[1], b[0]))[0]
    assert (root[0], root[2]) == (457, 765)


@pytest.mark.parametrize("pen, width, inside", [(1, 88, 27), (4, 88, 27), (6, 90, 29), (8, 93, 31)])
def test_a_hairline_stack_over_columns_is_centred_by_the_programs_measure(chart, pen, width, inside):
    # docs/rendering/lists-and-stacks.md#exceptions: a hairline style 6 stack under a box, of a box over a column of
    # one and a box over a column of two, with pens 1 to 8. The program measures a childless box's reach from its
    # rectangle under a hairline (⌊o/2⌋ outside it), and the frame stays a unit further clear of that; the stacked box
    # stands a unit inside the frame's left line, its column's box `inside` from it
    ops = ("set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=6", "set=0x0053#*:2:u16=10",
           f"set=0x0056#*:4:u16={pen}")
    _, scene = _stack_scene(chart, [[[[]], [[], []]]], {}, ops, {b: ["x"] for b in range(1, 8)})
    tall = max(abs(l[0][1] - l[1][1]) for l in scene.lines if l[0][0] == l[1][0])
    frame = sorted(l[0][0] for l in scene.lines if l[0][0] == l[1][0] and abs(l[0][1] - l[1][1]) == tall)
    fills = sorted(scene.boxes, key=lambda b: (b[1], b[0]))
    below = sorted((b for b in fills[1:] if b[1] > fills[0][3] and b[0] < fills[0][0] + 5), key=lambda b: b[1])
    assert (frame[-1] - frame[0], below[0][0] - frame[0], below[1][0] - frame[0]) == (width, 1, inside)


@pytest.mark.parametrize("border, width, inside", [(1, 109, 0), (12, 111, 1), (14, 115, 3), (22, 119, 5), (24, 123, 7), (31, 121, 6)])
def test_a_stack_over_text_lists_is_framed_by_the_programs_measure(chart, border, width, inside):
    # docs/rendering/lists-and-stacks.md#exceptions: a style 6 stack under a box, of a box over text lists three deep
    # and a box over a text list of one (`v_6_5_d` cases). The program's group is its measure and W each side, its middle under the
    # parent with the odd unit right; the frame's lines are ⌊o/2⌋ inside the group, so the frame is the measure
    # + 2W − o wide, and the first box stands `inside` from its left line
    ops = ["set=0x0042#*:12:u16=5", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=6", f"set=0x0053#*:2:u16={border}"]
    from orgharness import goldens, trees
    drawn = goldens.layout(chart, mutate.edit(trees.build([[[[[]]]], [[]]], texts={b: ["x"] for b in range(1, 8)}), ops))
    tall = max(abs(l[0][1] - l[1][1]) for l in drawn["lines"] if l[0][0] == l[1][0])
    frame = sorted(l[0][0] for l in drawn["lines"] if l[0][0] == l[1][0] and abs(l[0][1] - l[1][1]) == tall)
    first = sorted(drawn["boxes"], key=lambda b: (b[1], b[0]))[1]  # below the parent: the stack's first box
    assert (frame[-1] - frame[0], first[0] - frame[0]) == (width, inside)


@pytest.mark.parametrize("shape, long, border, width, inside, off", [
    ("d", False, 1, 109, -1, 22), ("d", False, 10, 108, -1, 22), ("d", False, 12, 111, 0, 22),
    ("d", False, 14, 115, 2, 24), ("a", True, 1, 308, 1, 20), ("a", True, 24, 322, 8, 15)])
def test_a_style_9_stack_over_text_lists_is_sized_by_the_programs_measure_of_the_lists(chart, shape, long, border, width, inside, off):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: a style 9 stack under a box, of a box over text lists three
    # deep and a box over a text list of one (`d`), or of a box over a text list whose item has a list of two and a
    # childless box, long names (`a`). Every box's lists count by the program's measure of them, for its frame and for
    # how far the stack stands off the line: the frame is `width` wide, the first box `inside` its left line, and
    # that line `off` from the parent's line
    from orgharness import goldens, trees
    tree = [[[[[]]]], [[]]] if shape == "d" else [[[[], []]], []]
    n = str(tree).count("[")
    texts = {i: ["Frances Long-Name" if i % 3 == 1 else f"Box {i}", "VP"] if long else ["x"] for i in range(1, n + 1)}
    ops = ["set=0x0042#*:12:u16=5", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=9", f"set=0x0053#*:2:u16={border}"]
    drawn = goldens.layout(chart, mutate.edit(trees.build(tree, texts=texts), ops))
    boxes = sorted(drawn["boxes"], key=lambda b: (b[1], b[0]))
    upright = [l for l in drawn["lines"] if l[0][0] == l[1][0]]
    tall = max(abs(l[0][1] - l[1][1]) for l in upright)
    frame = sorted(l[0][0] for l in upright if abs(l[0][1] - l[1][1]) == tall)
    stem = min(l[0][0] for l in upright if min(l[0][1], l[1][1]) == boxes[0][3])
    assert (frame[-1] - frame[0], boxes[1][0] - frame[0], frame[0] - stem) == (width, inside, off)


def _box_rules(scene):
    """The lines a pen of 1 draws inside the boxes, as (start, end, clip) and sorted."""
    return sorted((l, c) for l, pen, c in zip(scene.lines, scene.line_pens, scene.line_clips) if pen.get("width") == 1)


def test_a_line_under_a_row_takes_4_below_it_and_is_dropped_under_the_last(chart):
    # docs/rendering/drawing.md#lines-inside-boxes: at the row's bottom between the insets, or 2 lower to the border;
    # the box 4 taller for it
    scene, levels = _recipe_scene(chart, "Text/LinesInsideHorizontalInset")
    assert levels[0] == [(511, 86, 712, 207)]
    assert (((520, 128), (703, 128)), (510, 85, 713, 208)) in _box_rules(scene)
    scene, _ = _recipe_scene(chart, "Text/LinesInsideHorizontalFull")
    assert (((511, 130), (712, 130)), (510, 85, 713, 208)) in _box_rules(scene)
    # under the frame's last line its room is kept but it isn't drawn; the program then saves the template without it
    scene, levels = _recipe_scene(chart, "Text/LinesInsideHorizontalLast")
    assert _box_rules(scene) == [] and levels[0] == [(511, 86, 712, 174)]
    with open(os.path.join(GENERATED, "Text", "LinesInsideHorizontalLast.opx"), "rb") as f:
        saved = opx.parse(f.read())
    assert all(3 not in _template_opcodes(t.payload) for t in saved.find(0x0023))


def _template_opcodes(payload):
    """The opcodes of a box template's layout program (docs/format/records/0x0023-box-template.md)."""
    out, i = [], 10
    while i < len(payload) and payload[i] != 0:
        out.append(payload[i])
        i += 2 if payload[i] in (1, 2, 3) else 1
    return out


def test_a_line_after_a_field_is_drawn_only_when_every_row_holds_as_many_fields(chart):
    # docs/rendering/drawing.md#lines-inside-boxes: a column line, the field 4 apart from the next; 1 left of the box's
    # middle when that is just beyond the field's share
    scene, levels = _recipe_scene(chart, "Text/LinesInsideVerticalOneRow")
    assert levels[0] == [(418, 86, 806, 137)]
    assert (((611, 95), (611, 128)), (417, 85, 807, 138)) in _box_rules(scene)
    scene, _ = _recipe_scene(chart, "Text/LinesInsideVerticalTableFull")
    assert _box_rules(scene).count((((611, 85), (611, 171)), (417, 85, 807, 171))) == 2
    scene, levels = _recipe_scene(chart, "Text/LinesInsideVerticalUneven")
    assert _box_rules(scene) == [] and levels[0] == [(419, 86, 804, 170)]


def test_a_line_under_a_row_lies_under_the_field_before_it_and_empty_rows_draw_theirs_4_apart(chart):
    # docs/rendering/drawing.md#lines-inside-boxes: after an empty field it lies along the row's top
    scene, levels = _recipe_scene(chart, "Text/LinesInsideHorizontalAfterEmptyField")
    assert (((428, 95), (795, 95)), (418, 85, 805, 175)) in _box_rules(scene)
    # under empty rows each moves the next 4 down, but the box is measured for the room under rows that show text
    scene, levels = _recipe_scene(chart, "Text/LinesInsideHorizontalEmptyRows")
    assert levels[0] == [(511, 86, 712, 141)]
    assert [l[0][0][1] for l in _box_rules(scene) if l[1][1] == 85] == [128, 132, 136]
    # a frame of one line keeps the line under it (0x42A9BD clears it only under the last of several)
    scene, _ = _recipe_scene(chart, "Text/LinesInsideHorizontalOneRow")
    assert (((538, 128), (685, 128)), (528, 85, 695, 142)) in _box_rules(scene)
    # the clip takes in the box's shadow; a shape's inset doesn't move a line inside the insets
    scene, _ = _recipe_scene(chart, "Text/LinesInsideHorizontalShadow")
    assert (((517, 128), (700, 128)), (507, 85, 716, 214)) in _box_rules(scene)
    scene, _ = _recipe_scene(chart, "Text/LinesInsideHorizontalInsetRounded")
    assert any(l[0] == ((510, 138), (713, 138)) for l in _box_rules(scene))


def test_lines_inside_boxes_follow_the_field_its_shape_and_the_line_below(chart):
    # docs/rendering/drawing.md#lines-inside-boxes: flat boxes keep inside the 8-wide border they would have
    scene, _ = _recipe_scene(chart, "Text/LinesInsideStacked")
    assert any(l[0] == ((570, 285), (701, 285)) for l in _box_rules(scene))
    assert any(l[0] == ((558, 324), (713, 324)) for l in _box_rules(scene))
    scene, _ = _recipe_scene(chart, "Text/LinesInsideTextList")
    assert any(l[0] == ((568, 301), (699, 301)) for l in _box_rules(scene))
    # over a column the line below leaves the root far left of its middle: the line after the name stays 2 right of
    # its share; the encloser's lines are clipped to its own part
    scene, _ = _recipe_scene(chart, "Text/LinesInsideEncloser")
    assert any(l[0] == ((582, 95), (582, 161)) for l in _box_rules(scene))
    assert any(l[1] == (483, 215, 801, 299) for l in _box_rules(scene))
    # template lines of two and one fields: no line after a field
    scene, levels = _recipe_scene(chart, "Text/LinesInsideVerticalOverEmptyRow")
    assert not _box_rules(scene) and levels[0] == [(419, 86, 804, 137)]


def test_a_wrapping_field_on_a_line_of_several_wraps_within_its_share(chart):
    # docs/rendering/text.md#several-fields-on-a-line: a word a line in its half, the title at the line's top
    scene, levels = _recipe_scene(chart, "Text/WrapInRow")
    texts = {t.text: (t.x, t.y) for t in scene.texts}
    assert levels[0] == [(517, 86, 706, 302)]
    assert (texts["The"], texts["over"], texts["Title"]) == ((544, 120), (541, 285), (628, 120))
    scene, levels = _recipe_scene(chart, "Text/WrapInRowOverRow")
    assert {t.text: (t.x, t.y) for t in scene.texts}["Comment here"] == (518, 318)


def test_the_program_overwrites_a_room_and_keeps_gaps_outside_the_frame(chart):
    # docs/rendering/drawing.md#lines-inside-boxes: the last field alone on a line below the frame has the field after
    # it past the last, so 0x42A5D6 writes 0 over line 0's room: the line under the name at 120, the frame from 119
    scene, levels = _recipe_scene(chart, "Text/LinesInsideOverwrittenRoom")
    assert levels[0] == [(571, 119, 653, 170)]
    assert any(l[0] == ((571, 120), (653, 120)) for l in _box_rules(scene))
    # outside the frame the first two fields' gaps are overwritten with 1 and 0, the others keep 4
    scene, levels = _recipe_scene(chart, "Text/LinesInsideVerticalOutsideGaps")
    assert levels[0] == [(400, 86, 823, 113)]
    assert sorted(l[0][0][0] for l in _box_rules(scene)) == [510, 610, 709, 820]
    # a field alone on its line: the line after it at the row's width less its gap, + 2
    scene, _ = _recipe_scene(chart, "Text/LinesInsideVerticalAloneOutside")
    assert any(l[0] == ((695, 118), (695, 204)) for l in _box_rules(scene))
    # empty rows kept only for their lines don't fill the frame: it counts 9 tall
    scene, levels = _recipe_scene(chart, "Text/LinesInsideEmptyFrame")
    assert levels[0] == [(571, 123, 653, 150)]
    # a text list shows all of the first marker's line, and its frame ends at the second marker's
    scene, _ = _recipe_scene(chart, "Text/LinesInsideTextListMarkerMidLine")
    assert sum(t.text == "Anna Smith" and t.x == 492 for t in scene.texts) == 2
    assert any(l[0] == ((641, 215), (641, 248)) for l in _box_rules(scene))


def test_a_stacked_box_wider_than_a_staggered_row_is_narrowed_by_the_room_its_point_leaves(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: the point well inside a 430-wide box: the frame on its rectangle
    scene, levels = _recipe_scene(chart, "Style/StackWideOverStaggeredRowBorder14")
    assert levels[0] == [(397, 93, 827, 126)]
    assert {a[0] for a, b in scene.lines if a[0] == b[0] and sorted((a[1], b[1])) == [89, 477]} == {397, 827}


def test_a_hairline_box_reaching_past_its_hung_column_has_its_parent_over_the_middle_rounded_up(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: the frame 329 to 894, an odd width: the parent's stem at 612
    scene, levels = _recipe_scene(chart, "Style/OrgPlus6WideOverHungColumn12HairlineOdd")
    assert levels[0] == [(341, 85, 883, 135)]
    assert ((612, 135), (612, 180)) in scene.lines


def test_the_frame_is_drawn_where_the_placed_lines_put_it(chart):
    # docs/rendering/drawing.md#lines-inside-boxes: the room under an empty row isn't measured but is placed: the frame
    # is drawn 4 below the box's layout, the stem from there, the lines inside clipped by the layout
    scene, levels = _recipe_scene(chart, "Text/LinesInsideDrawnFrameBelowEmptyRow")
    assert levels[0] == [(527, 86, 696, 141)]
    assert ((611, 141), (611, 216)) in scene.lines
    assert any(l == ((536, 95), (687, 95)) and c[3] == 171 for l, c in _box_rules(scene))


def test_a_frame_whose_second_marker_comes_first_is_drawn_upside_down(chart):
    # docs/rendering/text.md#lines-outside-the-markers: 05 on the name's line, 04 on the title's: the frame is drawn
    # from the title's line up to the name's, the stem leaving its upper edge and a child's line ending at its lower
    scene, levels = _recipe_scene(chart, "Text/MarkersSecondLineFirst")
    assert levels[0] == [(473, 103, 750, 138)]
    assert ((611, 103), (611, 202)) in scene.lines
    assert ((553, 202), (553, 277)) in scene.lines


def test_a_text_list_whose_second_marker_comes_first_shows_nothing(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the list ends at 05's line, before 04's
    scene, _ = _recipe_scene(chart, "Style/MarkersSecondLineFirstTextList")
    assert [t.text for t in scene.texts] == ["Organization Chart Title"]


def test_a_chart_takes_as_many_pages_as_hold_it_and_both_margins(chart):
    # docs/rendering/page.md#centred: 2,062 wide, more than twice the 924 between margins of 200 and 100: two pages
    scene, levels = _recipe_scene(chart, "Layout/MarginsTwoPagesWide")
    assert levels[1][0][0] == 244


def _recipe_scene(chart, name):
    """The program's printed picture of a generated sample's recipe, made afresh."""
    recipe = next(r for r in generate.RECIPES if r.name == name)
    data = mutate.edit(generate._base(recipe), list(recipe.edits))
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted
    scene = Scene.of(verdict)
    tops = sorted({b[1] for b in scene.boxes})
    levels = [sorted(b for b in scene.boxes if b[1] == top) for top in tops]
    return scene, levels


def _line_below(scene, box):
    """The x of the vertical line that leaves a box's bottom."""
    return min(l[0][0] for l in scene.vertical() if box[0] < l[0][0] < box[2] and abs(min(l[0][1], l[1][1]) - box[3]) <= 4)


def test_a_top_level_text_list_clears_its_line_by_the_outline_of_what_hangs_below(chart):
    # docs/rendering/lists-and-stacks.md#a-top-level-text-list: the row under the first of three top-level list boxes,
    # border 12 (outer width 4), stands with its outline 24 from the list's line, the near gap and ⌊o/2⌋
    scene, levels = _recipe_scene(chart, "Style/TopTextListOverRowBorder12")
    line = min(l[0][0] for l in scene.vertical())
    assert levels[0][0][0] - line == 24  # a text list's boxes draw no outline: the row is the first level drawn


def test_a_top_level_text_list_of_several_boxes_counts_its_lines_left_half(chart):
    # docs/rendering/page.md#centred: nothing reaches further left than the line's left half, so the outline starts
    # there and counts a unit further right, which puts the line at 498
    scene, _ = _recipe_scene(chart, "Style/TopTextListOverHungColumns")
    assert min(l[0][0] for l in scene.vertical()) == 498


def test_a_style_9_stack_under_a_box_is_placed_by_the_programs_measure(chart):
    # docs/rendering/lists-and-stacks.md#a-style-9-stack-below: a single box over a column, border 12, stands
    # g − ⌊pen/2⌋ = 21 right of its line
    scene, levels = _recipe_scene(chart, "Style/Style9StackOverColumnUnderBox")
    assert levels[1][0][0] - _line_below(scene, levels[0][0]) == 21


def test_a_style_9_box_over_a_column_of_one_childless_box_stands_out_by_both_half_pens(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: under a parent, the column's line is
    # g + W + ⌊pen/2⌋ + ⌊pen/2⌋ = 28 from the stack's line, so the 34-wide box stands 28 − ⌊34/8⌋ = 24 from it
    scene, levels = _recipe_scene(chart, "Style/StackOverStyle9Stack")
    stacked = levels[1][0]
    assert levels[2][0][0] - _line_below(scene, stacked) == 24


def test_a_column_over_an_enclosing_box_counts_it_as_childless(chart):
    # docs/rendering/columns.md#how-far-a-column-reaches: the column's box encloses a stack, which doesn't count, so
    # the stacked box's frame keeps 5 clear of the column's line, as for a childless box
    scene, levels = _recipe_scene(chart, "Style/ColumnOverEnclosingBox")
    frame = min(l[0][0] for l in scene.vertical())
    assert _line_below(scene, levels[1][0]) - frame == 5


def test_nested_enclosures_widen_the_root(chart):
    # docs/rendering/box-size.md#stacked-boxes: the stacked box encloses a stack whose box encloses another over a
    # column, and gives the width its stack widened it to to the top level: the root is as wide as it, 67 outside
    _, levels = _recipe_scene(chart, "Style/NestedEnclosuresWidenRoot")
    root, stacked = levels[0][0], levels[1][0]
    assert root[2] - root[0] == stacked[2] - stacked[0] == 67


def test_nested_enclosures_leave_the_root_its_width_when_the_inner_encloser_is_wider_than_its_stack(chart):
    # docs/rendering/box-size.md#stacked-boxes: each frame is left empty by the name above it, so the inner encloser
    # is 180 wide, wider than the 178 its stack measures, and isn't widened: the root keeps the 180 its level shares
    # (182 outside) where the stacked box is 183 (185 outside)
    _, levels = _recipe_scene(chart, "Style/NestedEnclosuresKeepRoot")
    assert levels[0] == [(520, 119, 702, 146)]
    assert levels[1] == [(519, 194, 704, 230)]


def test_an_encloser_wider_than_its_stack_counts_less_than_its_border_left_of_its_rectangle(chart):
    # docs/rendering/lists-and-stacks.md#across-1: the 180-wide encloser's frame is 182, its middle 91 along where its
    # rectangle and borders' half is 92, so it counts 1 left of its rectangle, not 2: the stacked box above is 183 wide
    # and stands under the root
    _, levels = _recipe_scene(chart, "Style/WideEncloserInEnclosure")
    assert levels[0] == [(520, 119, 702, 146)]
    assert levels[1] == [(521, 193, 701, 229)]
    assert levels[2] == [(521, 276, 703, 312)]


def test_an_enclosure_widens_the_stacked_box_above_but_not_the_root(chart):
    # docs/rendering/box-size.md#stacked-boxes: the lower stacked box encloses a stack; the stacked box above takes the
    # width it was widened to, 61, and the root keeps its own
    _, levels = _recipe_scene(chart, "Style/EnclosureWidensStackedBoxAbove")
    root, upper = levels[0][0], levels[1][0]
    assert (upper[2] - upper[0], root[2] - root[0]) == (61, 36)


def test_a_column_counts_nested_hung_columns_again_beyond_the_outer_line(chart):
    # docs/rendering/columns.md#how-far-a-column-reaches: the column's first box is over a hung column whose last box
    # is over another; the program counts each 23 left of its box, so the column's boxes stand 22 + 46 from its line
    scene, levels = _recipe_scene(chart, "Style/ColumnOverNestedHungColumns")
    assert levels[1][0][0] - _line_below(scene, levels[0][0]) == 68


def test_a_text_list_over_hung_columns_stands_by_the_programs_measure(chart):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: the list's items stand 23 + 46 from its line, and the hung
    # boxes, border 12, line up a unit further in: their outlines 70 from the line
    scene, levels = _recipe_scene(chart, "Style/TextListOverNestedHungColumns")
    assert levels[1][0][0] - _line_below(scene, levels[0][0]) == 70


def test_a_hung_line_under_a_stacked_box_clears_hung_lines_below_by_the_gap(chart):
    # docs/rendering/columns.md#the-org-plus-columns: under border 12, the hung line stands 23 left of the hung lines
    # below its boxes, the gap and half the pen from them, not the 24 an outline would need
    scene, levels = _recipe_scene(chart, "Style/StackOverHungColumnsOfHungColumns")
    stacked, hung = levels[1][0], levels[2][0]
    xs = sorted({l[0][0] for l in scene.vertical() if min(l[0][1], l[1][1]) > stacked[3] and l[0][0] < hung[0]})
    assert xs[-1] - xs[-2] == 23


def test_a_mirrored_column_is_measured_on_its_right(chart):
    # docs/rendering/columns.md#how-far-a-column-reaches: the mirror image of a column over nested hung columns
    scene, levels = _recipe_scene(chart, "Style/MirroredColumnOverNestedHungColumns")
    assert _line_below(scene, levels[0][0]) - levels[1][0][2] == 68


def test_a_top_level_row_centres_its_parent_across_the_outline(chart):
    # docs/rendering/rows.md: a hung line at the row's left, a box at its right, border 14: the root stands 13 right of
    # the first box's centre, centred across the program's outline rather than the packing contour
    _, levels = _recipe_scene(chart, "Style/RowOverNestedHungColumnsBorder14")
    root, first = levels[0][0], levels[1][0]
    assert (root[0] + root[2]) // 2 - (first[0] + first[2]) // 2 == 13


def _listed_stack(chart, name):
    """A generated listed stack under the root: its scene's levels, the stack's line and its frame's vertical lines."""
    scene, levels = _recipe_scene(chart, name)
    line = _line_below(scene, levels[0][0])
    frame = sorted({l[0][0] for l in scene.vertical() if abs(l[0][1] - l[1][1]) > 60} - {line})
    return levels, line, frame


def test_a_style_7_frame_over_a_box_whose_only_group_is_enclosed_keeps_its_whole_width(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: the enclosed group is within the box, so the frame isn't drawn
    # nearer as over groups within it: border 12, the frame's left line is W = 4 outside the box
    levels, _, frame = _listed_stack(chart, "Style/Style7StackOverNestedEnclosures")
    assert levels[1][0][0] - frame[0] == 4


def test_a_style_9_box_enclosing_a_group_stands_by_its_outer_edge(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: W further from the line than a stacked box
    levels, line, _ = _listed_stack(chart, "Style/Style9StackOverEnclosingBox")
    assert levels[1][0][0] - line == 23


def test_a_style_7_frame_over_a_row_over_a_column_keeps_its_whole_width(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: only a column right below each box brings the
    # frame's left line in to the boxes' reach
    levels, _, frame = _listed_stack(chart, "Style/Style7StackOverRowOverColumn")
    assert levels[1][0][0] - frame[0] == 6


def test_a_style_7_frame_round_a_box_wider_than_its_row_over_a_column_comes_w_nearer(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: with its frame left empty by the name above it, the stacked box is
    # wider than the row and column below it, so the frame's left line comes W = 4 nearer: 2 inside the box, not 6 out
    levels, _, frame = _listed_stack(chart, "Style/Style7WideBoxOverRowOverColumn")
    assert levels[1][0][0] - frame[0] == -2


def test_a_stack_over_stacks_is_measured_under_a_hairline_at_its_frames_outline(chart):
    # docs/rendering/columns.md#how-far-a-column-reaches: the top stack's frame is sized by the program's measure of the
    # column or text list below, which counts a stack whose boxes have stacks below a unit past its frame's right line
    scene, _ = _recipe_scene(chart, "Style/StackOverColumnOverStacksHairline")
    assert ((724, 85), (724, 627)) in scene.vertical() and ((498, 627), (498, 85)) in scene.vertical()
    scene, _ = _recipe_scene(chart, "Style/StackOverTextListOverStackHairline")
    assert ((643, 85), (643, 480)) in scene.vertical() and ((579, 480), (579, 85)) in scene.vertical()


def test_a_column_box_below_a_text_list_sets_a_style_9_frame_as_any_box(chart):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: the frame's right line W = 4 outside the column's box,
    # not a unit nearer for the list's border
    levels, _, frame = _listed_stack(chart, "Style/Style9StackOverTextListOverColumn")
    assert frame[-1] - levels[-1][0][2] == 4


def test_a_style_7_frame_over_a_text_list_over_a_column_is_no_wider_for_its_outline(chart):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: the frame's left line stays ⌊o/2⌋ = 2 inside the box
    levels, _, frame = _listed_stack(chart, "Style/Style7StackOverTextListOverColumn")
    assert frame[0] - levels[1][0][0] == 2


def test_a_style_9_box_over_a_text_list_keeps_it_clear_of_the_line(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: as over a column of one childless box, 4-wide
    # lines: the box stands 26 from the line
    levels, line, _ = _listed_stack(chart, "Style/Style9StackOverTextListWidePen")
    assert levels[1][0][0] - line == 26


def test_a_style_9_box_over_a_text_list_keeps_no_unit_under_a_pen_of_one(chart):
    # docs/rendering/lists-and-stacks.md#a-text-list-below
    levels, line, _ = _listed_stack(chart, "Style/Style9StackOverTextListPen1")
    assert levels[1][0][0] - line == 22


def test_a_style_9_frame_stays_by_its_boxes_as_a_lists_line_reaches_into_them(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: 6-wide lines, border 14: W − ⌊o/2⌋ = 4
    levels, _, frame = _listed_stack(chart, "Style/Style9StackOverTextListOfTwoWidePen")
    assert levels[1][0][0] - frame[0] == 4


def test_a_top_level_style_9_frame_goes_with_a_box_whose_only_group_it_encloses(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: border 1, the frame's left line W = 2 outside the
    # box's border line
    scene, _ = _recipe_scene(chart, "Style/TopStyle9StackOverEnclosure")
    xs = sorted({l[0][0] for l in scene.vertical()})
    assert xs[1] - xs[0] == 2


def test_a_top_level_text_list_over_an_enclosure_counts_no_further_unit(chart):
    # docs/rendering/page.md#centred: border 12, the enclosed box at 606 on a page 1224 wide, not 605
    _, levels = _recipe_scene(chart, "Style/TopTextListOverEnclosure")
    assert levels[-1][0][0] == 606


def test_a_top_level_style_9_frame_reaches_past_the_stack_below(chart):
    # docs/rendering/lists-and-stacks.md#a-style-9-stack-below: double border 4, the frame's outer line 12 left of the box
    scene, levels = _recipe_scene(chart, "Style/TopStyle9StackOverStyle9Stack")
    assert levels[0][0][0] - min(l[0][0] for l in scene.vertical()) == 12


def _top_frame(chart, name):
    """A generated chart's top box and the x of its long vertical lines, relative to the box's left."""
    scene, levels = _recipe_scene(chart, name)
    root = levels[0][0]
    return root, sorted({l[0][0] - root[0] for l in scene.vertical() if abs(l[0][1] - l[1][1]) > 40})


def test_a_top_level_style_7_frame_over_a_style_9_stack_is_as_over_a_column(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: border 12, the left line a unit inside the box
    _, xs = _top_frame(chart, "Style/TopStyle7StackOverStyle9Stack")
    assert xs[0] == 1


def test_a_top_level_style_7_frame_reaches_past_the_stack_below(chart):
    # docs/rendering/lists-and-stacks.md#a-style-9-stack-below: border 12, 4 left of the box
    _, xs = _top_frame(chart, "Style/TopStyle7StackOverStyle9StackOfOne")
    assert xs[0] == -4


def test_a_hairline_style_7_frame_counts_the_frame_below_at_its_line(chart):
    # docs/rendering/lists-and-stacks.md#a-style-9-stack-below: the right lines a unit apart, not 2
    _, xs = _top_frame(chart, "Style/TopStyle7StackOverStyle9StackHairline")
    assert xs[-1] - xs[-2] == 1


def test_a_hairline_style_7_frame_over_a_list_over_a_column_is_a_unit_wider(chart):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: the left line at the box's rectangle
    _, xs = _top_frame(chart, "Style/TopStyle7StackOverTextListOverColumnHairline")
    assert xs[0] == 0


def test_a_stacked_box_counts_a_wide_list_line_where_it_packs(chart):
    # docs/rendering/lists-and-stacks.md#a-text-list-below: border 14, 12-wide lines: the frame 6 left of the box
    scene, levels = _recipe_scene(chart, "Style/StackOverTextListOfTwoWidePen")
    assert levels[1][0][0] - min(l[0][0] for l in scene.vertical()) == 6


def test_a_list_line_counts_at_its_reach_toward_a_box_without_a_border(chart):
    # docs/rendering/columns.md#how-far-a-line-reaches: the stacked box at 558, not 559
    _, levels = _recipe_scene(chart, "Style/Style7StackOverTextListNoBorderWidePen")
    assert levels[1][0][0] == 558


def test_a_wide_style_7_line_counts_for_centring(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: the parent at 620, not 621
    _, levels = _recipe_scene(chart, "Style/Style7StackLineWidePen")
    assert levels[0][0][0] == 620


def test_a_top_level_style_9_box_over_a_row_frames_at_the_box_below(chart):
    # docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: 8-wide lines, no border: the root at 608
    _, levels = _recipe_scene(chart, "Style/TopStyle9StackOverRowWidePen")
    assert levels[0][0][0] == 608


def test_a_column_line_below_its_last_box_counts_toward_a_packed_box_as_above_it(chart):
    # docs/rendering/columns.md#how-far-a-line-reaches: the frame's left line 8 left of the row's box, not 9
    scene, levels = _recipe_scene(chart, "Style/TopStyle9StackOverRowOverColumnOfTwo")
    assert levels[1][0][0] - min(l[0][0] for l in scene.vertical()) == 8


def test_a_column_line_reaching_just_to_its_box_is_not_behind_it(chart):
    # docs/rendering/columns.md#overhang: 6-wide lines, border 14: nothing kept, the frame 8 left of the row's box
    scene, levels = _recipe_scene(chart, "Style/ColumnBelowNotBehindItsBox")
    assert levels[1][0][0] - min(l[0][0] for l in scene.vertical()) == 8


def test_space_kept_beyond_a_line_is_counted_from_what_is_below_the_box(chart):
    # docs/rendering/columns.md#overhang: 8-wide lines, border 14: the frame 12 left of the row's box, not 13
    scene, levels = _recipe_scene(chart, "Style/ColumnBelowBehindItsBox")
    assert levels[1][0][0] - min(l[0][0] for l in scene.vertical()) == 12


def test_a_top_level_column_is_centred_on_the_programs_measure(chart):
    # docs/rendering/columns.md#how-far-a-column-reaches: border 12, the root's fill at 594, not 595
    _, levels = _recipe_scene(chart, "Style/TopColumnOverStyle9Stack")
    assert levels[0][0][0] == 594


def test_a_top_level_text_list_is_centred_on_the_programs_measure(chart):
    # docs/rendering/columns.md#how-far-a-column-reaches: border 1, the stacked box at 618
    _, levels = _recipe_scene(chart, "Style/TopTextListOverStyle9Stack")
    assert levels[-1][0][0] == 618


def test_an_uncentred_top_level_column_starts_at_the_programs_measure(chart):
    # docs/rendering/columns.md#how-far-a-column-reaches: 8-wide lines, the root at 30, not 22
    _, levels = _recipe_scene(chart, "Style/TopColumnOverStyle9StackWidePen")
    assert levels[0][0][0] == 30


def test_a_row_of_one_below_a_top_level_box_is_measured_as_its_box(chart):
    # docs/rendering/columns.md#how-far-a-column-reaches: border 14, 8-wide lines: the root's fill at 593, not 591
    _, levels = _recipe_scene(chart, "Style/TopColumnOverRowWidePen")
    assert levels[0][0][0] == 593


def test_an_enclosed_hairline_runs_across_the_frame(chart):
    # docs/rendering/lists-and-stacks.md#enclosed-stack-style-19: the column below the enclosed box reaches 6 past W
    # inside the frame, so the hairline runs 3 outside the parent's rectangle (its outline less 4) each side
    scene, _ = _recipe_scene(chart, "Style/EnclosedHairlineFrame")
    hairlines = [line for line, pen in zip(scene.lines, scene.line_pens) if pen["width"] == 1]
    assert hairlines == [((406, 292), (596, 292))]


def _style33_scene(chart, data, edits):
    """The program's picture of a chart with its group 2 set to the Org Plus style 33, or None if it refuses it."""
    verdict = chart.open(mutate.edit(data, list(edits) + ["set=0x0042#2:12:u16=33"]), metafile=True)
    return Scene.of(verdict) if verdict.accepted else None


def test_a_style33_divider_is_drawn_in_the_groups_pen_below_the_rows_height(chart):
    # docs/rendering/lists-and-stacks.md#style-33: the enclosing box's own part is the row's height, and the divider
    # runs where 19's hairline would, in the group's 2-wide pen
    recipe = next(r for r in generate.RECIPES if r.name == "Style/EnclosedHairlineFrame")
    scene = _style33_scene(chart, generate._base(recipe), recipe.edits)
    assert (405, 231, 597, 280) in scene.boxes
    dividers = [(line, pen["width"]) for line, pen in zip(scene.lines, scene.line_pens) if line[0][1] == line[1][1] == 292]
    assert dividers == [(((406, 292), (596, 292)), 2)]


@pytest.mark.parametrize("name, boxes", [
    ("NestedEnclosuresWidenRoot", [(580, 185, 643, 234), (580, 238, 643, 287), (580, 290, 614, 323), (593, 86, 629, 137),
                                   (606, 368, 642, 419)]),
    ("EnclosedLeafInColumn", [(575, 89, 617, 146), (590, 257, 616, 282), (602, 198, 644, 247), (615, 334, 657, 391)]),
])
def test_a_style33_group_of_one_box_takes_a_stray_link_and_is_laid_out_again(chart, name, boxes):
    # docs/rendering/groups.md#slips-the-program-makes: the column routine writes a link past the group's one box into
    # its block's header, clearing the group's style, and fails to find the group the link names; the open lays the
    # group out again as a row and accepts the chart
    recipe = next(r for r in generate.RECIPES if r.name == "Style/" + name)
    scene = _style33_scene(chart, generate._base(recipe), recipe.edits)
    assert scene is not None and sorted(scene.boxes) == boxes


@pytest.mark.parametrize("encloser, beside, enclosed, accepted", [
    (1, 1, 1, True), (1, 2, 5, False), (0, 1, 0, False), (0, 3, 1, True), (0, 0, 0, True)])
def test_the_program_refuses_a_style33_encloser_shorter_than_its_row(chart, encloser, beside, enclosed, accepted):
    # docs/rendering/lists-and-stacks.md#style-33: refused when a box beside the encloser is taller than it, or when an
    # empty encloser's enclosed boxes are empty too beside a box with text. The counts are lines of text.
    texts = {i: ["x"] * n for i, n in ((1, 1), (2, encloser), (3, beside), (4, enclosed)) if n}
    edits = ["set=0x0042#*:12:u16=2", "set=0x0042#0:12:u16=0", "set=0x0042#1:12:u16=0"]
    assert (_style33_scene(chart, trees.build([[[]], []], texts=texts), edits) is not None) == accepted


@pytest.mark.parametrize("style, last, others", [(24, 624, [547]), (32, 547, [624])])
def test_an_ordinary_group_in_a_chain_style_draws_its_last_box_on_its_parent(chart, style, last, others):
    # docs/format/layout-styles.md#an-assistant-style-on-an-ordinary-group: the last box is taken for the silent
    # position, drawn on the parent's rectangle, and the others chain beside it at its height
    data = mutate.edit(trees.build([[], []], texts={1: ["B1"], 2: ["B2"], 3: ["B3"]}),
                       ["set=0x0042#*:12:u16=0", f"set=0x0042#1:12:u16={style}"])
    scene = Scene.of(chart.open(data, metafile=True))
    tops = {t.text: t for t in scene.texts if t.text.startswith("B")}
    assert tops["B1"].x == tops["B3"].x and tops["B1"].y == tops["B3"].y == tops["B2"].y
    assert sorted(b[0] for b in scene.boxes) == sorted([last] + others)


@pytest.mark.parametrize("style", [24, 26, 32])
def test_an_ordinary_group_in_a_chain_style_is_saved_as_assistants(chart, style):
    # docs/format/layout-styles.md#an-assistant-style-on-an-ordinary-group: the save writes every box of the group as
    # an assistant (0x0041 offset 12 the group's count, 0x0051 offset 2 type 2), with no silent position, and keeps the
    # style
    data = mutate.edit(trees.build([[], [], []], texts={1: ["B1"], 2: ["B2"], 3: ["B3"], 4: ["B4"]}),
                       ["set=0x0042#*:12:u16=0", f"set=0x0042#1:12:u16={style}"])
    saved = opx.parse(chart.open(data, save=True).saved)
    groups = [(_u16(r, 10), _u16(r, 12)) for r in saved.records() if r.id == 0x0041]
    types = [_u16(r, 2) for r in saved.records() if r.id == 0x0051]
    styles = [_u16(r, 12) for r in saved.records() if r.id == 0x0042]
    assert (groups, types, styles) == ([(1, 0), (3, 3)], [0, 2, 2, 2], [0, style])


@pytest.mark.parametrize("name, boxes", [
    ("OrgPlus26OnOrdinaryGroup", [(504, 86, 560, 170), (584, 86, 640, 137), (664, 86, 720, 170)]),
    ("OrgPlus24OnBoxAlone", [(504, 183, 560, 267), (584, 86, 640, 137), (584, 183, 640, 267), (664, 183, 720, 267)]),
    ("OrgPlus32OnBoxAlone", [(532, 183, 588, 267), (556, 183, 612, 267), (584, 86, 640, 137), (636, 183, 692, 267)]),
])
def test_a_chain_style_reads_past_the_entries_of_its_group(chart, name, boxes):
    # docs/format/layout-styles.md#an-assistant-style-on-an-ordinary-group: with no box before the one it needs, the
    # row routine reads the block where that box would be; for 32 the entry before the first starts at the header's
    # last dword, so what trails the chain is the header's depth, and the boxes below overlap
    with open(os.path.join(GENERATED, "Style", name + ".opx"), "rb") as f:
        verdict = chart.open(f.read(), metafile=True)
    assert verdict.accepted and sorted(Scene.of(verdict).boxes) == boxes


def test_a_wide_encloser_in_a_column_lets_the_boxes_stand_nearer(chart):
    # docs/rendering/columns.md#when-the-boxes-are-nearer: its enclosure stays inside it, k < W, so the boxes stand
    # 22 from the line, not 23
    scene, _ = _recipe_scene(chart, "Style/EnclosedInColumnNearer")
    assert (487, 216, 796, 298) in scene.boxes
    assert ((465, 257), (465, 556)) in scene.vertical()


def test_an_enclosure_reaching_an_odd_k_past_the_frame_stands_a_unit_left_of_its_middle(chart):
    # docs/rendering/lists-and-stacks.md#across-1: F 315, k 3, R 106, x 8: the box's rectangle −3 + 8 + 102 = 107 from
    # the frame's left, at 593 where centring the enclosure in the box would put it at 594
    scene, _ = _recipe_scene(chart, "Style/EnclosedOddReach")
    assert (593, 319, 647, 385) in scene.boxes


def test_a_hung_line_clears_a_style33_group_by_the_gap(chart):
    # docs/rendering/lists-and-stacks.md#style-33: in a style 12 column the line stands 22 left of the enclosure's
    # group, k left of its frame: 36 from the encloser's outline at 605
    recipe = next(r for r in generate.RECIPES if r.name == "Style/EnclosedInHungColumn")
    scene = _style33_scene(chart, generate._base(recipe), recipe.edits)
    assert (605, 183, 641, 232) in scene.boxes
    assert ((569, 160), (569, 207)) in scene.vertical()


def test_nested_enclosures_without_a_border_leave_the_root_its_width(chart):
    # docs/rendering/box-size.md: both enclosing boxes are 59 wide, neither narrower, so the root keeps its 34
    scene, _ = _recipe_scene(chart, "Style/NestedEnclosuresNoBorder")
    assert (594, 85, 628, 134) in scene.boxes
    assert (582, 178, 641, 227) in scene.boxes


def test_a_stacked_box_enclosing_by_style33_is_as_wide_as_the_boxes_it_encloses(chart):
    # docs/rendering/lists-and-stacks.md#style-33: the stacked box is 61 wide, as the box it encloses, against an
    # enclosure of 65, and the root keeps its 34; the enclosed box, enclosing by style 19, is drawn round its own part
    recipe = next(r for r in generate.RECIPES if r.name == "Style/NestedEnclosuresWidenRoot")
    scene = _style33_scene(chart, generate._base(recipe), recipe.edits)
    assert (593, 86, 629, 137) in scene.boxes
    assert (580, 185, 643, 234) in scene.boxes
    assert (580, 238, 643, 287) in scene.boxes
    assert not [t for t in scene.texts if t.text == "x" and 238 < t.y < 287]


def test_a_column_keeps_clear_behind_a_style33_enclosure_from_its_group(chart):
    # docs/rendering/lists-and-stacks.md#style-33: the chart is centred on an outline 7 further left than the enclosed
    # box's, a unit inside the group's left, under border 14
    recipe = next(r for r in generate.RECIPES if r.name == "Style/EnclosedLeafInColumn")
    scene = _style33_scene(chart, generate._base(recipe), recipe.edits)
    assert (575, 89, 617, 146) in scene.boxes
    assert (602, 198, 644, 247) in scene.boxes


def test_an_enclosed_encloser_counts_from_its_rectangles_left(chart):
    # docs/rendering/lists-and-stacks.md#enclosed-stack-style-19: beside a box whose subtree reaches 4 past the floor,
    # the stacked box is 46 wide where counting the encloser W each side would make it 42
    scene, _ = _recipe_scene(chart, "Style/EnclosedEncloserBesideSubtree")
    assert (587, 192, 637, 241) in scene.boxes


def test_an_enclosure_first_measured_before_its_boxes_share_widens_the_root(chart):
    # docs/rendering/box-size.md#stacked-boxes: measured while the enclosed boxes are 42 and 34 wide, lined up on the
    # left, the stacked box is 54 wide, which the root keeps; laid out again with them both 42, it is 50
    scene, _ = _recipe_scene(chart, "Style/EnclosureFirstMeasureWidensRoot")
    assert (583, 87, 641, 140) in scene.boxes
    assert (585, 192, 639, 241) in scene.boxes


def test_a_column_below_a_box_its_stack_widens_is_laid_out_again(chart):
    # docs/rendering/lists-and-stacks.md#the-boxes: the stacked box widened from 34 to 42 has its column's line
    # ⌊42/8⌋ = 5 inside it, at 569; the frame is the measure of the stack, its lines at 562 and 661
    scene, _ = _recipe_scene(chart, "Style/StackedEncloserBesideColumn")
    assert (564, 355, 606, 388) in scene.boxes
    assert ((569, 386), (569, 460)) in scene.vertical()
    assert ((562, 188), (661, 188)) in scene.horizontal()


def test_a_hairline_frame_round_a_stack_counts_it_at_its_right_line(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: the innermost frame's column box reaches to 642, its frame's right
    # line; each frame stands 1 outside the one within it
    scene, _ = _recipe_scene(chart, "Style/HairlineStackInStack")
    assert (607, 414, 642, 464) in scene.boxes
    for line in (((579, 180), (644, 180)), ((580, 258), (643, 258)), ((581, 336), (642, 336))):
        assert line in scene.horizontal()


def test_a_hairline_enclosure_is_measured_at_its_outline(chart):
    # docs/rendering/lists-and-stacks.md#exceptions: the enclosing box and its stack-mate both stand from 594, the
    # encloser's hairline outline a unit outside it
    scene, _ = _recipe_scene(chart, "Style/HairlineEncloserInStack")
    assert (593, 181, 630, 230) in scene.boxes
    assert (594, 334, 630, 367) in scene.boxes


def test_a_top_column_keeps_clear_to_a_unit_inside_a_hung_columns_measure(chart):
    # docs/rendering/columns.md#overhang: no border, 4-wide pens, anchored left. The hung column's measure is its
    # box's column's reach, 48, less the gap and half the pen, 24; the chart keeps clear to a unit inside it less the
    # gap and half the pen again, so the hung line is at 28
    scene, _ = _recipe_scene(chart, "Style/TopColumnOverHungColumnOverColumnOfOne")
    assert (48, 85, 82, 134) in scene.boxes
    assert ((28, 156), (28, 202)) in scene.vertical()
    # a hung box over a column of two counts where the column reaches, 2 right of its own edge at 46
    scene, _ = _recipe_scene(chart, "Style/TopColumnOverHungColumnOverColumn")
    assert (46, 178, 80, 227) in scene.boxes
    assert ((26, 156), (26, 202)) in scene.vertical()


def test_a_top_column_keeps_clear_of_what_is_below_a_mirrored_hung_box(chart):
    # docs/rendering/columns.md#overhang: border 14, 8-wide pens, anchored left: the column below the style 22 box
    # reaches 2 further left than the boxes, and the chart keeps clear to a unit inside it
    scene, _ = _recipe_scene(chart, "Style/TopColumnOverMirroredHungColumnOverColumn")
    assert (32, 89, 74, 146) in scene.boxes


def test_a_top_text_list_of_one_box_counts_a_unit_narrower_towards_the_pages(chart):
    # docs/rendering/page.md#centred: its outline from the line is 80 with the unit right, yet it fits on a page 1,144
    # wide, which leaves 80 between the margins: one page, the title wrapped and the stacked box at 46, 294
    scene, _ = _recipe_scene(chart, "Style/TopTextListOnANarrowPage")
    assert scene.boxes == [(46, 294, 80, 327)]


def test_a_connector_leaves_a_box_enclosing_a_group_from_its_own_part(chart):
    # docs/rendering/connectors.md#where-an-end-leaves-its-box: the enclosing box's outline runs 221 to 390, its own
    # part to 303; a left end leaves at 262, the middle of its own part, and a bottom end at 303
    scene, _ = _recipe_scene(chart, "Connector/EnclosedLeftToLeft")
    assert any(line == ((465, 262), (467, 262)) for line in scene.horizontal())
    scene, _ = _recipe_scene(chart, "Connector/EnclosedBottomToLeft")
    assert ((611, 303), (611, 305)) in scene.vertical()


def test_a_side_stub_clears_the_start_box_when_the_side_end_is_within_it(chart):
    # docs/rendering/connectors.md#a-top-or-bottom-with-a-side: the enclosed box's left end, 485, is within the box
    # below's outline, 483 to 740, so the route runs down the second offset beyond that box, at 465, not 467
    scene, _ = _recipe_scene(chart, "Connector/EnclosedBottomToLeft")
    assert any(a[0] == b[0] == 465 for a, b in scene.vertical())
    assert not any(a[0] == b[0] == 467 for a, b in scene.vertical())


def test_a_fours_box_right_of_the_second_line_clears_it_as_far_down_as_the_first_runs(chart):
    # docs/rendering/columns.md#fours-style-4: the second line runs only to the first row, the first to the second;
    # the box right of the second line, whose subtree reaches 444 left of it, stands so that subtree is 23 right of
    # the second line at 2274
    recipe = next(r for r in generate.RECIPES if r.name == "Style/FoursOuterColumnClearsSecondLine")
    picture = goldens.layout(chart, mutate.edit(generate._base(recipe), list(recipe.edits)))
    boxes = [tuple(b[:4]) for b in picture["boxes"]]
    assert (2741, 216, 2998, 333) in boxes
    assert (2297, 379, 2554, 496) in boxes


def _recipe_layout(chart, name):
    """The program's printed picture of a generated sample's recipe, as goldens records it."""
    recipe = next(r for r in generate.RECIPES if r.name == name)
    return goldens.layout(chart, mutate.edit(generate._base(recipe), list(recipe.edits)))


def _lines(picture):
    return {tuple(sorted((tuple(a), tuple(b)))) for a, b, *_ in picture["lines"]}


def test_lines_outside_the_template_markers_stand_above_and_below_the_frame(chart):
    # docs/rendering/text.md#lines-outside-the-markers: Name before 04 stands above the root's frame (119 to 170),
    # Title between the markers in it, Comment1 from 05 below it; the stem leaves the frame's bottom
    picture = _recipe_layout(chart, "Text/MarkersFrame")
    assert [566, 119, 659, 170] in [b[:4] for b in picture["boxes"]]
    assert {(t[2], t[1]) for t in picture["texts"]} >= {("Boss", 110), ("Chief", 153), ("Notes", 196)}
    assert ((612, 170), (612, 226)) in _lines(picture)


def test_pairs_meet_their_row_at_its_highest_middle(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the left box's frame (249 to 300) is lower than the right's
    # (216 to 267), its name standing above it; the pairs line meets both at the right's middle, 241
    picture = _recipe_layout(chart, "Style/MarkersPairsMeetHighestMiddle")
    assert {((589, 241), (612, 241)), ((612, 241), (635, 241))} <= _lines(picture)


def test_a_column_line_starts_below_its_parents_lines_under_the_frame(chart):
    # docs/rendering/text.md#lines-outside-the-markers: two lines below the root's frame (bottom 170) with text, the
    # column's line on the left starts below them, at 236
    picture = _recipe_layout(chart, "Style/MarkersColumnPassesLinesBelow")
    assert ((560, 236), (560, 340)) in _lines(picture)


def test_a_style_16_line_starts_at_the_frame_when_no_odd_line_below_it_shows_text(chart):
    # docs/rendering/text.md#lines-outside-the-markers: below the frame "Note" (an even number of lines from 05's) and
    # an empty Comment2 (odd); a line on the box's right counts the odd ones (0x421C7C), so it starts at the frame, 170
    picture = _recipe_layout(chart, "Style/MarkersOrgPlus16StartsAtFrame")
    assert ((663, 170), (663, 307)) in _lines(picture)


def test_an_enclosing_box_gives_the_levels_above_its_width_as_an_ordinary_box(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the enclosing box shows nothing between its markers and is
    # drawn as an empty box, 182 wide, but its name "B2" is all it would show as an ordinary box: the root stays 92
    picture = _recipe_layout(chart, "Style/MarkersEncloserGivesOrdinaryWidth")
    boxes = [b[:4] for b in picture["boxes"]]
    assert [566, 119, 658, 170] in boxes and [463, 249, 645, 285] in boxes


def test_a_connectors_heads_change_ends_when_its_start_is_the_outer_of_two_alike(chart):
    # docs/rendering/connectors.md#before-routing: two bottoms, the start's (254) the lower: the head stored at the start
    # is drawn at the other end's box, 221
    picture = _recipe_layout(chart, "Connector/MarkersHeadsSwapped")
    assert [[[726, 221], [731, 229], [721, 229]]] == picture["polygons"]


def test_a_connector_goes_round_above_when_its_end_is_higher(chart):
    # docs/rendering/connectors.md#two-sides: from the left of a box whose frame's middle is 261 to the right of one
    # whose middle is 228: round above both, the middle offset (18) and the taken side's 4 above the higher, 170
    picture = _recipe_layout(chart, "Connector/MarkersRoundAbove")
    assert any(a[1] == b[1] == 148 and abs(a[0] - b[0]) > 400 for a, b in _lines(picture))


def test_an_anchored_shape_follows_the_whole_box_with_its_outside_lines(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the box's frame is 86 to 137 with three lines below it; the
    # anchored line is centred on the whole box, 50 lower than on the frame
    picture = _recipe_layout(chart, "Draw/MarkersAnchoredLine")
    assert ((201, 117), (501, 267)) in _lines(picture)


def test_a_wrapping_line_outside_the_markers_wraps_across_the_box(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the name above the frame wraps at the box's width less 1, not
    # within the octagon's insets, and the octagon is sized from the frame's one line
    picture = _recipe_layout(chart, "Text/MarkersWrapOutside")
    assert {(t[2], t[0], t[1]) for t in picture["texts"]} >= {("The quick", 550, 110), ("brown fox", 550, 143)}
    assert [[542, 230], [554, 218], [670, 218], [682, 230], [682, 269], [670, 281], [554, 281], [542, 269], [542, 230]] in picture["polygons"]


def test_a_chain_of_assistants_links_at_each_boxs_whole_middle(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the frames are 86 to 137 with a line below; the links are at the
    # middle of the whole box, 128, and the stem from the silent position still leaves the root's frame
    picture = _recipe_layout(chart, "Style/MarkersChainLinksWholeMiddle")
    assert ((799, 128), (823, 128)) in _lines(picture)


def test_a_stacked_box_with_nothing_between_its_markers_is_placed_from_values_never_set(chart):
    # docs/rendering/text.md#lines-outside-the-markers: both markers on one line leave a stacked box no lines; the
    # program then draws it to a bottom it never computed, here an address
    data = mutate.edit(open(os.path.join(REPO, "Samples/Generated/Style/StackOverNestedTextList.opx"), "rb").read(),
                       ["truncate=0x0023#*:10", "extend=0x0023#*:0100060504010106010206010306" + "00"])
    picture = goldens.layout(chart, data)
    assert any(b[3] > 1_000_000 for b in picture["boxes"])


def test_a_line_after_a_column_beside_its_parent_in_the_same_run_passes_the_lines_below(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the first box's group is a column, which sets the row routine's
    # flag (0x42360B) for the rest of its run; the third box's stem starts below its line under the frame, at 300,
    # and the second's, with no text there, at its frame, 267
    picture = _recipe_layout(chart, "Style/MarkersStemAfterSideColumn")
    assert ((766, 300), (766, 323)) in _lines(picture)
    assert ((580, 267), (580, 323)) in _lines(picture)


def test_pairs_before_their_last_row_hang_each_boxs_groups_from_that_box(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the column routine hands the row routine one box at a time
    # before the last row, so the second box's group hangs from its own frame (234 + 23), not its row's lower first box
    picture = _recipe_layout(chart, "Style/MarkersPairsHangFromOwnBox")
    assert ((661, 234), (661, 257)) in _lines(picture)


def test_a_row_is_packed_from_its_joining_line_down_to_its_runs_lowest_box(chart):
    # docs/rendering/text.md#lines-outside-the-markers: the row below N7 hangs from N7's lines under its frame, its
    # joining line at 420, above the bottom of N6 (428) beside it at the same level: the row stands 24 right of N6
    picture = _recipe_layout(chart, "Style/MarkersRowPackedFromJoiningLine")
    assert [600, 443, 670, 494] in [b[:4] for b in picture["boxes"]]
    # with the joining line at 453, below N6 but above the line under N5's frame (461), N6 still counts down to 461
    picture = _recipe_layout(chart, "Style/MarkersRowPackedToRunBottom")
    assert [600, 476, 670, 527] in [b[:4] for b in picture["boxes"]]


def test_fields_on_a_line_outside_the_frame_have_a_gap_after_the_first_only(chart):
    # docs/rendering/text.md#several-fields-on-a-line: 0x42A5D6 gives a line outside the markers gaps of 1 after its
    # first field and 0 after its second; the shares are the inset width less the gaps, the outer ones taking the insets
    def texts(name):
        picture = _recipe_layout(chart, name)
        return picture["boxes"][0][:4], {t[2]: t[0] for t in picture["texts"]}
    box, x = texts("Text/MarkersFourFieldsOutside")
    assert box == [322, 86, 902, 113]  # 4 × 140 + gaps 1, 0, 1 + insets 16, and the border
    assert [x["Widermm"], x["Narrowishx"], x["Comment1"], x["iiiimm"]] == [337, 472, 613, 792]
    box, x = texts("Text/MarkersThreeFieldsOutside")
    assert [x["Name"], x["Title"], x["Comment1"]] == [431, 585, 685]
    # a field above the frame leaves the gaps of the frame's line alone
    box, x = texts("Text/MarkersFieldAboveFieldsInFrame")
    assert box == [326, 119, 898, 170]
    assert [x["abcx"], x["Comment1mm"], x["Comment1"]] == [397, 520, 728]


# .ORG import (docs/format/org.md)

from orgharness import orgfile  # noqa: E402

ORG_NAME = "C:\\CHART.ORG"
ORG_SHOWN = {0x2E: "1", 7: "1", 8: "1", 9: "1", 0x12: "1"}  # fields 0-3 shown; amounts need no recalculating


class _SkipConversion:
    """Skip the edition conversion OEMOpenChart runs after every import (its call at 0x4B3E11), to see what the
    .ORG reader itself built."""

    def start(self, emu):
        self.old = emu.read(0x4B3E11, 5)
        emu.write(0x4B3E11, b"\x31\xc0\x90\x90\x90")  # xor eax, eax

    def stop(self, emu):
        emu.write(0x4B3E11, self.old)


def _org_import(chart, items=None, records=(), version="400", raw=False):
    data = orgfile.build({**ORG_SHOWN, **(items or {})}, records, version)
    verdict = chart.open(data, name=ORG_NAME, probes=[_SkipConversion()] if raw else [])
    assert verdict.error is None
    return verdict, opx.parse(chart.save())


def _org_texts(saved):
    return [bytes(r.payload[:-1]).decode("cp1252") for r in saved.find(0x0060)]


def _u16(item, offset):
    return struct.unpack_from("<H", item.payload, offset)[0]


def _u32(item, offset):
    return struct.unpack_from("<I", item.payload, offset)[0]


_ORG_TREE = [orgfile.record({1: 1}, ["Ann", "", "Chief"]), orgfile.record({1: 2, 2: 1}, ["Bob"]),
             orgfile.record({1: 3, 2: 1}, ["Cy"]), orgfile.record({1: 4, 2: 2}, ["Di"])]


@pytest.mark.parametrize("version, accepted", [("300", True), ("400", True), ("499", True), ("299", False),
                                               ("401", False), ("abc", False)])
def test_org_versions(chart, version, accepted):
    # Only 300, 400 and 499 are read; any other gets "Invalid file format".
    data = orgfile.build(ORG_SHOWN, _ORG_TREE, "400")
    data = b"ORG\x00" + version.encode() + b"\x00" + data[8:]
    verdict = chart.open(data, name=ORG_NAME)
    refused = any("Invalid file format" in m for m in verdict.shown)
    assert refused != accepted


def test_org_signature_is_matched_in_any_case(chart):
    data = b"org" + orgfile.build(ORG_SHOWN, _ORG_TREE)[3:]
    verdict = chart.open(data, name=ORG_NAME)
    assert not any("Invalid file format" in m for m in verdict.shown)
    assert "Ann" in _org_texts(opx.parse(chart.save()))


@pytest.mark.parametrize("version", ["300", "400", "499"])
def test_org_records_build_the_tree_from_manager_ids(chart, version):
    _, saved = _org_import(chart, records=_ORG_TREE, version=version)
    assert [_u16(g, 10) for g in saved.find(0x0041)] == [1, 2, 1]  # Ann; Bob and Cy; Di
    assert {"Ann", "Chief", "Bob", "Cy", "Di"} <= set(_org_texts(saved))


def test_org_text_is_code_page_437_and_field_names_lose_their_brackets(chart):
    # A nameless field that has text is called "Untitled" and chr(0x30 + k), k its place among the nameless fields:
    # line 2 fills field 1, the first; line 1 fills field 6, the sixth; the amount field 12, the twelfth ("<").
    record = orgfile.record({1: 1}, ["Caf\u00e9 \u00a35", "L1", "L2"], ["5"])
    _, saved = _org_import(chart, {0xB4: "<N\u00e4me>"}, [record], raw=True)
    assert _org_texts(saved)[:4] == ["N\u00e4me", "Untitled1", "Untitled6", "Untitled<"]
    assert "Caf\u00e9 \u00a35" in _org_texts(saved)


def test_org_box_kind_line_and_box_style_fields(chart):
    rec = orgfile.record
    _, saved = _org_import(chart, records=[
        rec({1: 1}), rec({1: 2, 2: 1, 5: 2}), rec({1: 3, 2: 1, 6: 2, 7: 6, 8: 1}), rec({1: 4, 2: 1, 6: 1, 7: 7}),
        rec({1: 5, 2: 1, 5: 1})], raw=True)
    boxes = saved.find(0x0051)
    assert [_u16(b, 2) for b in boxes].count(2) == 1  # an assistant
    assert sum(1 for b in boxes if _u16(b, 6)) == 1  # a hidden box
    borders = saved.find(0x0053)
    shadows = [_u16(s, 2) for s in saved.find(0x0092)]
    assert 1 in shadows  # field 7 = 6, with field 8 set: a drop shadow
    assert all(_u16(b, 2) != 0 for b in borders)  # field 7 = 7 without field 8 leaves the border
    lines = {_u16(l, 6): _u16(l, 2) for l in saved.find(0x0056) if _u16(l, 6) != 0}
    assert 3 in lines.values()  # field 6 = 2: a dotted drop
    assert 0 in lines.values()  # field 6 = 0: a drop with no line


@pytest.mark.parametrize("code, style", [(1, 1), (2, 5), (3, 6), (4, 2), (5, 3), (6, 4), (7, 0)])
def test_org_group_style_codes(chart, code, style):
    rec = orgfile.record
    _, saved = _org_import(chart, records=[rec({1: 1}), rec({1: 2, 2: 1, 12: code, 13: 1}), rec({1: 3, 2: 2}),
                                           rec({1: 4, 2: 2})], raw=True)
    assert [_u16(g, 12) for g in saved.find(0x0042)] == [0, 0, style]


@pytest.mark.parametrize("code, above, lowest", [(1, 0, 1), (4, 0, 2), (7, 2, 2), (8, 2, 5), (12, 3, 6), (13, 4, 2)])
def test_org_lowest_level_style_codes(chart, code, above, lowest):
    _, saved = _org_import(chart, {0x0F: str(code)}, _ORG_TREE + [orgfile.record({1: 5, 2: 4})], raw=True)
    assert [_u16(g, 12) for g in saved.find(0x0042)] == [0, 0, above, lowest]


def test_org_font_styles_by_field(chart):
    # Item 0x70's digits style the name, the title and the other fields: 1 bold, 2 underline, 3 italic.
    _, saved = _org_import(chart, {0x70: "123"}, [orgfile.record({1: 1}, ["N", "", "T", "", "O"])], raw=True)
    styles = []
    for item, _ in saved.root.walk():
        if item.id == 0x0060 and item.payload[:-1] in (b"N", b"T", b"O"):
            styles.append(item.payload[:-1].decode())
        elif item.id == 0x0061 and _u16(item, 0) == 1:
            styles.append(struct.unpack_from("<I", item.payload, 2)[0])
    assert styles[styles.index("N"):] == ["N", 1, "T", 4, "O", 2]


def test_org_line_ending_in_bracket_takes_the_next_line_over_the_bracket(chart):
    # The join writes its NUL one byte late, which a following empty line shows: "T[" stays "T[".
    _, saved = _org_import(chart, records=[orgfile.record({1: 1}, ["Ann[", "Lee", "T[", "", "X"])], raw=True)
    texts = _org_texts(saved)
    assert "AnnLee" in texts and "Lee" in texts and "T[" in texts


def test_org_marker_lines(chart):
    # "#S" and a first ")" are blanked; 0xED is compared sign-extended, so it never blanks the record.
    _, saved = _org_import(chart, records=[orgfile.record({1: 1}, ["\u03c6x", "", "#S", "", ")p", "", "#x"])], raw=True)
    texts = _org_texts(saved)
    assert "?x" in texts and "#x" in texts and "#S" not in texts and ")p" not in texts


def test_org_gaps_and_printer_edge(chart):
    _, raw = _org_import(chart, {0x0C: "1", 0x0E: "1"}, _ORG_TREE, raw=True)
    assert [_u16(b, 10) for b in raw.find(0x0054)][:1] == [11]  # item 0xC halves the gaps
    _, converted = _org_import(chart, {0x0C: "1", 0x0E: "1"}, _ORG_TREE)
    assert [_u16(b, 10) for b in converted.find(0x0054)][:1] == [22]  # which the conversion puts back
    assert struct.unpack_from("<I", converted.find(0x0022)[0].payload, 28)[0] == 36  # item 0xE: an edge of 36


def test_org_conversion_keeps_only_the_shown_fields_text(chart):
    # Every import is converted: the program asks to "Change the arrangement of fields in boxes", keeps the text of
    # the fields the boxes show and renames the first four Name, Title, Comment 1 and Comment 2.
    rec = [orgfile.record({1: 1}, ["Ann", "Odd", "Chief"])]
    verdict = chart.open(orgfile.build({0x2E: "1", 7: "1"}, rec), name=ORG_NAME)
    assert any("Change the arrangement of fields in boxes" in m for m in verdict.shown)
    texts = _org_texts(opx.parse(chart.save()))
    assert "Ann" in texts and "Odd" not in texts and "Chief" not in texts and "Name" in texts


@pytest.mark.parametrize("items, shown", [({}, "1234568"), ({0x3B: "2"}, "1234567.89"), ({0x35: "1"}, "$1234568"),
                                          ({0x4B: "1", 0x3B: "1"}, "1,234,567.9")])
def test_org_amount_formats(chart, items, shown):
    # Items 0x3B-0x40 give each amount's decimal places, 0x35-0x3A a currency sign, 0x4B thousands separators.
    record = orgfile.record({1: 1}, ["A"], ["1234567.891"])
    _, saved = _org_import(chart, {0x41: "1", **items}, [record], raw=True)
    assert shown in _org_texts(saved)


@pytest.mark.parametrize("value, message", [("1", False), ("2", True), ("3", True)])
def test_org_consolidated_amounts_are_refused(chart, value, message):
    verdict, _ = _org_import(chart, {0x41: value}, [orgfile.record({1: 1}, ["A"], ["5"])], raw=True)
    assert any("will not import the consolidated amounts" in m for m in verdict.shown) == message


def _org_styles(saved, prop):
    """Each text's value of text-style property `prop`, in file order (None if its style section doesn't set it)."""
    out = []
    for item, _ in saved.root.walk():
        if item.id == 0x0060:
            out.append([bytes(item.payload[:-1]).decode("cp1252"), None])
        elif item.id == 0x0061 and out and _u16(item, 0) == prop:
            out[-1][1] = struct.unpack_from("<I", item.payload, 2)[0]
    return {text: value for text, value in out if text}


@pytest.mark.parametrize("items, text, amount", [({}, 0, 0), ({0x28: "1"}, 1, 1), ({0x28: "2"}, 2, 2), ({0x28: "3"}, 1, 1),
                                                 ({0x48: "1"}, 0, 2)])
def test_org_alignment_items(chart, items, text, amount):
    # Item 0x28 aligns the text (0 left, 2 right, else centred); item 0x48 right-aligns the amounts.
    _, saved = _org_import(chart, {0x41: "1", **items}, [orgfile.record({1: 1}, ["Ann"], ["5"])], raw=True)
    styles = _org_styles(saved, 7)
    assert (styles["Ann"], styles["5"]) == (text, amount)


@pytest.mark.parametrize("item, text, amount", [(0x49, 1, None), (0x47, None, 1)])
def test_org_label_items(chart, item, text, amount):
    # Item 0x49 shows the field labels of the text lines, 0x47 those of the amounts (text-style property 5).
    _, saved = _org_import(chart, {0x41: "1", item: "1"}, [orgfile.record({1: 1}, ["Ann"], ["5"])], raw=True)
    styles = _org_styles(saved, 5)
    assert (styles["Ann"], styles["5"]) == (text, amount)


@pytest.mark.parametrize("value, size, bold", [("", 14, None), ("1", 14, 1), ("2", 18, 1), ("3", 14, None)])
def test_org_title_style(chart, value, size, bold):
    _, saved = _org_import(chart, {0x7B: "Org", 0x4C: value}, _ORG_TREE, raw=True)
    assert (_org_styles(saved, 9)["Org"], _org_styles(saved, 1).get("Org")) == (size, bold)


def _org_drawn(chart, items, records, version="400", raw=True):
    """Each box's texts as the program prints the imported chart, top to bottom, joined by "," and sorted.

    raw skips the conversion after the import, to show the importer's own templates."""
    from orgharness.scene import Scene

    data = orgfile.build({0x2E: "1", **items}, records, version)
    verdict = chart.open(data, name=ORG_NAME, probes=[_SkipConversion()] if raw else [])
    assert verdict.error is None
    start = len(chart.emu.gdi_log)
    metafiles = chart.render_metafile()

    class _Drawn:
        drawing = {"metafile": [call for call in chart.emu.gdi_log[start:] if call[1] in metafiles]}

    scene = Scene.of(_Drawn)
    boxes = []
    for left, top, right, bottom in scene.boxes:
        inside = sorted((t.y, t.x, t.text.strip()) for t in scene.texts
                        if left <= t.x <= right and top <= t.y <= bottom and t.text.strip())
        boxes.append(",".join(text for _, _, text in inside))
    return sorted(boxes)


def _org_lines(name, *fields):
    """Text lines that fill fields 0-5 with name.field."""
    lines = [""] * 12
    for field in fields:
        lines[2 * field] = f"{name}.{field}"
    return lines


_ORG_ONLY_NAME = {7: "1"}  # the ordinary template shows field 0 alone


@pytest.mark.parametrize("subordinates, shown", [(0, "1.0"), (4, "1.1"), (5, "1.1"), (6, "1.1"), (2, "1.0"), (3, "1.0")])
def test_org_template_sets(chart, subordinates, shown):
    # The ordinary set (items 7...) shows field 0, the second (0x15-0x1A) field 1 and the third (0x1B-0x20) field 2.
    # Boxes in a column, pairs or fours group take the second set; assistants the third; boxes in a text list or a
    # stack, and every box below them, a template of field 0 alone whatever the sets show.
    rec = orgfile.record
    records = [rec({1: 1}, _org_lines("t", 0, 1, 2)), rec({1: 2, 2: 1, 5: 2}, _org_lines("a", 0, 1, 2)),
               rec({1: 3, 2: 1, 12: subordinates, 13: 1}, _org_lines("m", 0, 1, 2)),
               rec({1: 4, 2: 3}, _org_lines("1", 0, 1, 2))]
    drawn = _org_drawn(chart, {**_ORG_ONLY_NAME, 0x12: "1", 0x16: "1", 0x1D: "1"}, records)
    # A text list draws its boxes without an outline, so its text is outside every box.
    assert drawn == sorted(["a.2", "m.0", "t.0"] + ([] if subordinates == 2 else [shown]))


def test_org_text_list_branch_shows_only_names(chart):
    rec = orgfile.record
    records = [rec({1: 1}, ["T", "", "t"]), rec({1: 2, 2: 1, 12: 2, 13: 1}, ["M", "", "m"]),
               rec({1: 3, 2: 2}, ["L", "", "l"]), rec({1: 4, 2: 3}, ["X", "", "x"])]
    _, saved = _org_import(chart, {8: "1", 9: "0", 0x12: "0"}, records)
    texts = _org_texts(saved)
    assert {"T", "t", "M", "m", "L", "X"} <= set(texts) and "l" not in texts and "x" not in texts


@pytest.mark.parametrize("code, styles", [(14, [0, 2, 2, 6]), (15, [0, 3, 2, 6])])
def test_org_lowest_level_codes_style_three_levels(chart, code, styles):
    # Codes 14 and 15 style the three lowest levels: a column or pairs, then a column, then a stack.
    rec = orgfile.record
    tree = [rec({1: 1}), rec({1: 2, 2: 1}), rec({1: 3, 2: 2}), rec({1: 4, 2: 2}), rec({1: 5, 2: 3}), rec({1: 6, 2: 3})]
    _, saved = _org_import(chart, {0x0F: str(code)}, tree, raw=True)
    assert [_u16(g, 12) for g in saved.find(0x0042)] == styles


@pytest.mark.parametrize("items, order", [({8: "1"}, ["a.0", "a.1", "a.10"]), ({8: "1", 0x2C: "1"}, ["a.1", "a.10", "a.0"])])
def test_org_item_2c_puts_the_name_last(chart, items, order):
    lines = _org_lines("a", 0, 1)
    lines[10] = "a.10"  # line 10 fills field 5; item 0x2A shows field 10, which line 9 fills
    lines[9] = "a.10"
    drawn = _org_drawn(chart, {**_ORG_ONLY_NAME, 0x2A: "1", **items}, [orgfile.record({1: 1}, lines)])
    assert drawn == [",".join(order)]


_ORG_PAID = [orgfile.record({1: 1}, ["t"], ["1"]), orgfile.record({1: 2, 2: 1, 5: 2}, ["a"], ["2"]),
             orgfile.record({1: 3, 2: 1}, ["m"], ["3"]), orgfile.record({1: 4, 2: 3}, ["l"], ["4"])]


@pytest.mark.parametrize("level, hidden", [("1", {"t"}), ("2", {"a", "l"}), ("3", set()), ("0", set())])
def test_org_amount_levels(chart, level, hidden):
    # Items 0x75-0x7A: 1 leaves the amount out of the top box (id 1), 2 out of the lowest level's boxes and the
    # assistants; any other value out of none.
    items = {**_ORG_ONLY_NAME, 0x1B: "1", 0x41: "1", 0x75: level}
    drawn = _org_drawn(chart, items, _ORG_PAID)
    shown = {box.split(",")[0] for box in drawn if "," in box}
    assert shown == {"t", "a", "m", "l"} - hidden


def test_org_field_17_hides_amounts_but_not_at_the_top_or_the_lowest_level(chart):
    records = [r[:16] + ["1"] + r[17:] for r in _ORG_PAID]
    drawn = _org_drawn(chart, {**_ORG_ONLY_NAME, 0x1B: "1", 0x41: "1"}, records)
    assert drawn == ["a", "l,4", "m", "t,1"]
    # With field 9 (amounts only) the box shows nothing.
    records[2] = records[2][:8] + ["1"] + records[2][9:]
    assert "" in _org_drawn(chart, {**_ORG_ONLY_NAME, 0x1B: "1", 0x41: "1"}, records)


@pytest.mark.parametrize("version, name, shown", [("499", "Name", "J. Q. Public, Jr."), ("499", "<NAME>", "J. Q. Public, Jr."),
                                                  ("499", "Who", "John Quincy Public, Jr."),
                                                  ("400", "Name", "John Quincy Public, Jr.")])
def test_org_item_55_is_the_name_format(chart, version, name, shown):
    # Version 499 only: item 0x55 is field 0's name format when field 0 is named Name. The conversion drops it.
    record = [orgfile.record({1: 1}, ["John Quincy Public, Jr."])]
    items = {**_ORG_ONLY_NAME, 0x55: "4", 0xB4: name}
    assert _org_drawn(chart, items, record, version) == [shown]
    assert _org_drawn(chart, items, record, version, raw=False) == ["John Quincy Public, Jr."]


def test_org_fields_no_record_fills_are_deleted(chart):
    # Field 1 is shown but empty in every record: the importer deletes it, so field 2 is the second field.
    records = [orgfile.record({1: 1}, ["a0", "", "", "", "a2"])]
    _, saved = _org_import(chart, {7: "1", 8: "1", 9: "1", 0x12: "0"}, records, raw=True)
    assert _org_texts(saved)[:2] == ["Untitled1", "Untitled3"]


@pytest.mark.parametrize("items, drawn", [
    # The top box shows field 0 and amount 1, then template 0's fields 1 and 2 fill the four: amount 0 is lost.
    ({0x75: "1"}, ["a,3", "l,5", "m,4", "t,2"]),
    # The top box's template holds four text fields, which fill the four the conversion keeps: no amounts survive.
    ({8: "1", 9: "1", 0x12: "1"}, ["a", "l,l1,l2,l3", "m,m1,m2,m3", "t,t1,t2,t3"]),
    # With only field 0 filled, the amounts survive, the top box's amount 1 picked before amount 0.
    ({0x75: "1", "names_only": True}, ["a,3,2", "l,5,4", "m,4,3", "t,2"]),
])
def test_org_conversion_keeps_four_fields_the_top_box_first(chart, items, drawn):
    items = dict(items)
    names_only = items.pop("names_only", False)
    records = [orgfile.record({1: i, 2: m, 5: k}, [n] if names_only else [n, "", n + "1", "", n + "2", "", n + "3"],
                              [str(i), str(i + 1)])
               for n, i, m, k in [("t", 1, 0, 0), ("a", 2, 1, 2), ("m", 3, 1, 0), ("l", 4, 3, 0)]]
    base = {**_ORG_ONLY_NAME, 0x1B: "1", 0x41: "1", 0x42: "1"}
    assert _org_drawn(chart, {**base, **items}, records, raw=False) == drawn


class _PrinterSettings:
    """Reads the DEVMODE's orientation and paper size as soon as the .ORG reader has set them (0x4858F9)."""

    def start(self, emu):
        from unicorn import UC_HOOK_CODE
        from unicorn.x86_const import UC_X86_REG_ECX

        self.seen = []

        def read(uc, address, size, _):
            devmode = uc.reg_read(UC_X86_REG_ECX)
            self.seen.append((devmode, struct.unpack("<hh", emu.read(devmode + 0x2C, 4))))

        self.hook = emu.uc.hook_add(UC_HOOK_CODE, read, begin=0x4858F9, end=0x4858F9)

    def stop(self, emu):
        emu.uc.hook_del(self.hook)


@pytest.mark.parametrize("orientation, expected", [("2", 1), ("1", 2), ("", 2)])
def test_org_paper_and_orientation_reach_the_printer_settings_only_while_reading(chart, orientation, expected):
    # Item 0x6C = 2 is A4 (DEVMODE paper 9); item 0x6B = 2 is portrait (1), any other value landscape (2). The
    # program puts landscape Letter back before the open ends.
    probe = _PrinterSettings()
    data = orgfile.build({0x2E: "1", 7: "1", 0x6B: orientation, 0x6C: "2"}, [orgfile.record({1: 1}, ["A"])])
    assert chart.open(data, name=ORG_NAME, probes=[probe]).error is None
    devmode, set_while_reading = probe.seen[0]
    assert set_while_reading == (expected, 9)
    assert struct.unpack("<hh", chart.emu.read(devmode + 0x2C, 4)) == (2, 1)



def _org_spec(spec):
    """Records from "name:id:manager:kind:drop,..." (empty parts are left out)."""
    records = []
    for part in spec.split(","):
        name, ident, manager, kind, drop = (part.split(":") + [""] * 4)[:5]
        fields = {1: ident, 2: manager, 5: kind, 6: drop}
        records.append(orgfile.record({k: v for k, v in fields.items() if v}, [name]))
    return records


def _org_groups(saved):
    """Each group's box names (first text of each box) and its line records {segment: style}, in file order."""
    groups, box = [], False
    for item, depth in saved.root.walk():
        if item.id == 0x0041:
            groups.append(([], {}))
        elif item.id == 0x0051:
            box = True
        elif item.id == 0x0060 and box and groups:
            groups[-1][0].append(bytes(item.payload[:-1]).decode("cp1252"))
            box = False
        elif item.id == 0x0056 and depth > 4 and groups:
            groups[-1][1][_u16(item, 6)] = _u16(item, 2)
    return [(" ".join(names), lines) for names, lines in groups]


_ORG_NAMES_EVERYWHERE = {0x15: "1", 0x1B: "1"}  # the grouped and assistant templates show field 0 too


@pytest.mark.parametrize("items, spec, expected", [
    # A row moves the group below's lines down over the assistants (0x426956 from the split, 0x417E0C).
    ({}, "A:1::0:0,S:2:1:2:2,C:3:1:0:0,D:4:1:0:1", [("A", {}), ("S", {1: 3}), ("C D", {1: 0})]),
    # Branches below make no difference: each side keeps its own boxes' lines (the box delete, 0x4294D2, shrinks the
    # group's block, and Windows shrinks it where it is).
    ({}, "A:1::0:0,S:2:1:2:2,C:3:1:0:0,D:4:1:0:1,X:9:2:0:1",
     [("A", {}), ("S", {1: 3}), ("X", {}), ("C D", {1: 0})]),
    ({}, "A:1::0:0,C:3:1:0:2,D:4:1:0:0,S:2:1:2:1,X:9:3:0:1",
     [("A", {}), ("S", {}), ("C D", {1: 3, 2: 0}), ("X", {})]),
    # A stack (item 0x0F = 3) moves nothing.
    ({0x0F: "3"}, "A:1::0:0,B:7:1:0:1,S:2:7:2:2,C:3:7:0:0,D:4:7:0:1",
     [("A", {}), ("B", {}), ("S", {1: 3}), ("C D", {1: 3, 2: 0})]),
    ({0x0F: "3"}, "A:1::0:0,B:7:1:0:1,C:3:7:0:2,D:4:7:0:0,S:2:7:2:1",
     [("A", {}), ("B", {}), ("S", {1: 3}), ("C D", {1: 3, 2: 0})]),
    # Pairs (item 0x0F = 5) lay out 1 + k + (k - 1) / 2 segments, so the lines past those stay where they were.
    ({0x0F: "5"}, "A:1::0:1,M:2:1:0:1,B:3:2:0:2,S:4:2:2:0", [("A", {}), ("M", {}), ("S", {1: 0}), ("B", {1: 3, 2: 0})]),
    ({0x0F: "5"}, "A:1::0:1,M:2:1:0:1,S:4:2:2:0,B:3:2:0:2", [("A", {}), ("M", {}), ("S", {1: 0}), ("B", {1: 3, 2: 3})]),
    ({0x0F: "5"}, "A:1::0:1,M:2:1:0:1,B:3:2:0:2,S:4:2:2:0,T:5:2:2:2,U:6:2:2:0",
     [("A", {}), ("M", {}), ("S T U", {1: 0, 2: 3, 3: 0}), ("B", {1: 3, 3: 3, 4: 0})]),
    ({0x0F: "5"}, "A:1::0:1,M:2:1:0:1,B:3:2:0:2,S:4:2:2:0,C:5:2:0:0",
     [("A", {}), ("M", {}), ("S", {1: 0}), ("B C", {1: 3, 2: 0})]),
])
def test_org_assistant_split_lines(chart, items, spec, expected):
    _, saved = _org_import(chart, {**_ORG_NAMES_EVERYWHERE, **items}, _org_spec(spec))
    assert sorted(_org_groups(saved)) == sorted(expected)


@pytest.mark.parametrize("items, spec, expected", [
    # An only subordinate takes the hidden box's place with no line of its own.
    ({}, "A:1::0:1,H:4:1:1:0,C:6:1:0:0,O:8:4:0:0,P:9:4:0:2", [("A", {}), ("O P C", {1: 0, 2: 3, 3: 0})]),
    ({}, "A:1::0:1,C:6:1:0:0,H:4:1:1:0,O:8:4:0:0", [("A", {}), ("C O", {1: 0})]),
    # A stack keeps a hidden box's line, and the others' places.
    ({0x0F: "3"}, "A:1::0:1,B:2:1:0:1,H:3:2:1:0,C:4:2:0:0,D:5:2:0:2",
     [("A", {}), ("B", {}), ("C D", {1: 0, 2: 0, 3: 3})]),
    # A hidden box alone below assistants: its assistant joins them, with no line of its own.
    ({}, "A:1::0:1,S:2:1:2:0,H:3:1:1:0,T:4:3:2:2", [("A", {}), ("S T", {1: 0})]),
])
def test_org_hidden_box_subordinates(chart, items, spec, expected):
    _, saved = _org_import(chart, {**_ORG_NAMES_EVERYWHERE, **items}, _org_spec(spec))
    assert sorted(_org_groups(saved)) == sorted(expected)


@pytest.mark.parametrize("spec, expected", [
    # A hidden box's subordinates go in after it and take the lines their own group's layout gave them (0x426956 from
    # 0x4194BA): a row of two lays out both, so E and F keep theirs; the deletes come after.
    ("A:2,B:3:2,C:4:3,D:5:3:1,E:6:5,F:7:5", [("A", {}), ("B", {1: 0}), ("C E F", {1: 0, 2: 0, 3: 0})]),
    # In a group whose boxes are all hidden, the first hidden box's subordinates' group takes the group's place with
    # its own lines, and the later ones go in at its end: J's place 2 is past H's group's laid-out count, so J has the
    # default line.
    ("A:1,C:3:1,D:4:3:1,E:5:3:1,H:8:4,J:9:5", [("A", {}), ("C", {1: 0}), ("H J", {1: 0})]),
    ("A:1,C:3:1,D:4:3:1,E:5:3:1,H:8:4,K:7:4,J:9:5,L:10:5", [("A", {}), ("C", {1: 0}), ("H K J L", {1: 0, 2: 0, 3: 0, 4: 0})]),
    # ... when that group is an assistant group, other boxes go below its silent position ...
    ("A:2,B:3:2,C:5:3:1,D:6:5:2,E:8:3:1,F:9:8,H:10:8", [("A", {}), ("B", {1: 0}), ("D", {1: 0}), ("F H", {1: 0, 2: 0})]),
    ("A:2,B:3:2,C:5:3:1,D:6:5:2,G:7:5,E:8:3:1,F:9:8,K:4:3:1,L:11:4",
     [("A", {}), ("B", {1: 0}), ("D", {1: 0}), ("G F L", {1: 0})]),
    # ... and when it isn't, the program loses later assistants.
    ("A:2,B:3:2,E:8:3:1,F:9:8,H:10:8,C:5:3:1,D:6:5:2", [("A", {}), ("B", {1: 0}), ("F H", {1: 0, 2: 0})]),
    # Assistants joining the assistants above go in after them and take the lines of their own group's laid-out
    # count (pairs over its assistants): the first two of E F H keep theirs.
    ("A:2,B:3:2,C:4:3:2,G:9:3:2,D:5:3:1,E:6:5:2,F:7:5:2,H:8:5:2",
     [("A", {}), ("B", {1: 0}), ("C G E F H", {1: 0, 2: 0, 3: 0, 4: 0})]),
    # The hidden boxes are deleted before the assistants move, so the boxes that go below the silent position have
    # their lines moved already: G is alone there and loses its line when D goes in ahead of it.
    ("A:2,B:3:2,C:4:3:2,D:5:3:1,E:7:5,F:8:5:2,G:9:3", [("A", {}), ("B", {1: 0}), ("C F", {1: 0}), ("G E", {1: 0})]),
    # Ordinary subordinates go in before the assistants of another hidden box move: G is past F's group's count.
    ("A:2,B:3:2:1,C:4:3:2,D:10:2,E:13:2:1,F:14:13,G:18:13", [("A", {}), ("C", {1: 0}), ("D F G", {1: 0, 2: 0})]),
    # A hidden box has assistants when its subordinates are assistants once the branches below it are done: E's only
    # subordinate F is hidden and has the assistant G, so E goes with the hidden boxes that have assistants, after B.
    ("A:2,B:3:2:1,C:4:3:2,D:10:2,E:13:2:1,F:14:13:1,G:15:14:2", [("A", {}), ("C G", {1: 0}), ("D", {1: 0})]),
])
def test_org_hidden_box_lines(chart, spec, expected):
    _, saved = _org_import(chart, _ORG_NAMES_EVERYWHERE, _org_spec(spec))
    assert _org_groups(saved) == expected


@pytest.mark.parametrize("spec, expected", [
    # In a group whose boxes are all hidden and whose target (B's subordinates) isn't an assistant group, the program
    # loses the whole branch when the first later hidden box with assistants (D) has other subordinates too (and A,
    # which isn't hidden, then stops the pass) ...
    ("A:2,B:3:2:1,C:4:3,D:12:2:1,E:13:12:2,F:15:12", [("A", {})]),
    # ... but once it has lost an assistant alone (H's O), it loses only D's assistant and F joins the target.
    ("A:2,B:3:2:1,C:4:3,H:8:2:1,O:10:8:2,D:12:2:1,E:13:12:2,F:15:12", [("A", {}), ("C F", {1: 0})]),
    # Below an assistant group's silent position, the target (D's subordinates, the assistant E) gathers the later
    # hidden boxes' boxes, G's H at the end of those below its silent position ...
    ("A:2,B:3:2,C:4:3:2,D:5:3:1,E:6:5:2,F:7:5,G:8:3:1,H:9:8",
     [("A", {}), ("B", {1: 0}), ("C E", {1: 0}), ("F H", {1: 0})]),
    # ... and their assistants, before it joins the assistants above with the lines of its own group after those
    # inserts: O keeps its line and so does E, inside the count; E2 is past it.
    ("A:2,B:4:2:1,O:6:4:2,X:10:2:2,D:16:2:1,E:18:16:2,E2:19:16:2", [("A", {}), ("X O E E2", {1: 0, 2: 0, 3: 0})]),
])
def test_org_hidden_boxes_all_hidden(chart, spec, expected):
    _, saved = _org_import(chart, _ORG_NAMES_EVERYWHERE, _org_spec(spec))
    assert _org_groups(saved) == expected


@pytest.mark.parametrize("spec, expected", [
    # In a group not all hidden, the first hidden box with assistants (B, whose assistant is S) makes its subordinates
    # the target: H's assistant T joins S, and H's U goes at the end of the boxes below S's silent position, after C.
    # Then the target takes the group's place and K goes in ahead of C, taking a line as the group's boxes do ...
    ("A:2,B:3:2:1,C:4:3,S:8:3:2,K:14:2,H:15:2:1,T:16:15:2,U:17:15",
     [("A", {}), ("S T", {1: 0}), ("K C U", {1: 0, 2: 0})]),
    # ... and C keeps its own group's line (a dashed group, style 2 in field 13 of B's record).
    ("A:2,B:3:2:1:1,C:4:3:0:2,S:8:3:2:1,K:14:2:0:1,H:15:2:1:1,T:16:15:2:1,U:17:15:0:1",
     [("A", {}), ("S T", {}), ("K C U", {2: 3})]),
])
def test_org_hidden_box_assistants_are_the_target(chart, spec, expected):
    _, saved = _org_import(chart, _ORG_NAMES_EVERYWHERE, _org_spec(spec))
    assert _org_groups(saved) == expected


# Corpus chart 001-0029 reduced: B's "@Flo" line takes a field out of its template, whose copy has no rows.
_EMPTY_TEMPLATE_ITEMS = {8: "0", 9: "0", 12: "1", 14: "0", 15: "1", 18: "0", 21: "1", 22: "1", 25: "1", 26: "0", 29: "0",
                         31: "0", 32: "0", 34: "6", 40: "2", 42: "0", 43: "0", 44: "1", 46: "1", 71: "0", 73: "0",
                         75: "1", 76: "3", 107: "1", 108: "2", 112: "123", 118: "0", 122: "0"}
_EMPTY_TEMPLATE_RECORDS = [
    orgfile.record({1: 1, 6: 1}, ["Flo"] + [""] * 11, ["56466", "670.218", "", "-12.5", "", "-12.5"]),
    orgfile.record({1: 5, 2: 1, 5: 0, 6: 1, 7: 3, 8: 1}, ["Manager"] + [""] * 6 + ["Clerk"],
                   ["", "-12.5", "-12.5", "80719", "3534.907", "4466.875"]),
    orgfile.record({1: 3, 2: 1, 5: 0, 6: 2}, ["Di", "", "", "Gus", "", "Planning and budgets", "", "", "@Flo", "Gus"],
                   ["-12.5", "8980", "-12.5", "790.354", "1492.512", "-12.5"]),
]
_EMPTY_TEMPLATE_ASSISTANT = orgfile.record({1: 4, 2: 3, 5: 2, 6: 1}, ["Flo", "Ivy", "", "", "", "Ann", "", "", "", "",
                                                                      "Gus"],
                                           ["-12.5", "61550", "486.054", "42627", "-12.5", "2941.230"])


@pytest.mark.parametrize("spec, refused", [
    # A row of 31 subordinates is 2861 units wide; with 32, the row's width so far reaches 2883 and the layout stops.
    ("A:1," + ",".join(f"B{i}:{i}:1" for i in range(2, 33)), False),
    ("A:1," + ",".join(f"B{i}:{i}:1" for i in range(2, 34)), True),
    # A chain of 22 boxes is 2134 units high; 23 are 2231.
    ("A:1," + ",".join(f"B{i}:{i}:{i - 1}" for i in range(2, 23)), False),
    ("A:1," + ",".join(f"B{i}:{i}:{i - 1}" for i in range(2, 24)), True),
])
def test_org_too_large_is_refused(chart, spec, refused):
    verdict = chart.open(orgfile.build(ORG_SHOWN, _org_spec(spec)), name=ORG_NAME)
    assert verdict.error is None
    message = "Your chart cannot exceed the MS Organization Chart size limit (22 x 17 inches)."
    assert any(m.startswith(message) for m in verdict.shown) == refused
    assert (chart.save() is None) == refused


def test_org_marker_line_on_an_empty_template_reads_the_item_store(chart):
    # The box's own copy of its template has no rows, so 0x42AA07 reads the copy's header as the row table: its +4 is
    # partly the store position of the next item. With the assistant the position's low word is 0x8000 or more, the
    # first row is negative, and the program reads far outside the template at 0x42AB41; without it, it imports.
    crashed = chart.open(orgfile.build(_EMPTY_TEMPLATE_ITEMS, _EMPTY_TEMPLATE_RECORDS + [_EMPTY_TEMPLATE_ASSISTANT]),
                         name=ORG_NAME)
    assert crashed.error is not None and "0x0042AB41" in str(crashed.error)
    imported = chart.open(orgfile.build(_EMPTY_TEMPLATE_ITEMS, _EMPTY_TEMPLATE_RECORDS), name=ORG_NAME)
    assert imported.error is None and chart.save() is not None


_LOST = "H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6"   # P's group, all hidden: D has an assistant and F, so the branch is lost


@pytest.mark.parametrize("spec, expected", [
    # When a box that isn't hidden loses its subordinates' group with the branch, the pass stops: the hidden Q stays
    # with its subordinate Z, ...
    (f"A:2,P:3:2,{_LOST},Q:9:2:1,Z:10:9", [("A", {}), ("P Q", {1: 0, 2: 0}), ("Z", {1: 0})]),
    # ... at any depth, ...
    (f"A:2,R:11:2,P:3:11,{_LOST},Q:9:11:1", [("A", {}), ("R", {1: 0}), ("P Q", {1: 0, 2: 0})]),
    # ... and below a silent position, which is never hidden: H1 and its assistant S stay.
    ("A:2,H1:18:2:1,H2:19:18:1,X:20:19,S:21:18:2,H3:25:18:1,T:26:25:2,U:27:25",
     [("A", {}), ("H1", {1: 0}), ("S", {1: 0})]),
    # A hidden box in a finished branch before P's has gone, and so has one earlier in P's own group, K, with the branch.
    (f"A:2,R:11:2,Q:9:11:1,Z:10:9,P:3:2,{_LOST}", [("A", {}), ("R P", {1: 0, 2: 0}), ("Z", {1: 0})]),
    (f"A:2,P:3:2,K:13:3:1,M:14:13,{_LOST}", [("A", {}), ("P", {1: 0})]),
    # When P is hidden, it has no subordinates left and the pass goes on: Q's Z takes the place of A's group, ...
    (f"A:2,P:3:2:1,{_LOST},Q:9:2:1,Z:10:9", [("A", {}), ("Z", {1: 0})]),
    (f"A:2,Q:9:2:1,Z:10:9,P:3:2:1,{_LOST},W:30:2:1,V:31:30", [("A", {}), ("Z V", {1: 0})]),
    # ... or R loses its only subordinate and goes in after Z.
    (f"A:2,Q:9:2:1,Z:10:9,R:11:2,P:3:11:1,{_LOST}", [("A", {}), ("Z R", {2: 0})]),
    # When a group the pass stops in had come to a hidden box, with subordinates or none, the program refuses the
    # chart: Q before P, ...
    (f"A:2,Q:9:2:1,Z:10:9,P:3:2,{_LOST}", None),
    (f"A:2,Q:9:2:1,P:3:2,{_LOST}", None),
    # ... or before P's manager R, ...
    (f"A:2,Q:9:2:1,Z:10:9,R:11:2,P:3:11,{_LOST}", None),
    # ... even when R is hidden too.
    (f"A:2,Q:9:2:1,Z:10:9,R:11:2:1,P:3:11,{_LOST}", None),
])
def test_org_lost_branch_stops_the_hidden_pass(chart, spec, expected):
    if expected is None:
        verdict = chart.open(orgfile.build({**ORG_SHOWN, **_ORG_NAMES_EVERYWHERE}, _org_spec(spec)), name=ORG_NAME)
        assert verdict.error is None
        assert verdict.shown[-1].startswith("To open the chart you have selected")
        assert chart.save() is None
        return
    _, saved = _org_import(chart, _ORG_NAMES_EVERYWHERE, _org_spec(spec))
    assert _org_groups(saved) == expected


@pytest.mark.parametrize("spec, expected, parents", [
    # Orphans make a group for each missing manager id, and the groups go in one at a time, each under the first box
    # without subordinates then: C under the assistant orphan B (box 2), ...
    ("A:2::0:0,B:6:5:2:0,C:18:16:2:0", [("A", {}), ("B", {1: 0}), ("C", {1: 0})], [0, 1, 2]),
    # ... B under X and C under Y, ...
    ("A:2::0:0,X:3:2:0:0,Y:4:2:0:0,B:6:5:0:0,C:18:16:0:0",
     [("A", {}), ("X Y", {1: 0, 2: 0}), ("B", {1: 0}), ("C", {1: 0})], [0, 1, 2, 3]),
    # ... orphans with one missing manager id in one group, ...
    ("A:2::0:0,B:6:5:2:0,C:18:16:0:0,D:20:16:0:0", [("A", {}), ("B", {1: 0}), ("C D", {1: 0, 2: 0})], [0, 1, 2]),
    # ... an assistant orphan keeping its own subordinate, ...
    ("A:2::0:0,B:21:18:2:0,C:30:21:0:0", [("A", {}), ("B", {1: 0}), ("C", {1: 0})], [0, 1, 2]),
    # ... and B under C, the subordinate of the orphan D not yet placed (boxes are numbered as the file has them).
    ("A:2::0:0,C:30:21:0:0,X:3:2:0:0,B:6:5:2:0,D:21:18:2:0",
     [("A", {}), ("X", {1: 0}), ("D", {1: 0}), ("C", {1: 0}), ("B", {1: 0})], [0, 1, 2, 3, 5]),
])
def test_org_orphan_groups_go_in_one_at_a_time(chart, spec, expected, parents):
    _, saved = _org_import(chart, _ORG_NAMES_EVERYWHERE, _org_spec(spec))
    assert _org_groups(saved) == expected
    assert [_u16(g, 8) for g in saved.find(0x0041)] == parents


@pytest.mark.parametrize("spec, message", [
    # An orphan group with a box that isn't an assistant ends up with subordinates: the later orphan C under B ...
    ("A:2::0:0,B:6:5:0:0,C:18:16:0:0", "Unable to complete operation."),
    # ... or under the assistant B, whose group has the ordinary E.
    ("A:2::0:0,B:6:5:2:0,E:7:5:0:0,C:18:16:0:0", "Unable to complete operation."),
    # The first box without subordinates is the orphan itself, its group coming before X's ...
    ("A:2::0:0,B:6:5:2:0,X:3:2:0:0", "\nPress F1 for Help."),
    # ... or C, the first of the orphan groups to go in.
    ("A:2::0:0,X:3:2:0:0,C:18:16:2:0,Y:4:3:0:0,B:6:5:2:0", "\nPress F1 for Help."),
    # An orphan B sharing N's id 21: C's manager is N, the first in group order, but B's group comes before C's, so B
    # is the first box without subordinates; ...
    ("A:1::0:0,N:21:1:0:0,B:21:18:0:0,C:30:21:0:0", "\nPress F1 for Help."),
    # ... with B's record first, C's manager is B, and B's group isn't all assistants.
    ("A:1::0:0,B:21:18:0:0,N:21:1:0:0,C:30:21:0:0", "Unable to complete operation."),
])
def test_org_orphan_groups_refused(chart, spec, message):
    verdict = chart.open(orgfile.build(ORG_SHOWN, _org_spec(spec)), name=ORG_NAME)
    assert verdict.error is None
    assert verdict.shown[-1].startswith(message)
    assert chart.save() is None


@pytest.mark.parametrize("spec, expected, parent", [
    # Under the first box without subordinates in the reader's group order: the top group, then each manager's group
    # at its first subordinate's record. The orphan D goes under B (box 2), or under X (box 4) when X's record comes
    # first and so C's group, X's, comes before B's.
    ("A:1::0:1,B:2:1:0:1,C:3:1:0:1,X:5:3:0:1,D:4:9:0:1", [("A", {}), ("B C", {}), ("D", {}), ("X", {})], 2),
    ("A:1::0:1,X:5:3:0:1,B:2:1:0:1,C:3:1:0:1,D:4:9:0:1", [("A", {}), ("B C", {}), ("X", {}), ("D", {})], 4),
])
def test_org_orphans_go_under_the_first_leaf(chart, spec, expected, parent):
    _, saved = _org_import(chart, _ORG_NAMES_EVERYWHERE, _org_spec(spec))
    groups = _org_groups(saved)
    assert groups == expected
    parents = {name: _u16(g, 8) for (name, _), g in zip(groups, saved.find(0x0041))}
    assert parents["D"] == parent


@pytest.mark.parametrize("items, fields, styles", [
    # The top box's fields 12 and 13 make its subordinates a stack, but the orphan under it is in a row.
    ({}, {12: 3, 13: 1}, [0, 0]),
    # Item 0x0F = 2 makes the lowest level a text list, but the orphan's group is a row ...
    ({0x0F: "2"}, {}, [0, 0]),
])
def test_org_orphans_group_is_a_row(chart, items, fields, styles):
    records = [orgfile.record({1: 1, **fields}, ["A"]), orgfile.record({1: 9, 2: 3}, ["O"])]
    _, saved = _org_import(chart, items, records)
    assert [_u16(g, 12) for g in saved.find(0x0042)] == styles  # rows, not 6 (a stack) or 5 (a text list)


def test_org_orphans_count_for_the_levels_above_them(chart):
    # ... and still counts as a level: B's group, above it, is not the lowest, so it is a row too.
    records = [orgfile.record({1: 1}, ["A"]), orgfile.record({1: 2, 2: 1}, ["B"]), orgfile.record({1: 9, 2: 3}, ["O"])]
    _, saved = _org_import(chart, {0x0F: "2"}, records)
    assert [_u16(g, 12) for g in saved.find(0x0042)] == [0, 0, 0]


@pytest.mark.parametrize("order, styles", [
    ([1, 2, 3, 4], [0, 0, 5, 5]),
    ([1, 4, 2, 3], [0, 0, 5, 5]),  # a box before its manager is still in the branch ...
    ([1, 4, 3, 2], [0, 0, 5, 0]),  # ... but a box before its manager passes it on to nobody: 3 comes before 2
    ([1, 8, 7, 2, 3, 4, 5, 6], [0, 0, 5, 5, 5, 5, 5, 0]),  # 7 before 6
    ([1, 8, 7, 6, 5, 4, 3, 2], [0, 0, 5, 0, 0, 0, 0, 0]),
    ([1, 3, 2, 4], [0, 0, 5, 0]),  # 3 comes before 2: the text list is made before 2 is read, so it starts no branch
    ([1, 3, 2, 4, 5], [0, 0, 5, 0, 0]),
])
def test_org_text_list_branch_follows_record_order(chart, order, styles):
    # Box 2 makes its subordinates' group a text list; each box below is under the one before. The reader decides whether
    # a box's subordinates' group is in a branch once it has read the box and made the group: it is in the branch the
    # box's group is in by then, and box 2's own text list starts one only if 2 was read first. Groups are listed top down.
    records = {1: orgfile.record({1: 1}, ["A"]), 2: orgfile.record({1: 2, 2: 1, 12: 2, 13: 1}, ["B"])}
    for i in range(3, len(order) + 1):
        records[i] = orgfile.record({1: i, 2: i - 1}, ["N%d" % i])
    _, saved = _org_import(chart, {}, [records[i] for i in order])
    assert [_u16(g, 12) for g in saved.find(0x0042)] == styles


@pytest.mark.parametrize("order, message", [
    ("XBC", "Unable to complete operation."),  # the orphan B, then its subordinate C
    ("XCB", "Unable to complete operation."),  # C before B
    ("BC", "Unable to complete operation."),   # B would go under A
    ("CBX", "\nPress F1 for Help."),          # C is the first box without subordinates, so B would go under C
])
def test_org_orphan_with_subordinates_is_refused(chart, order, message):
    # An orphan (B: no record has its manager, 18) with a subordinate of its own stops the import with a message,
    # and the program opens nothing; an orphan alone goes under the first box without subordinates.
    named = {"X": orgfile.record({1: 2, 2: 1}, ["X"]), "B": orgfile.record({1: 21, 2: 18}, ["B"]),
             "C": orgfile.record({1: 30, 2: 21}, ["C"])}
    records = [orgfile.record({1: 1}, ["A"])] + [named[n] for n in order]
    verdict = chart.open(orgfile.build(ORG_SHOWN, records), name=ORG_NAME)
    assert verdict.error is None
    assert verdict.shown[-1].startswith(message)
    assert chart.save() is None


@pytest.mark.parametrize("default, styles, lines", [
    ("0", [0, 2, 0, 1, 0], [1, 4, 1, 1, 1]),  # after a dashed box, a plain one is solid
    ("0", [0, 2, 7, 0, 3, 0], [1, 4, 4, 1, 1, 1]),  # its own style 7 keeps the dash
    ("7", [0, 2, 0, 6, 0], [1, 4, 4, 1, 1]),  # the chart's style 7 keeps it; a drop shadow clears it
])
def test_org_no_border_keeps_the_dashed_line(chart, default, styles, lines):
    records = [orgfile.record({1: i + 1, 2: i and 1, 7: s, 8: 1 if s else 0}, ["B%d" % i]) for i, s in enumerate(styles)]
    _, saved = _org_import(chart, {0x22: default}, records)
    drawn = [_u16(b, 8) for b in saved.find(0x0053)][-len(styles):]
    assert drawn == lines


def test_org_alignment_outside_the_markers(chart):
    # Item 0x29 puts fields 6 and 7 on a line before the others: 6 starts it on the left, 7 ends it on the right.
    _, saved = _org_import(chart, {0x29: "1", 0x28: "1"}, [orgfile.record({1: 1}, ["Ann", "Six", "", "Seven"])])
    styles = _org_styles(saved, 7)
    assert (styles["Six"], styles["Seven"], styles["Ann"]) == (0, 2, 1)


def _org_boxes(saved):
    """Each box's texts as (text, alignment, size), in file order; size None when the text keeps the default."""
    boxes, text = [], None
    for item, depth in saved.root.walk():
        if item.id == 0x0051:
            boxes.append([])
        elif item.id == 0x0060 and boxes and depth > 6:
            text = [bytes(item.payload[:-1]).decode("cp1252"), None, None]
            boxes[-1].append(text)
        elif item.id == 0x0061 and text is not None and _u16(item, 0) in (7, 9):
            text[1 if _u16(item, 0) == 7 else 2] = struct.unpack_from("<I", item.payload, 2)[0]
    return [[tuple(t) for t in box] for box in boxes]


@pytest.mark.parametrize("lines, kept, gone", [
    # An @ line on the frame's first line keeps its text, its @ (or @@) made spaces, at font size code 1.
    (["@at", "", "Ti"], [(" at", 1), ("Ti", None)], []),
    (["@@at", "", "Ti"], [("  at", 1)], []),
    # Any other @ line, and every ] line, takes its field out of the box; a ^ line is emptied.
    (["Ann", "", "@at"], [("Ann", None)], ["@at", " at"]),
    (["Ann", "", "]x"], [("Ann", None)], ["]x", "x"]),
    (["^c", "", "Ti"], [("Ti", None)], ["^c", "c"]),
])
def test_org_marker_lines_in_a_box(chart, lines, kept, gone):
    # The box is below the top box, whose text gives the chart its default size.
    _, saved = _org_import(chart, records=[orgfile.record({1: 1}, ["Top"]), orgfile.record({1: 2, 2: 1}, lines)])
    texts = {text: size for text, _, size in _org_boxes(saved)[1]}
    assert [(text, texts.get(text, "missing")) for text, _ in kept] == kept
    assert not set(gone) & set(texts)


@pytest.mark.parametrize("fields, lines, kept", [
    ({}, ["C"], True),  # no box at its level fills field 1, so field 0 is the frame's first line
    ({}, ["C", "", "T"], False),  # another box at its level fills field 1, the frame's first line
    ({5: 2}, ["C", "", "T"], True),  # assistants count apart from the other boxes at their level
    ({}, ["C", "", "^T"], True),  # a ^ line's text doesn't count
])
def test_org_at_line_on_the_first_line_its_level_uses(chart, fields, lines, kept):
    # Item 0x2C puts field 0 last: the frame shows fields 1, 2, 3 and 0. The top box, a level up, fills field 1.
    records = [orgfile.record({1: 1}, ["Top", "", "t1"]), orgfile.record({1: 2, 2: 1}, ["@x"]),
               orgfile.record({1: 3, 2: 1, **fields}, lines)]
    _, saved = _org_import(chart, {0x2C: "1"}, records)
    assert (" x" in _org_texts(saved)) == kept


def test_org_greater_than_lines_make_a_text_list(chart):
    # B has no subordinates: its > line, and each later line that starts with >, become boxes of a text list below
    # it, each showing its line's text with the > moved to the end. C has subordinates, so its > line stays text.
    rec = orgfile.record
    records = [rec({1: 1}, ["A"]), rec({1: 2, 2: 1}, ["B", "", ">x", "", "y", "", ">z"]), rec({1: 3, 2: 1}, [">w"]),
               rec({1: 4, 2: 3}, ["D"])]
    _, saved = _org_import(chart, records=records)
    texts = _org_texts(saved)
    assert {"B", "y", "x ", "z ", ">w", "D"} <= set(texts) and ">x" not in texts and ">z" not in texts
    styles = {name: _u16(g, 12) for (name, _), g in zip(_org_groups(saved), saved.find(0x0042))}
    assert styles["x  z "] == 5  # a text list


def test_org_close_bracket_lines_never_hide_a_box(chart):
    # A ) line is emptied unless the line before was one too, and the box stays: C is still below B.
    rec = orgfile.record
    records = [rec({1: 1}, ["A"]), rec({1: 2, 2: 1}, [")p", ")q"]), rec({1: 3, 2: 2}, ["C"])]
    _, saved = _org_import(chart, records=records)
    assert len(saved.find(0x0041)) == 3


@pytest.mark.parametrize("spec, parent", [
    # A manager id names the first box with that id, taking the groups in the order their manager ids first appear
    # and each group's boxes in record order: Shallow's group (manager 1) comes before Deep's (manager 5) ...
    ("Top:1::0:0,X:5:1:0:0,Deep:6:5:0:0,Shallow:6:1:0:0,W:9:6:0:0", "Shallow"),
    # ... unless Deep's record comes before any record managed by 1.
    ("Top:1::0:0,Deep:6:5:0:0,W:9:6:0:0,X:5:1:0:0,Shallow:6:1:0:0", "Deep"),
])
def test_org_shared_ids_name_the_first_box_in_group_order(chart, spec, parent):
    _, saved = _org_import(chart, {7: "1"}, _org_spec(spec))
    names = [name for names, _ in _org_groups(saved) for name in names.split(" ")]
    parents = {names_.split(" ")[0]: _u16(g, 8) for (names_, _), g in zip(_org_groups(saved), saved.find(0x0041))}
    assert names[parents["W"] - 1] == parent


def test_org_amount_levels_count_from_the_charts_deepest_level(chart):
    # Item 0x75 = 2 leaves amount 0 out at the lowest level: the chart's deepest (b2), not the bottom of a branch (a1).
    rec = orgfile.record
    records = [rec({1: 1}, ["t"], ["1"]), rec({1: 2, 2: 1}, ["a"], ["2"]), rec({1: 3, 2: 2}, ["a1"], ["3"]),
               rec({1: 4, 2: 1}, ["b"], ["4"]), rec({1: 5, 2: 4}, ["b1"], ["5"]), rec({1: 6, 2: 5}, ["b2"], ["6"])]
    drawn = _org_drawn(chart, {**_ORG_ONLY_NAME, 0x41: "1", 0x75: "2"}, records)
    assert drawn == sorted(["t,1", "a,2", "a1,3", "b,4", "b1,5", "b2"])


@pytest.mark.parametrize("style, shown", [
    (None, "l,4"),  # at the chart's deepest level field 17 hides nothing ...
    ("0", "l"),  # ... unless the manager's field 13 sets the group's style ...
    ("4", "l,4"),  # ... to one that isn't a column, pairs or fours: those take the deepest level's template regardless.
])
def test_org_field_17_at_the_deepest_level(chart, style, shown):
    records = [r[:16] + ["1"] + r[17:] for r in _ORG_PAID]
    if style is not None:
        records[2] = records[2][:11] + [style, "1"] + records[2][13:]
    drawn = _org_drawn(chart, {**_ORG_ONLY_NAME, 0x15: "1", 0x1B: "1", 0x41: "1"}, records)
    assert shown in drawn


@pytest.mark.parametrize("other, aligns", [
    (["C", "", "c"], [1, 2, 1, 1]),  # beside an assistant that shows text
    (["C"], [1, 1, 1, 1]),  # beside one that shows nothing
    (None, [1, 1, 1, 1]),  # alone
])
def test_org_empty_assistant_in_a_text_list(chart, other, aligns):
    # Item 0x0F = 2 makes the group a text list. Assistant x shows none of the fields kept (Name, Title and two new
    # ones). Beside another assistant that shows text, the empty text of the field its template shows (item 0x1C:
    # field 1, the Title) is right-aligned, as in a text list; otherwise, and for its other empty texts, they are
    # centred, as in the assistant group it is written in.
    records = [orgfile.record({1: 1}, ["Top"]), orgfile.record({1: 2, 2: 1, 5: 2}, ["x"]),
               orgfile.record({1: 3, 2: 1}, ["B", "", "b"])]
    if other is not None:
        records.append(orgfile.record({1: 4, 2: 1, 5: 2}, other))
    _, saved = _org_import(chart, {7: "1", 8: "1", 0x0F: "2", 0x1C: "1"}, records)
    assert [align for _, align, _ in _org_boxes(saved)[1]] == aligns


def test_org_hidden_boxes_go_after_the_boxes_below_them(chart):
    # H1 and H2 are hidden, H2 below H1 though H1's record comes first. H2 goes first, so the group C's group moves
    # into keeps its number, 2; in record order it would be a new group, 5.
    rec = orgfile.record
    records = [rec({1: 1}, ["A"]), rec({1: 6, 2: 2, 5: 1}, ["H1"]), rec({1: 7, 2: 6, 5: 2, 6: 2}, ["S"]),
               rec({1: 2, 2: 1}, ["B"]), rec({1: 11, 2: 6, 5: 1}, ["H2"]), rec({1: 9, 2: 2, 6: 0}, ["C"])]
    _, saved = _org_import(chart, _ORG_NAMES_EVERYWHERE, records)
    groups = [(name, _u16(g, 2)) for (name, _), g in zip(_org_groups(saved), saved.find(0x0041))]
    assert groups == [("A", 1), ("B", 4), ("S", 3), ("C", 2)]


# Importing text (docs/format/text.md)


from orgharness import textcorpus  # noqa: E402

TEXT_REFUSED = "\nPress F1 for Help."


def _text_import(chart, data, ext="TXT", employee=None, manager=None, raw=False, same_fields=6):
    """Imports a text file, matching its columns in the dialog when employee or manager columns are given (else
    answering that the records don't name their managers), with the size limit lifted. Returns the verdict and the
    parsed chart the program saved, or None."""
    matched = employee is not None or manager is not None
    verdict = chart.open(data, name=f"C:\\CHART.{ext}",
                         answers={"name of its manager": 6 if matched else 7, "same number of fields": same_fields},
                         dialogs={"PASTEDLG": textcorpus.match(employee or [], manager or [])} if matched else {},
                         probes=[textcorpus.NoSizeLimit()] + ([_SkipConversion()] if raw else []))
    assert verdict.error is None
    saved = chart.save()
    return verdict, opx.parse(saved) if saved else None


def _text_groups(saved):
    """Each group as 'id<parent.box s<style>:' and its boxes' non-empty texts, in file order."""
    groups = []
    for item, depth in saved.root.walk():
        if item.id == 0x0041:
            parent = struct.unpack_from("<h", item.payload, 6)[0]
            groups.append([f"{_u16(item, 2)}<{parent}.{_u16(item, 8)}", None, []])
        elif item.id == 0x0042 and groups:
            groups[-1][1] = _u16(item, 12)
        elif item.id == 0x0051 and groups:
            groups[-1][2].append([])
        elif item.id == 0x0060 and groups and groups[-1][2]:
            groups[-1][2][-1].append(bytes(item.payload[:-1]).decode("cp1252"))
    return [f"{g} s{style}: " + " / ".join(",".join(t for t in texts if t) for texts in boxes)
            for g, style, boxes in groups]


def _text_boxes(saved):
    """Each box's non-empty texts, in file order."""
    return [box for group in _text_groups(saved) for box in group.split(": ", 1)[1].split(" / ")]


@pytest.mark.parametrize("data, ext, boxes", [
    # A quote quotes in a comma file and is dropped; "" inside quotes gives nothing.
    (b'"Smith, John","B""C"\r\nab"c,d"e,f\r\n', "TXT", ["Smith, John,BC", "abc,de,f"]),
    # A record ends at a carriage return; a line feed is dropped; the last line, without one, is no record.
    (b"a\nb,c\rd,e\r\nlast,line", "TXT", ["ab,c", "d,e"]),
    # A NUL ends the field's text; spaces are kept.
    (b"a\x00b,c\r\n a , b \r\n", "TXT", ["a,c", " a , b "]),
    # A tab is text in a comma file; in a tab file quotes and commas are.
    (b"a\tb,c\r\n", "TXT", ["a\tb,c"]),
    (b'"a,b"\t"c"\r\n', "TAB", ['"a,b","c"']),
    # A quote left open takes in the separators after it; quoting ends with the record.
    (b'a,"b,c\r\nd,e\r\n', "TXT", ["a,b,c", "d,e"]),
])
def test_text_records_and_fields(chart, data, ext, boxes):
    _, saved = _text_import(chart, data, ext)
    assert _text_boxes(saved) == boxes


@pytest.mark.parametrize("data", [b"", b"a,b", b"a,b\nc,d\n"])
def test_text_needs_a_carriage_return(chart, data):
    verdict = chart.open(data, name="C:\\CHART.TXT")
    assert verdict.shown == ["Unable to open file. It has no data records.\nPress F1 for Help."]
    assert chart.save() is None


def test_text_first_record_sets_the_field_count(chart):
    # The records from the first with another number of fields on are not imported. The program asks first only when a
    # later record has the first's number again; told no, it imports nothing.
    question = ("Each record must contain the same number of fields before you can import into MS Organization Chart. "
                "Record 2 of this file has a different number of fields.\nDo you want to import all records before this one?")
    verdict, saved = _text_import(chart, b"Ann,x\r\nBob\r\nCy,y\r\n")
    assert verdict.shown[0] == question
    assert _text_boxes(saved) == ["Ann,x"]
    verdict, saved = _text_import(chart, b"Ann,x\r\nBob\r\nCy,y\r\n", same_fields=7)
    assert verdict.shown == [question] and saved is None
    verdict, saved = _text_import(chart, b"Ann,x\r\nBob,y,z\r\nCy\r\n")
    assert question not in verdict.shown
    assert _text_boxes(saved) == ["Ann,x"]


@pytest.mark.parametrize("length, kept", [(2993, True), (2994, False)])
def test_text_record_keeps_its_fields_within_3000_bytes(chart, length, kept):
    # A field is kept while the bytes of the record's fields up to it, one more at each field's end, are at most 3000.
    # The long field here is the manager's, which shows in no box: "Ann" 4 + the field and 1 + "t" 2.
    data = b"Boss,,z\r\nAnn," + b"x" * length + b",t\r\n"
    _, saved = _text_import(chart, data, employee=[0], manager=[1])
    assert _text_boxes(saved) == ["Boss,z", "Ann,t" if kept else "Ann"]


def test_text_reads_30_columns(chart):
    # The importer reads the first 30 fields of a record. A 32nd overruns its table of field offsets and replaces the
    # record's pointer with its offset, so the next read is at a low address, which Windows never maps. No handler
    # catches it: the C runtime's leaves an access violation (0xC0000005, its entry at 0x5350C0) to the system.
    row = lambda n: ",".join(f"a{i}" for i in range(n)).encode() + b"\r\n"
    _, saved = _text_import(chart, row(31), raw=True)
    assert len([r for r in saved.find(0x0012)]) == 30
    verdict = chart.open(row(32), name="C:\\CHART.TXT", answers={"name of its manager": 7})
    assert verdict.error is not None and verdict.error.eip == 0x4836C7 and "to 0x00000072 " in str(verdict.error)
    assert struct.unpack("<III", bytes(chart.emu.read(0x5350C0, 12))) == (0xC0000005, 11, 0)  # SIGSEGV, SIG_DFL


def test_text_31_columns_with_only_a_manager_crash(chart):
    # IALayout (0x484904) walks one row of the field table for each of the file's columns, though the table has 30:
    # with 31 columns the 31st row is the next table's first, the manager's columns. A named import skips the
    # manager's columns and a file with no manager has nothing there, so either gives 30 fields. A manager without an
    # employee makes it a 31st field, and its entry in IALayout's 30-entry array (ebp-0x2D4, 24 bytes each) lands on
    # the saved ebp (30) and the return address (1): the routine returns to address 1.
    row = ",".join(f"a{i}" for i in range(31)).encode() + b"\r\n"
    data = row + row.replace(b"a", b"b")
    _, saved = _text_import(chart, data, employee=[4])
    assert len(saved.find(0x0012)) == 4  # after the conversion's four fields
    _, saved = _text_import(chart, data, employee=[4], manager=[7])
    assert saved is not None
    verdict = chart.open(data, name="C:\\CHART.TXT", answers={"name of its manager": 6},
                         dialogs={"PASTEDLG": textcorpus.match([], [7])}, probes=[textcorpus.NoSizeLimit()])
    assert verdict.error is not None and "access type 21 to 0x00000001 " in str(verdict.error)  # a fetch from 1
    data = b"".join(b",".join(b"c%d" % i for i in range(30)) + b"\r\n" for _ in range(2))
    _, saved = _text_import(chart, data, manager=[7])  # 30 columns: the 31st row isn't read
    assert saved is not None


def test_text_matches_names(chart):
    # The employee's name is the employee's columns in the order they were dropped, joined by spaces, and so is the
    # manager's; they match in any case, but a trailing space counts.
    data = (b"Smith,John,,Boss\r\n"
            b"Roe,Ann,JOHN SMITH,VP\r\n"
            b"Day,Cy,john smith,VP\r\n"
            b"Lee,Bo,Cy Day ,Clerk\r\n")
    _, saved = _text_import(chart, data, employee=[1, 0], manager=[2])
    assert _text_groups(saved) == ["1<-1.0 s0: John Smith,Boss", "2<1.1 s0: Ann Roe,VP / Cy Day,VP",
                                   "3<2.2 s3: Bo Lee,Clerk"]


def test_text_compares_30_characters_of_a_name(chart):
    data = (b"Alexander Maximilian Worthington III,\r\n"
            b"Bob,Alexander Maximilian WorthingtQQ\r\n"
            b"Cat,Alexander Maximilian Worthing\r\n")
    _, saved = _text_import(chart, data, employee=[0], manager=[1])
    assert _text_groups(saved) == ["1<-1.0 s0: Alexander Maximilian Worthington III", "2<1.1 s0: Bob",
                                   "3<2.2 s3: Cat"]


def test_text_names_compare_as_windows_compares_them(chart):
    # lstrcmpiA compares by Windows' sort keys (orgharness/collation.py): case is ignored in every letter of code page
    # 1252, ß is ss and Þ is TH, but accents, hyphens, apostrophes and a superscript's case bits count (² is not 2,
    # [MS-UCODEREF] CASE_UPPER_MASK). A manager's
    # name that matches no one makes a group that goes below the first box with no subordinates.
    data = ("Stra\u00dfe,\r\nAnn,STRASSE\r\n\u00c9mile,ann\r\nBob,\u00e9MILE\r\nCy,Emile\r\n"
            "\u00deor,Anne-Marie\r\nDi,THOR\r\nEd,Jo\u00b2\r\nJo2,Ann\r\n").encode("cp1252")
    _, saved = _text_import(chart, data, employee=[0], manager=[1])
    assert _text_groups(saved) == ["1<-1.0 s0: Stra\u00dfe", "2<1.1 s0: Ann", "3<2.2 s3: \u00c9mile / Jo2",
                                   "4<3.3 s2: Bob", "6<4.5 s2: \u00deor", "7<6.6 s2: Di", "5<3.4 s2: Cy",
                                   "8<5.8 s2: Ed"]


@pytest.mark.parametrize("a, b, flags, result", [
    # CompareStringA's results on Windows, from Wine's tests (dlls/kernel32/tests/locale.c): under word sort a hyphen
    # or apostrophe counts only after the letters; SORT_STRINGSORT (0x1000) sorts them as symbols.
    (b"-o", b"/m", 0, 3), (b"/m", b"-o", 0, 1), (b"-o", b"/m", 0x1000, 1), (b"'o", b"/m", 0, 3), (b"'o", b"-o", 0, 1),
    (b"a-", b"a", 0, 3), (b"`o", b"-m", 0, 1), (b"`o", b"-m", 0x1000, 3), (b"#", b".", 1, 1), (b"_", b".", 1, 3),
    (b"\xc6", b"AE", 0, 2), (b"ABC\xee", b"ABC\xff", 0, 1),
])
def test_compare_string_matches_windows(a, b, flags, result):
    from windowsharness import collation

    assert collation.compare(a, b, flags) == result


def test_char_upper_maps_a_character_to_one():
    # CharUpperA and CharLowerA change no string's length: ß has no one-letter capital and stays, and the bytes code
    # page 1252 leaves undefined stay.
    from windowsharness.user32 import _case_bytes

    assert _case_bytes(b"Stra\xdfe \xff\x9a\xe9\x81", True) == b"STRA\xdfE \x9f\x8a\xc9\x81"
    assert _case_bytes(b"\x9f\x8a\xc9ABC\x81", False) == b"\xff\x9a\xe9abc\x81"


@pytest.mark.parametrize("data, employee, manager, groups", [
    # The top group is the first not placed below a box: here the one the record whose manager is empty makes.
    (b"t,Ann,Z\r\nu,Bob,Ann\r\nv,Cy,Ann\r\nw,Z,\r\n", [1], [2],
     ["3<-1.0 s0: w,Z", "1<3.1 s0: t,Ann", "2<1.2 s3: u,Bob / v,Cy"]),
    # A group whose manager no record names goes below the first box with no subordinates, in the groups in the order
    # they were made.
    (b"R,\r\nA,R\r\nB,R\r\nC,Nobody\r\n", [0], [1], ["1<-1.0 s0: R", "2<1.1 s0: A / B", "3<2.2 s3: C"]),
    # Duplicate names: the first box of the name takes its subordinates.
    (b"R,\r\nA,R\r\nA,R\r\nC,A\r\n", [0], [1], ["1<-1.0 s0: R", "2<1.1 s0: A / A", "3<2.2 s3: C"]),
    # With no names, the first group has one box and the others ten, each below the first box with no subordinates.
    (b"".join(b"B%d\r\n" % i for i in range(25)), None, None,
     ["1<-1.0 s0: B0", "2<1.1 s0: " + " / ".join(f"B{i}" for i in range(1, 11)),
      "3<2.2 s3: " + " / ".join(f"B{i}" for i in range(11, 21)), "4<2.3 s3: " + " / ".join(f"B{i}" for i in range(21, 25))]),
    # Matching only the employee's columns, or only the manager's, is the same as no names.
    (b"A,x\r\nB,y\r\n", [0], [], ["1<-1.0 s0: A,x", "2<1.1 s0: B,y"]),
    # A chain: a group's style goes by its depth: rows at the top two levels, then pairs, then columns.
    (b"A,\r\nB,A\r\nC,B\r\nD,C\r\nE,D\r\n", [0], [1],
     ["1<-1.0 s0: A", "2<1.1 s0: B", "3<2.2 s3: C", "4<3.3 s2: D", "5<4.4 s2: E"]),
])
def test_text_tree(chart, data, employee, manager, groups):
    _, saved = _text_import(chart, data, employee=employee, manager=manager)
    assert _text_groups(saved) == groups


def test_text_groups_take_100_boxes(chart):
    # A group takes 100 boxes; the 101st subordinate of a manager makes a new group, which no box takes and so goes
    # below the first box with no subordinates.
    data = b"Boss,\r\n" + b"".join(b"S%d,Boss\r\n" % i for i in range(150))
    _, saved = _text_import(chart, data, employee=[0], manager=[1])
    groups = [(g.split(": ")[0], len(g.split(": ")[1].split(" / "))) for g in _text_groups(saved)]
    assert groups == [("1<-1.0 s0", 1), ("2<1.1 s0", 100), ("3<2.2 s3", 50)]


def test_text_dialog_drag_goes_to_the_window_with_the_capture(chart):
    # The column list captures the mouse when its button goes down (SetCapture, 0x4D7716) and lets it go when the
    # button comes up (ReleaseCapture, 0x4D86ED), so the moves and the release go to it wherever the mouse is
    # (user32.drag). Released above the list, over the dialog's label, the release still goes to the list, which drops
    # the column into its top slot, the manager's; released to the dialog, it would have dropped nothing. Taken out of
    # the list to the right and back, a column drops where the button comes up.
    seen = {}

    def script(d):
        from windowsharness import user32

        emu = d.emu
        listbox, label = (user32.GetDlgItem(emu, d.hwnd, i) for i in (textcorpus.LIST, 203))
        lx, ly = user32._screen_origin(emu, label)
        under = user32.window_at(emu, lx + 2, ly + 2)  # a static control is transparent: the dialog
        before = textcorpus._slots(d)
        x = textcorpus._i32(emu, textcorpus._i32(emu, textcorpus.STATE) + 0x24) + 20  # within the items
        d.drag(textcorpus.LIST, (x, before[2][1] + 8), (2, 2), to=203)
        seen["over the label"] = (under == d.hwnd, user32.GetCapture(emu), [count for count, _ in textcorpus._slots(d)])
        before = textcorpus._slots(d)
        ox, oy = user32._screen_origin(emu, listbox)
        width, _ = user32.windows(emu)[listbox].client_size
        start, end = (ox + x, oy + before[2][1] + 8), (ox + x, oy + before[1][1] + 8)
        user32.mouse_input(emu, [(*start, 0x0200, 0), (*start, 0x0201, 1), (ox + width + 20, start[1], 0x0200, 1),
                                 (*end, 0x0200, 1), (*end, 0x0202, 0)])
        seen["out and back"] = [count for count, _ in textcorpus._slots(d)]
        d.ok()

    chart.open(b"t,Ann,Z\r\nu,Bob,Ann\r\n", name="C:\\CHART.TXT", answers={"name of its manager": 6},
               dialogs={"PASTEDLG": script})
    assert seen["over the label"] == (True, 0, [1, 0, 1, 1, 0])  # column 0 is the manager's; its slot has gone
    assert seen["out and back"] == [1, 1, 1, 0]  # and column 1 the employee's


def test_text_dialog_list_scrolls_to_the_columns_below(chart):
    # PASTEDLG is 200 x 135 dialog units in 8-point Helv, whose base units are 6 x 13: 300 x 219 pixels inside, with
    # OK and Cancel at its foot. Its column list (10, 20, 180, 86) is 270 x 140 pixels with a border and both scroll
    # bars (style 0x50B10000), so 252 x 122 inside: the two name slots and five columns. The list scrolls through its
    # DC's viewport origin and its scroll bar, whose range it sets to its height (SetScrollInfo); a click on the
    # arrow moves it 16 pixels. A column further down is matched by scrolling to it, and dragged above the list,
    # which scrolls back, to its slot (textcorpus.drag_column).
    from windowsharness import user32

    seen = {}
    rows = []
    for k, (name, boss) in enumerate([("Ann", ""), ("Bob", "Ann"), ("Cy", "Bob"), ("Di", "Ann")]):
        cells = [f"x{k}{i}" for i in range(30)]
        cells[22], cells[27], cells[3] = name, boss, "Q" if boss else ""
        rows.append(",".join(cells) + "\r\n")
    match = textcorpus.match([22], [27, 3])

    def script(d):
        emu = d.emu
        listbox = user32.GetDlgItem(emu, d.hwnd, textcorpus.LIST)
        seen["sizes"] = (user32.windows(emu)[d.hwnd].client_size, user32.windows(emu)[listbox].client_size,
                         user32.windows(emu)[user32.GetDlgItem(emu, d.hwnd, 1)].rect)
        seen["range"] = user32._scroll_bar(emu, listbox, 1)[:3]
        user32.send(emu, listbox, textcorpus.WM_VSCROLL, textcorpus.SB_LINEDOWN, 0)
        seen["line"] = textcorpus._top(d)
        user32.send(emu, listbox, textcorpus.WM_VSCROLL, textcorpus.SB_LINEUP, 0)
        ok = d.ok
        d.ok = lambda: (seen.setdefault("slots", [n for n, _ in textcorpus._slots(d)[:2]]), ok())
        match(d)

    verdict = chart.open("".join(rows).encode(), name="C:\\CHART.TXT", answers={"name of its manager": 6},
                         dialogs={"PASTEDLG": script}, probes=[textcorpus.NoSizeLimit()])  # wide boxes
    assert verdict.error is None
    assert seen["sizes"] == ((300, 219), (252, 122), [225, 184, 60, 23])
    assert seen["range"] == [0, 532, 124] and seen["line"] == 16  # its items reach 533; a page is 124
    assert seen["slots"] == [2, 1]
    assert _text_groups(opx.parse(chart.save())) == ["1<-1.0 s0: x00,x01,x02,x04", "2<1.1 s0: x10,x11,x12,x14 / x30,x31,x32,x34",
                                                     "3<2.2 s3: x20,x21,x22,x24"]


@pytest.mark.parametrize("data", [
    b"A,A\r\n",  # its own manager
    b"R,\r\nA,B\r\nB,A\r\n",  # a loop beside the top
    b"R,\r\nB,Z\r\nA,R\r\n",  # B's group goes below the first box with no subordinates: B itself
])
def test_text_refuses_loops(chart, data):
    verdict, saved = _text_import(chart, data, employee=[0], manager=[1])
    assert verdict.shown[-1] == TEXT_REFUSED and saved is None


@pytest.mark.parametrize("data, employee, manager, names, boxes", [
    # The manager's column makes no field; the conversion keeps the first four fields defined, numbered by column, and
    # adds new ones with the lowest numbers not taken: here 1.
    (b"Ann,,Boss,x\r\nBob,Ann,Clerk,y\r\n", [0], [1], ["Name", "Comment 2", "Title", "Comment 1"],
     [["Ann", "", "Boss", "x"], ["Bob", "", "Clerk", "y"]]),
    # The employee's columns make one field, the first's; the others make none.
    (b"John,Q,Smith,,T1\r\nAnn,B,Roe,John Q Smith,T2\r\n", [0, 1, 2], [3], ["Name", "Comment 1", "Comment 2", "Title"],
     [["John Q Smith", "", "", "T1"], ["Ann B Roe", "", "", "T2"]]),
    # A field no box fills is still kept.
    (b"Ann,,Boss,p,q,r\r\nBob,,Clerk,s,t,u\r\n", None, None, ["Name", "Title", "Comment 1", "Comment 2"],
     [["Ann", "", "Boss", "p"], ["Bob", "", "Clerk", "s"]]),
    # With no employee's columns the records don't name their managers: the manager's column makes a field, with no text.
    (b"A,x,p\r\nB,y,q\r\n", [], [1], ["Name", "Title", "Comment 1", "Comment 2"],
     [["A", "", "p", ""], ["B", "", "q", ""]]),
])
def test_text_conversion_keeps_four_fields(chart, data, employee, manager, names, boxes):
    _, saved = _text_import(chart, data, employee=employee, manager=manager)
    parts = next(s for s, path in _sections(saved) if path[-1] == 0x4008 and 0x4005 in path)
    assert [bytes(r.payload[:-1]).decode() for r in parts.children if r.id == 0x0060] == names
    texts = []
    for item, depth in saved.root.walk():
        if item.id == 0x0051:
            texts.append([])
        elif item.id == 0x0060 and texts:
            texts[-1].append(bytes(item.payload[:-1]).decode())
    assert texts == boxes


# docs/format/versions.md: Org Plus for Windows 3.0, read from its disc

@pytest.mark.skipif(not orgplus3.available(), reason="the Org Plus 3.0 disc isn't here: set ORGPLUS3_ISO")
def test_org_plus_3_samples_are_the_discs():
    files = orgplus3.files()
    for name in ["SAMPLE2.OPX", "SAMPLE3.OPX", "TUTOR1.OPX", "TUTOR2.OPX"]:
        assert read(os.path.join(REPO, "Samples", "OrgPlus3", name)) == files[name]
    for name in ["3DGOLD.OPS", "3DGRAY.OPS"]:
        assert read(os.path.join(REPO, "Samples", "OPS", name)) == files[name]


@pytest.mark.skipif(not orgplus3.available(), reason="the Org Plus 3.0 disc isn't here: set ORGPLUS3_ISO")
def test_org_plus_3_exclude_amounts_dialog_has_two_lists():
    # docs/format/records/0x0099-field-flags.md: the template the 1995 build lost
    dialog = orgplus3.dialog(orgplus3.files()["OPW.EXE"], "IDD_EXCLAMOUNTS")
    assert dialog.caption == "Exclude Amounts"
    texts = {c.id: (c.kind, c.text) for c in dialog.controls if c.id != 0xFFFF}
    labels = [c.text for c in dialog.controls if c.kind == "static" and c.text]
    assert labels == ["I&nclude in Computations:", "E&xclude from Computations:"]
    assert texts[1002] == ("listbox", "") and texts[1007] == ("listbox", "")
    assert [texts[i][1] for i in (1003, 1004, 1005, 1006)] == ["Exclude A&ll", "&Exclude", "&Include", "Include &All"]
    assert texts[1001] == ("button", "Exclude from &counts")


# docs/format/versions.md: OrgPlus 4.0 and OrgPlus 5, read from their installers

_NO_ORGPLUS4 = pytest.mark.skipif(not orgplus45.available(4), reason="the OrgPlus 4.0 installer isn't here: set ORGPLUS4_INSTALLER")
_NO_ORGPLUS5 = pytest.mark.skipif(not orgplus45.available(5), reason="the OrgPlus 5 installer isn't here: set ORGPLUS5_INSTALLER")


def _joined(section, record_id):
    return b"".join(bytes(c.payload) for c in section.children if c.id == record_id)


@_NO_ORGPLUS4
def test_orgplus4_writes_the_classic_format():
    charts = orgplus45.charts(4)
    assert len(charts) == 46
    for name, data in charts.items():
        assert opx.footer_status(data) == (True, "ok"), name
        tree = opx.parse(data)
        assert _u16(tree.find(0x0002)[0], 2) == 2  # writer id: Org Plus for Windows
        assert _u16(tree.find(0x0FFD)[0], 0) == 4
        assert b"HumanConcepts" in bytes(tree.find(0x0D0A)[0].payload)
        assert not tree.find(0x4023) and not tree.find(0x0004)


@_NO_ORGPLUS4
def test_orgplus4_backgrounds_are_stored_once_and_referred_to_by_key():
    # docs/format/records/0x4016-backgrounds.md
    for name, data in orgplus45.charts(4).items():
        tree = opx.parse(data)
        keys = set()
        for section in tree.find(0x4020):
            stored = _joined(section, 0x00A3)
            assert struct.unpack("<I", bytes(section.children[0].payload))[0] == len(stored)
            assert all(len(c.payload) <= 0xFFFE for c in section.children if c.id == 0x00A3)
            found = orgplus45.background(stored)
            assert found["version"] == 0 and found["style"] in (0, 1, 2, 3)
            keys.add(found["key"])
        for rid in (0x00A1, 0x00A2):
            for item in tree.find(rid):
                assert struct.unpack("<I", bytes(item.payload))[0] in keys, name


@_NO_ORGPLUS4
def test_orgplus4_link_follows_its_field_text_and_length():
    # docs/format/records/0x009d-0x009e-link.md: a u32 length without the NUL, then the link and a NUL
    count = 0
    for data in orgplus45.charts(4).values():
        items = [item for item, _ in opx.parse(data).root.walk()]
        for i, item in enumerate(items):
            if item.id == 0x009D:
                length = items[i - 1]
                assert length.id == 0x009E
                # after the field's text and its style: nothing but text styles in between
                between = [x.id for x in items[i - 2::-1]]
                assert set(between[:between.index(0x0060)]) <= {0x4010, 0x0061}
                assert bytes(item.payload).endswith(b"\0")
                assert struct.unpack("<I", bytes(length.payload))[0] == len(item.payload) - 1
                count += 1
    assert count == 2215


@_NO_ORGPLUS4
def test_orgplus4_preserved_objects_are_32_bit():
    # docs/format/records/0x1000-preserved.md: object 0, the formula order, from 0x2000: a handle, 930 values of -1
    # (an empty order and empty dependents) and the empty flag 1; no other object reaches the file
    found = 0
    for data in orgplus45.charts(4).values():
        tree = opx.parse(data)
        assert not [i for i, _ in tree.root.walk() if 0x1000 <= i.id <= 0x13E7]
        for item, _ in tree.root.walk():
            if 0x2000 <= item.id <= 0x23E7:
                payload = bytes(item.payload)
                assert len(payload) == 3728 and payload[4:3724] == b"\xFF" * 3720
                assert struct.unpack_from("<I", payload, 3724)[0] == 1 and item.id == 0x2000
                found += 1
    assert found


@_NO_ORGPLUS5
def test_orgplus5_keeps_its_document_beside_a_preview():
    # docs/format/records/0x4023-embedded-document.md and 0x0004-document-header.md
    charts = {n: d for n, d in orgplus45.charts(5).items() if n.lower().endswith((".opx", ".opxt"))}
    assert len(charts) == 68
    for name, data in charts.items():
        assert opx.footer_status(data) == (True, "ok"), name
        tree = opx.parse(data)
        header = bytes(tree.root.children[0].payload) if tree.root.children[0].id == 0x0004 else None
        assert header is not None and len(header) in (24, 58, 72), name
        assert _u16(tree.find(0x0002)[0], 2) == 2 and _u16(tree.find(0x0FFD)[0], 0) == 34
        (section,) = tree.find(0x4023)
        assert all(len(c.payload) <= 0xFF00 for c in section.children)
        signature, own, body = orgplus45.document(_joined(section, 0x00AA))
        if own is not None:
            assert own[4:24] == header[4:24]
            if len(header) >= 48:
                assert own[4:48] == header[4:48]
        # the note after the root section, from every build that writes the longer header
        note = tree.slack
        if len(header) == 24:
            assert note == b""
        else:
            assert struct.unpack_from("<HH", note) == (0x0D0B, len(note) - 4)
            assert note[4:].startswith(b" Preview.") and note.endswith(b"\0")


@_NO_ORGPLUS5
def test_orgplus5_header_describes_the_import_a_chart_can_be_refreshed_from():
    # docs/format/records/0x0004-document-header.md: the hierarchy's id, then the import, its unique field and two dates
    imported = {}
    for name, data in orgplus45.charts(5).items():
        if not name.lower().endswith((".opx", ".opxt")):
            continue
        header = bytes(opx.parse(data).root.children[0].payload)
        if len(header) < 48:
            continue
        hierarchy = struct.unpack_from("<q", header, 12)[0]
        block = struct.unpack_from("<iidd", header, 24)
        if hierarchy == -1:
            assert block == (-1, -1, 0.0, 0.0), name
        else:
            imported[name.lower()] = block
    assert set(imported) == {"infoquest.opx", "tutorial3.opx", "tutorial4.opx", "tutorial6.opx"}
    for name, (source, field, first, last) in imported.items():
        assert source >= 0 and field >= 0, name
        assert (last == first) if name == "infoquest.opx" else (38 < (last - first) * 1440 < 39), name


@_NO_ORGPLUS5
def test_orgplus5_property_stream():
    # docs/format/property-stream.md: every stream is read to its end; the header counts the offices and gives the
    # project's kind; and the positions with no office are groups, which have no style for assistants (property 5)
    POSITION, OFFICE, PERSON, PROJECT = -39, -9, -8, -48
    groups = 0
    for name, data in orgplus45.charts(5).items():
        if not name.lower().endswith((".opx", ".opxt")):
            continue
        tree = opx.parse(data)
        header = bytes(tree.root.children[0].payload)
        (section,) = tree.find(0x4023)
        signature, _, body = orgplus45.document(_joined(section, 0x00AA))
        project, length = orgplus45.project(body)
        assert length == len(body) or signature == b"ov5", name
        assert (project.kind, project.id, project.get(2)) == (PROJECT, 0, struct.unpack_from("<I", header, 4)[0]), name
        assert struct.unpack_from("<I", header, 8)[0] == 0x000101F2
        items = list(project.walk())
        offices = {o.id: o.get(1) for o in items if o.kind == OFFICE}
        people = {o.id for o in items if o.kind == PERSON}
        assert people.issuperset(p for p in offices.values() if p is not None and p != -1), name
        if header[4] == 5:
            assert struct.unpack_from("<i", header, 20)[0] == len(offices), name
        for position in (o for o in items if o.kind == POSITION and o.id != -1):
            assert (position.id in offices) == (position.get(5) is not None), (name, position.id)
            groups += position.id not in offices
    assert groups > 0


def test_nothing_uses_the_picture_file_importers():
    # docs/format/pictures.md: the .BMP importer and the routine that opens a .WMF have no call, jump, pointer or export
    import pefile
    from windowsharness import binary, disasm
    image = pefile.PE(binary.path("ORGCHART.EXE"))
    mapped = image.get_memory_mapped_image()
    base = image.OPTIONAL_HEADER.ImageBase
    exports = [e.address + base for e in image.DIRECTORY_ENTRY_EXPORT.symbols]
    for importer in (0x461A24, 0x4CE1C1):
        assert disasm.callers(importer) == []
        assert struct.pack("<I", importer) not in mapped
        assert importer not in exports
    assert [disasm.function_start(c) for c in disasm.callers(0x44A49C)] == [0x4CE1C1]


@_NO_ORGPLUS5
def test_orgplus5_preview_opens_in_the_1995_build(chart):
    # The preview is a chart of the 1995 format: one box and a picture of the chart, which the program draws.
    verdict = chart.open(orgplus45.charts(5)["Tutorial1.opx"], metafile=True)
    assert verdict.accepted
    assert "Unwrap text in fields" in verdict.shown[0]
    calls = [call[0] for call in verdict.drawing["metafile"]]
    assert "StretchDIBits" in calls
    texts = [call[2][1] for call in verdict.drawing["metafile"] if call[0] == "Text"]
    assert texts == [b"This chart was created in OrgPlus 5 and cannot be edited in OrgPlus 4."]


COMANAGERS = os.path.join(REPO, "Samples", "Generated", "Structure", "CoManagers.opx")


def test_missing_canvas_defaults_are_a_new_charts(chart):
    # docs/format/structure.md#defaults: without the canvas defaults the program keeps those of a new chart
    data = read(COMANAGERS)
    boxes = Scene.of(chart.open(data, metafile=True)).boxes
    wide = mutate.edit(data, ["set=0x0054#0:14:u16=100"])
    assert Scene.of(chart.open(wide, metafile=True)).boxes != boxes
    assert Scene.of(chart.open(mutate.edit(wide, ["delete=0x0054#0"]), metafile=True)).boxes == boxes
    stripped = mutate.edit(data, [f"delete=0x{rid:04X}#0" for rid in (0x0053, 0x0054, 0x0056, 0x0092, 0x0093)])
    assert Scene.of(chart.open(stripped, metafile=True)).boxes == boxes
    # A box with no border, shadow or line records of its own takes the canvas's, or with none a new chart's: a single
    # black border, no shadow, and a solid black line 2 thick with no shadow. The program saves them back so.
    tree = trees.build([[]], texts={1: "B1", 2: "B2"})
    ids = (0x0053, 0x0056, 0x0092, 0x0093)
    own = [f"delete=0x{rid:04X}#{k}" for rid in ids for k in range(sum(1 for i, _ in opx.parse(tree).root.walk()
                                                                        if not i.is_section and i.id == rid) - 1, 0, -1)]
    odd = ["set=0x0053#0:2:u16=14", "set=0x0092#0:0:hex=1000010000000500050000000000ff00", "set=0x0056#0:4:u16=6",
           "set=0x0093#0:0:hex=1000010000000500050000000000ff00"]

    def saved(edits):
        verdict = chart.open(mutate.edit(tree, edits), save=True)
        assert verdict.accepted and not verdict.shown
        return [bytes(i.payload).hex() for i, _ in opx.parse(verdict.saved).root.walk() if not i.is_section and i.id in ids]

    assert saved(odd + own) == ["10000e00000016000100000000000000", "1000010000000500050000000000ff00",
                                "0e00010006000000000000000000", "1000010000000500050000000000ff00"] + [
                                "10000e00000016000100000000000000", "1000010000000500050000000000ff00"] * 2
    assert saved(own + [f"delete=0x{rid:04X}#0" for rid in ids]) == saved([])


@pytest.mark.parametrize("kind", [5, 6, 7])
def test_unknown_field_kinds_are_read_as_text(chart, kind):
    # docs/format/records/0x0010-0x0012-field-definitions.md: OrgPlus 4's link fields (kind 6) open as text fields
    data = read(COMANAGERS)
    verdict = chart.open(mutate.edit(data, [f"set=0x0012#1:0:u16={kind}"]), save=True)
    assert verdict.accepted and not verdict.shown
    assert [_u16(item, 0) for item in opx.parse(verdict.saved).find(0x0012)] == [1, 2, 2, 2]


def _scene_of(chart, tree, styles=None, edits=()):
    data = mutate.edit(trees.build(tree, texts={n: f"B{n}" for n in range(1, 40)}, styles=styles), list(edits))
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted and not verdict.shown
    return Scene.of(verdict)


def test_assistants_co_managers_and_org_plus_styles_mixed(chart):
    # docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32, #a-lone-co-manager,
    # docs/format/layout-styles.md#styles-the-program-changes-as-it-lays-out, docs/rendering/columns.md
    # A lone co-manager is an ordinary box: its stem from 1 below its outline, no second joining line
    assert ((612, 235), (612, 257)) in _scene_of(chart, ["M", [], []]).lines
    # Style 24 assistants of a co-manager are drawn as style 25, either side of the line under it
    boxes = _scene_of(chart, ["M", ("A", []), ("A", []), []], styles={2: 24}).boxes
    assert (536, 258, 589, 309) in boxes and (635, 258, 688, 309) in boxes
    # A style 19 group below the assistants' silent position is a plain stack
    assert ((610, 258), (663, 258)) in _scene_of(chart, [("A", []), [], []], styles={1: 25, 2: 19}).lines
    # A chain beside a box in a column goes right of it, away from the line
    boxes = _scene_of(chart, [[("A", []), ("A", [])], []], styles={1: 2, 2: 24}).boxes
    assert (599, 183, 652, 234) in boxes and (676, 183, 729, 234) in boxes
    # Beside a stacked manager: 2 lower, the link to its rectangle, the line below from its rectangle's bottom
    scene = _scene_of(chart, [[("A", []), []]], styles={1: 6, 2: 24, 3: 0})
    assert (548, 185, 601, 236) in scene.boxes and ((601, 200), (624, 200)) in scene.lines
    assert ((649, 217), (649, 282)) in scene.lines
    # A tall assistant: the link at the manager's middle, the row below under the assistant
    data = trees.build([("A", []), []], texts={1: "B1", 2: ["Research", "Product Manager", "Ann"], 4: "B4"}, styles={1: 24, 2: 0})
    scene = Scene.of(chart.open(data, metafile=True))
    assert ((600, 111), (623, 111)) in scene.lines and ((742, 138), (742, 249)) in scene.lines
    # A hung column below assistants lines up with the manager, its stem unclipped
    scene = _scene_of(chart, [("A", []), []], styles={1: 25, 2: 12})
    assert (610, 258, 663, 309) in scene.boxes
    assert ((636, 186), (636, 235)) in scene.lines and scene.line_clips[scene.lines.index(((636, 186), (636, 235)))] is None
    # A hung line clears what is below by its outline: 26 from the row box under border 14
    scene = _scene_of(chart, [[[], []], [], [[]]], styles={1: 12}, edits=["set=0x0053#*:2:u16=14"])
    assert ((523, 226), (523, 414)) in scene.lines
    # Split rows: the fourth box's subtree 46 from the second's, across the trunk
    assert (610, 280, 663, 331) in _scene_of(chart, [[], [[]], [], [[], []]], styles={1: 8, 2: 0, 3: 8}).boxes


def test_silent_position_stands_in_its_row(chart):
    # docs/rendering/rows.md#silent-positions: OrgPlus 4's silent position in an ordinary group stands on the joining
    # line between its neighbours, and its group hangs from the row's lowest outline, as a box's would
    scene = _scene_of(chart, [[], ("S", [[]]), []])
    assert sorted(scene.boxes) == [(536, 161, 589, 212), (586, 86, 639, 137), (586, 258, 639, 309), (635, 161, 688, 212)]
    assert ((562, 160), (612, 160)) in scene.lines and ((612, 160), (612, 258)) in scene.lines
    # Alone in its row it hangs its group straight from the line: 22 below it, then 23 to the boxes
    scene = _scene_of(chart, [("S", [[], []])])
    assert sorted(scene.boxes)[0][1] == 205 and ((573, 182), (612, 182)) in scene.lines


def test_column_below_silent_position_leaves_its_line(chart):
    # docs/rendering/rows.md#silent-positions: a column's line runs on from the silent position's x, unclipped
    scene = _scene_of(chart, [("S", [[], [], []])], styles={2: 2})
    assert ((587, 137), (587, 160)) in scene.lines and ((587, 160), (587, 230)) in scene.lines
    assert scene.line_clips[scene.lines.index(((587, 160), (587, 230)))] is None


def test_silent_position_takes_a_row_of_a_column(chart):
    # docs/rendering/rows.md#in-a-column: in a column a silent position takes a row of no height, offset 16 below the
    # outline above, and the next box stands as far below it; every branch ends where the last box's does
    scene = _scene_of(chart, [[[], ("S", []), []]], styles={2: 2})
    above, below = sorted(b for b in scene.boxes if b[1] > 183)
    line = above[0] - 23
    assert ((line, above[3] + 15), (above[0], above[3] + 15)) in scene.lines
    assert below[1] == above[3] + 30 and below[0] == above[0]
    # Below a silent position with a subtree, the next box stands offset 16 below the subtree's outline
    scene = _scene_of(chart, [[("S", [[], []]), []]], styles={2: 2})
    row = [b for b in scene.boxes if b[1] > 234]
    last = max(row, key=lambda b: b[1])
    assert last[1] == max(b[3] for b in row if b is not last) + 16
    # In fours, a silent position left of the second line narrows the middle by two: that line stands 45 right of the
    # second box, not 47
    scene = _scene_of(chart, [[[], [], ("S", [[], []]), []]], styles={2: 4})
    first, second, fourth = sorted(b for b in scene.boxes if b[1] == 258)
    assert fourth[0] - 23 - second[2] == 45


def test_a_column_below_the_assistants_silent_position_is_drawn_unclipped(chart):
    # docs/rendering/assistants-and-co-managers.md#the-silent-position-and-what-hangs-from-it: a text list (or pairs)
    # below the silent position after the assistants carries its line on unclipped
    scene = Scene.of(chart.open(read(os.path.join(REPO, "Samples", "Generated", "Org", "EmptyAssistant.opx")), metafile=True))
    clips = {tuple(sorted(line)): clip for line, clip in zip(scene.lines, scene.line_clips)}
    assert not clips[((612, 853), (612, 941))]
    assert clips[((612, 782), (612, 853))]


def test_the_title_placeholder_isnt_printed(chart):
    # docs/rendering/drawing.md#the-title: part 1 reading "Chart Title", in any case, isn't printed, but its line keeps
    # its room
    data = read(os.path.join(REPO, "Samples", "Generated", "TextImport", "Tab.opx"))

    def printed(title):
        scene = Scene.of(chart.open(opx.fix_footer(data.replace(b"Chart Title", title)), metafile=True))
        return [t.text for t in scene.texts if t.y < 80], min(b[1] for b in scene.boxes)

    assert printed(b"Chart Title") == ([], 86)
    assert printed(b"chart title") == ([], 86)
    assert printed(b"Chart Titlf") == (["Chart Titlf"], 86)


def _hidden_scene(chart, tree, hidden, styles=None, border=None):
    # A tree with the numbered boxes hidden (0x0051 offset 6) and, if given, every box's border set
    f = opx.parse(trees.build(tree, texts={n: [f"b{n}"] for n in range(1, 40)}, styles=styles))
    box = None
    for record in f.records():
        if record.id == 0x0050:
            box = struct.unpack_from("<H", record.payload)[0]
        elif record.id == 0x0051 and box in hidden:
            struct.pack_into("<H", record.payload, 6, 1)
        elif record.id == 0x0053 and border is not None:
            struct.pack_into("<H", record.payload, 2, border)
    verdict = chart.open(opx.serialize(f), metafile=True)
    assert verdict.accepted
    return Scene.of(verdict)


def test_a_hidden_box_isnt_drawn_and_its_lines_meet_its_borders_outside(chart):
    # docs/rendering/drawing.md#hidden-boxes: a hidden box keeps its place, isn't drawn, and its lines meet its border's
    # outside; a drop to one with a group below runs on to its stem
    scene = _hidden_scene(chart, [[], [[]], []], {3})
    assert len(scene.boxes) == 4 and "b3" not in [t.text for t in scene.texts]
    assert ((612, 160), (612, 235)) in scene.lines and ((612, 235), (612, 280)) in scene.lines
    scene = _hidden_scene(chart, [[], [], []], {3})
    assert ((612, 160), (612, 182)) in scene.lines
    # With 8-wide borders the drawn box's lines would end at 198 and start at 255
    scene = _hidden_scene(chart, [[], [[]], []], {3}, border=14)
    assert ((612, 172), (612, 259)) in scene.lines and ((612, 259), (612, 307)) in scene.lines
    # A column below a hidden box hangs from its centre
    scene = _hidden_scene(chart, [[], [[]], []], {3}, styles={2: 2})
    assert ((612, 235), (612, 305)) in scene.lines and (634, 280, 684, 331) in scene.boxes


def _hidden_lines(chart, tree, hidden, styles, border=None):
    # The lines of a tree with hidden boxes: {((x1, y1), (x2, y2)): (pen width, clip)}, each way round
    scene = _hidden_scene(chart, tree, hidden, styles=styles, border=border)
    lines = {}
    for (a, b), pen, clip in zip(scene.lines, scene.line_pens, scene.line_clips):
        lines[(a, b)] = lines[(b, a)] = (pen["width"], clip)
    return lines


def test_lines_run_past_hidden_boxes_as_the_program_draws_them(chart):
    # docs/rendering/drawing.md#hidden-boxes, arrangement by arrangement
    tree = [[], [[]], [], [[], []]]
    # A column: the branch to a hidden box with a group below runs, unclipped, to its centre; the line below starts at
    # its middle rounded up
    lines = _hidden_lines(chart, tree, {3}, {1: 2})
    assert lines[((575, 275), (623, 275))] == (2, None)
    assert lines[((623, 276), (623, 347))][1][1] == 276
    # Fours: in the last row, which is laid out after the branches, it stops at the border's outside, unclipped
    lines = _hidden_lines(chart, tree, {3}, {1: 4})
    assert lines[((508, 208), (530, 208))] == (2, None) and ((556, 209), (556, 280)) in lines
    # A stack: a hidden box in the middle cuts the frame, a line of pen 0 down the cut
    lines = _hidden_lines(chart, tree, {3}, {1: 6})
    assert ((676, 183), (676, 232)) in lines and ((676, 376), (676, 553)) in lines and ((676, 183), (676, 553)) not in lines
    assert lines[((612, 233), (612, 375))] == (0, None)
    # A listed stack with its first box hidden: the horizontal stops at the frame's outside
    lines = _hidden_lines(chart, [[[], []], [], [[]]], {2}, {1: 7})
    assert ((685, 295), (663, 295)) in lines and ((662, 183), (662, 506)) in lines
    # A trunk: the drop through a hidden box is unclipped right of the trunk, clipped left of it
    lines = _hidden_lines(chart, tree, {3, 5}, {1: 8})
    assert lines[((715, 160), (715, 235))] == (2, None) and lines[((545, 160), (545, 235))][1] is not None
    # A chain: from the manager out, the link reaching a hidden assistant runs through it
    lines = _hidden_lines(chart, [("A", []), ("A", []), [], []], {3}, {1: 24})
    assert ((544, 111), (567, 111)) in lines and ((567, 111), (641, 111)) in lines
    # A hidden box enclosing its group: the drop ends W above its hairline, which is still drawn (border 22, W 8)
    lines = _hidden_lines(chart, [[[], []], []], {2}, {1: 0, 2: 19}, border=22)
    assert ((569, 172), (569, 251)) in lines and lines[((544, 259), (594, 259))][0] == 1
    # A column whose last box is hidden: every branch ends at its border's outside (border 12, 2 left of 600)
    lines = _hidden_lines(chart, [[], [], []], {4}, {1: 2}, border=12)
    assert all(((576, y), (598, y)) in lines for y in (214, 285, 356))


def _silent_gap(chart, first, second):
    # Two silent positions under a box: how far the second's line stands from the furthest right of the first's subtree
    scene = _scene_of(chart, [[("S", first), ("S", second)]], styles={3: 2, 4: 2, 5: 2, 6: 2, 7: 2})
    joining = [(a, b) for a, b in scene.lines if a[1] == b[1] == 257]
    s1, s2 = min(min(a[0], b[0]) for a, b in joining), max(max(a[0], b[0]) for a, b in joining)
    return s2 - max(b[2] for b in scene.boxes if b[1] > 257 and s1 < b[0] < s2)


def test_column_below_silent_position_is_packed_box_by_box(chart):
    # docs/rendering/rows.md#silent-positions: beside a box below the second silent position's line the first's column
    # stands 23 off; beside the line itself, as a subtree below the first box of a longer column does, 24
    over_box = [[[], [], []]]
    assert _silent_gap(chart, [[[]], []], over_box) == 24
    assert _silent_gap(chart, [[], [[]], []], over_box) == 23
    assert _silent_gap(chart, [[], [[]]], over_box) == 23  # below the last box, though below everything beside it
    assert _silent_gap(chart, [[[]]], over_box) == 23
    assert _silent_gap(chart, [[], [[]], []], [[], [], []]) == 24  # beside a column's line all the way down


def _own_spacing(tree, spacing):
    return generate._spacing_edits(tree, spacing)


def test_group_spacing_is_its_last_boxs_record(chart):
    # docs/format/records/0x0054-box-layout.md#a-boxs-record-sets-its-groups-spacing: each box's 0x0054 sets its group's
    # gaps, so the last box's wins; boxes without one leave the canvas's
    last = _scene_of(chart, [[], []], edits=_own_spacing([[], []], {2: {10: 40, 12: 10}, 3: {10: 5, 12: 30}}))
    assert {b[1] for b in last.boxes if b[1] > 86} == {137 + 1 + 5 + 30 + 1}
    first = _scene_of(chart, [[], [], []], edits=_own_spacing([[], [], []], {2: {14: 60}}))
    row = sorted(b for b in first.boxes if b[1] > 86)
    assert row[1][0] - row[0][2] == 60 + 2 and row[2][0] - row[1][2] == 60 + 2
    # Not the parent's: the top box's own spacing moves it down, and its children keep the canvas's
    top = _scene_of(chart, [[]], edits=_own_spacing([[]], {1: {10: 40, 12: 10}}))
    assert sorted(b[1] for b in top.boxes) == [92, 92 + 51 + 1 + 22 + 22 + 1]


def test_converting_resets_group_spacing_to_a_new_charts(chart):
    # docs/format/versions.md#opening-a-chart-from-another-edition: another edition's chart gets a new chart's spacing,
    # whatever its boxes' records and the canvas say
    data = mutate.edit(trees.build([[], []], texts={n: f"B{n}" for n in range(1, 4)}), ["set=0x0054#0:12:u16=40", "set=0x0002#0:2:u16=2"])
    verdict = chart.open(data, metafile=True)
    assert verdict.accepted and any("Change the spacing between boxes" in s for s in verdict.shown)
    assert {b[1] for b in Scene.of(verdict).boxes if b[1] > 86} == {183}


@_NO_ORGPLUS5
def test_the_1995_build_never_reads_a_writer_note(chart):
    # docs/format/records/0x0d0b-writer-note.md: OrgPlus 5's note, after the root section, is only checksummed
    checked = 0
    for data in orgplus45.charts(5).values():
        end = len(data) - opx.FOOTER_SIZE
        start = next((p for p in range(end - 4, 0, -1) if struct.unpack_from("<HH", data, p) == (0x0D0B, end - p - 4)), None)
        if start is None:
            continue
        trace = ReadTrace()
        assert chart.open(data, probes=[trace]).accepted
        assert not [o for o in range(start, end) if trace.reads.get(o)]
        assert all(o in trace.checksummed for o in range(start, end))
        checked += 1
        if checked == 3:
            break
    assert checked == 3


# docs/reverse-engineering/program.md#org-plus-for-windows-30: OPW.EXE's code, read statically

_NO_DISC = pytest.mark.skipif(not orgplus3.available(), reason="the Org Plus 3.0 disc isn't here: set ORGPLUS3_ISO")


def _opw(segment, offset, count):
    """OPW.EXE's instructions from segment:offset, as (address, text) with the annotation dropped."""
    lines = orgplus3.program().disassemble(segment, offset, count, stop=False)
    return [(line.split()[0], " ".join(line.split(";")[0].split()[1:])) for line in lines]


def _opw_text(segment, offset, count):
    return [text for _, text in _opw(segment, offset, count)]


@_NO_DISC
def test_org_plus_3_writes_class_0x6f_objects_below_1000_as_records_0x1000_on():
    # docs/format/records/0x1000-preserved.md: the writer counts class 0x6F, skips ids from 1000, adds 0x1000
    code = _opw_text(9, 0x5E92, 120)
    assert code.count("push 0x6f") == 3
    assert "cmp word ptr [bp - 0x10], 0x3e8" in code
    assert code[code.index("add ax, 0x1000") - 1] == "mov ax, word ptr [bp - 0x10]"
    assert "lcall 9, 0xaab0" in code


@_NO_DISC
def test_org_plus_3_calculation_order_is_1864_bytes_reset_to_ffff_and_no_order():
    # docs/format/records/0x1000-preserved.md: object 0's size, and its reset
    assert "push 0x748" in _opw_text(24, 0x0974, 30)
    reset = _opw_text(24, 0x0A78, 80)
    assert "mov word ptr es:[bx + 0x746], 1" in reset
    assert reset.count("mov word ptr es:[bx], 0xffff") == 2
    strings = orgplus3.strings(orgplus3.files()["OPW.EXE"])
    assert strings[9041].startswith("OPW has detected a circular reference among formulas")


@_NO_DISC
def test_org_plus_3_formula_functions_are_numbered_from_1_and_named():
    # docs/format/records/0x0013-formula.md: 2 counts every box, 3 only non-zero values
    strings = orgplus3.strings(orgplus3.files()["OPW.EXE"])
    assert [strings[9000 + n] for n in range(1, 11)] == [
        "Average", "Count", "Non-zero Count", "Fraction of Total", "Maximum", "Minimum", "Product",
        "Standard Deviation", "Total", "Variance"]
    assert [strings[9016 + n] for n in range(11)] == [
        "All Mgrs Exclusive", "All Mgrs Inclusive", "Branch and Mgr", "Branch Excl. Mgr", "Co-workers",
        "Current Mgr", "Dir Subordinates", "Dir Sub and Mgr", "Entire Chart", "Level", "Top of Chart"]
    # the formula composer switches on function - 1 and on the scope to the names
    ne = orgplus3.program()

    def names(table, count):
        targets = struct.unpack_from(f"<{count}H", ne.code(24), table)
        return [ne.disassemble(24, target, 1)[0].split("'")[1] for target in targets]

    assert _opw_text(24, 0x5F8D, 1) == ["sub ax, 1"]
    assert names(0x5FA1, 10) == [
        f"@{name}(" for name in ["avg", "cnt", "cmp", "fot", "max", "min", "prd", "std", "sum", "var"]]
    assert names(0x60F9, 11) == [
        f"{name}," for name in ["ame", "ami", "brn", "bre", "sib", "mgr", "sub", "sui", "all", "lvl", "top"]]
    # the accumulator's jump table is indexed by function - 1; its count cases test 2 and 3
    assert _opw_text(24, 0x1C18, 2) == ["sub ax, 1", "cmp ax, 9"]
    count = dict(_opw(24, 0x1C63, 30))
    assert count["24:1C66"] == "add word ptr [bx + 0x1e], 1"  # 2: every box
    assert count["24:1C6E"] == "fld qword ptr [0x326e]"  # 3: compared with 0.0 first
    assert count["24:1C8F"] == "cmp ax, 2" and count["24:1C97"] == "cmp ax, 3"
    assert ne.code(26)[0x326E:0x3276] == bytes(8)


def test_the_1995_build_numbers_formula_functions_from_1():
    # docs/format/records/0x0013-formula.md: the accumulator decrements before its jump table
    from windowsharness import disasm
    lines = [line.split(": ", 1)[1] for line in disasm.lines(0x502E7B, 5)]
    assert lines[0] == "dec dword ptr [ebp - 0x10]" and lines[1] == "cmp dword ptr [ebp - 0x10], 9"
    # docs/format/records/0x0ffc-print-time-code.md: the head-count fields are @cnt(brn) and @cnt(bre)
    for address, scope in [(0x5074B7, 2), (0x5074F0, 3)]:
        text = [line.split(": ", 1)[1] for line in disasm.lines(address, 30)]
        assert "mov dword ptr [eax], 2" in text and f"mov dword ptr [eax + 4], {scope}" in text


@_NO_DISC
def test_org_plus_3_predefined_formulas_are_sum_and_average_of_branch_and_product_of_managers():
    # docs/format/records/0x0013-formula.md: (function, scope) pairs stored as codes 2, 3, 4
    code = _opw_text(24, 0x50B0, 60)
    pairs, function, scope = [], None, None
    for text in code:
        if text.startswith("cmp word ptr [bp + 0xc], "):
            function = int(text.rsplit(", ", 1)[1])
        elif text.startswith("cmp word ptr [bp + 0xe], "):
            scope = int(text.rsplit(", ", 1)[1])
        elif text.startswith("mov word ptr es:[bx + 2], ") and text[-1] in "234":
            pairs.append((int(text[-1]), function, scope))
    assert pairs == [(2, 9, 2), (3, 1, 2), (4, 7, 1)]


@_NO_DISC
def test_org_plus_3_opens_opw_files_as_its_object_store():
    # docs/format/opw.md: OPW is kind 3, and the store's header must start 2, -1
    ne = orgplus3.program()
    assert [ne.string(0xA63 + 4 * n) for n in range(4)] == ["OPW", "TAB", "OPS", "OPX"]
    code = dict(_opw(16, 0x4573, 10))
    assert code["16:4587"] == "mov word ptr [bp - 0x252], 3"
    opener = _opw_text(10, 0x7A2E, 100)
    assert "mov word ptr [bp - 6], 0xca" in opener
    assert "cmp word ptr es:[bx], 2" in opener and "cmp ax, 0xffff" in opener
    strings = orgplus3.strings(orgplus3.files()["OPW.EXE"])
    assert strings[2036] == "Organization Chart (OPX) (*.OPX;*.OPW)|*.opx;*.opw|"
    assert strings[88].startswith("This file will be saved in the OPX format")


@_NO_DISC
def test_org_plus_3_native_data_is_opx_when_bytes_4_to_7_are_uocf():
    # docs/format/embedding.md#microsoft-organization-chart-10
    ne = orgplus3.program()
    assert ne.string(0x14D6) == "UOCF"
    code = orgplus3.program().disassemble(18, 0x6D2A, 40, stop=False)
    assert any("0x14d6" in line for line in code) and any("lstrcmpi" in line for line in code)


@_NO_DISC
def test_org_plus_3_writes_writer_id_2_no_password_and_no_print_time_code():
    # docs/format/versions.md#what-org-plus-for-windows-30-writes
    versions = dict(_opw(9, 0x55A5, 20))
    assert versions["9:55B5"] == "mov word ptr es:[bx + 2], 2"
    assert versions["9:55C6"] == "mov word ptr es:[bx + 4], 0x3f2"
    password = dict(_opw(9, 0x54FD, 20))
    assert password["9:550D"] == "mov word ptr es:[bx], 0x90"
    assert password["9:5515"] == "mov word ptr es:[bx + 2], 0"
    writer = orgplus3.program().listing(9)
    assert not any("push   0xffc" in line for line in writer)
    assert any("push   0xffd" in line for line in writer)


@_NO_DISC
def test_org_plus_3_converts_print_time_codes_to_count_formulas():
    # docs/format/records/0x0ffc-print-time-code.md: @cnt(brn) and @cnt(bre), labelled CntBrnMgr and CntBrnNoMgr
    for offset, scope in [(0x62CE, 2), (0x6322, 3)]:
        code = _opw_text(24, offset, 30)
        assert "mov word ptr es:[bx], 2" in code and f"mov word ptr es:[bx + 2], {scope}" in code
    strings = orgplus3.strings(orgplus3.files()["OPW.EXE"])
    assert (strings[1560], strings[1561]) == ("CntBrnMgr", "CntBrnNoMgr")
    assert strings[131] == "Print time codes were encountered in your file, and their fields have been replaced by counts."


def test_the_1995_build_refuses_an_opw_file_that_is_not_a_store(chart):
    # docs/format/opw.md: .OPW goes to the store opener, not the OPX reader
    verdict = chart.open(b"UOCF" + bytes(200), name="C:\\CHART.OPW")
    assert "probably not an Org Plus file" in " ".join(verdict.shown)


# Org Plus for Windows 3.0's OPW.EXE, run by windowsharness.win16 (docs/reverse-engineering/program.md#org-plus-for-windows-30)

_NO_OPW = pytest.mark.skipif(not orgplus3.available(), reason="the Org Plus 3.0 disc isn't here: set ORGPLUS3_ISO")
_OPW = []


def _opw_app():
    from orgharness.opw import OrgPlus

    if not _OPW:
        _OPW.append(OrgPlus())
    return _OPW[0]


@_NO_OPW
def test_org_plus_3_import_calls_match_their_handlers():
    from orgharness import win16check

    assert win16check.main([]) == 0


@_NO_OPW
def test_org_plus_3_opens_and_saves_its_samples_as_its_style_files_are():
    # OPW.EXE's save adds what its own style files hold and the disc's OPX samples lack: the chart frame (0x0095,
    # 0x0096), 0x009B, 0x0098 = 0 (automatic recalculation) and a 0x1000 calculation order with no order
    files = orgplus3.files()
    style = opx.parse(files["3DGOLD.OPS"])
    for name in ["SAMPLE2.OPX", "SAMPLE3.OPX", "TUTOR1.OPX", "TUTOR2.OPX"]:
        verdict = _opw_app().open(files[name], save=True)
        assert verdict.accepted and not verdict.shown, name
        before, after = opx.parse(files[name]), opx.parse(verdict.saved)
        for record_id in (0x0095, 0x0096, 0x0098, 0x009B, 0x1000):
            assert not before.find(record_id) and len(after.find(record_id)) == 1 == len(style.find(record_id))
        assert bytes(after.find(0x0098)[0].payload) == bytes(style.find(0x0098)[0].payload) == b"\x04\x00\x00\x00"
        order = bytes(after.find(0x1000)[0].payload)
        assert len(order) == 1864 and order[2:1862] == b"\xff" * 1860 and order[1862:] == b"\x01\x00"


@_NO_OPW
def test_org_plus_3_checks_the_footer():
    # docs/format/container.md: a byte changed under the footer's checksums
    data = bytearray(orgplus3.files()["SAMPLE3.OPX"])
    data[len(data) // 2] ^= 0xFF
    verdict = _opw_app().open(bytes(data))
    assert verdict.code == 0x5EF and verdict.shown == ["File appears to be damaged (Bad CRC).\nPress F1 for Help."]
    verdict = _opw_app().open(b"UOCF and nothing else")
    assert verdict.code == 0x5DD and verdict.message.startswith("This file does not appear to be a properly formatted")


_SALARY, _TEAM = 2, 3  # the fields Define Labels adds to SAMPLE3.OPX's Name and Title


def _opw_formula_chart():
    """SAMPLE3.OPX with two amount fields made through Edit > Define Labels...: Salary, and Team computed by the
    Options... dialog as Total of Salary over Dir Subordinates. Returns the saved file and the lists the dialog
    offered."""
    from orgharness.opw import DEFINE_LABELS

    offered = {}

    def options(d):
        d.click(1021)  # Computed number
        offered.update({k: d.controls()[k]["items"] for k in (1023, 1024, 1025)})
        d.select_text(1023, "Total")
        d.select_text(1024, "Salary")
        d.select_text(1025, "Dir Subordinates")
        d.ok()

    def define(d):
        for name in ("Salary", "Team"):
            d.set_text(107, name)
            d.click(204)  # Amounts
            d.click(100)  # Define
        d.select(105, d.controls()[105]["items"].index("Team"))
        d.click(210)  # Options...
        d.ok()  # defines the label the selection put back in the edit box
        d.ok()

    opw = _opw_app()
    assert opw.open(orgplus3.files()["SAMPLE3.OPX"]).accepted
    opw.command(DEFINE_LABELS, {"DEFINEFIELDS": define, "AMOUNTSOPTIONS": options})
    assert opw.w.messages == ["Add your new label(s) to all the boxes in your chart?\n\n(To add new labels to some "
                              "but not all boxes, click No below, select the boxes, then choose Label Setup from "
                              "the Edit menu.)"]
    return opw.save(), offered


@_NO_OPW
def test_org_plus_3_formula_dialog_writes_the_formula_and_its_order():
    # docs/format/records/0x0013-formula.md, 0x1000-preserved.md
    saved, offered = _opw_formula_chart()
    strings = orgplus3.strings(orgplus3.files()["OPW.EXE"])
    assert offered[1023] == [strings[9000 + n] for n in range(1, 11)]
    assert offered[1024] == ["Salary"]
    assert offered[1025] == [strings[9016 + n] for n in range(11)]
    chart = opx.parse(saved)
    assert [bytes(r.payload) for r in chart.find(0x0013)] == [b"\x05\x00\x00\x00\xff@sum(sub,\x01\x02)\x00"]
    order = bytes(chart.find(0x1000)[0].payload)
    slots = struct.unpack_from("<30H", order, 2)
    rows = [struct.unpack_from("<30H", order, 62 + 60 * f) for f in range(30)]
    # field numbers count from 1 here, though the formula's reference counts from 0
    assert slots[:2] == (_TEAM + 1, 0xFFFF) and order[1862:] == b"\x00\x00"
    assert {f: row[0] for f, row in enumerate(rows) if row[0] != 0xFFFF} == {_SALARY + 1: _TEAM + 1}


def _opw_boxes(chart):
    """(group id, box number, parent (group, box), the box's 0x4008) for every box."""
    out = []
    for section, _ in chart.root.walk():
        if section.id != 0x4006:
            continue
        for item in section.children:
            if item.id == 0x0041:
                group, _, parent_group, parent_box = struct.unpack_from("<HHhH", item.payload, 2)
            elif item.id == 0x4007:
                for child in item.children:
                    if child.id == 0x0050:
                        number = _u16(child, 0)
                    elif child.id == 0x4008:
                        out.append((group, number, (parent_group, parent_box), child))
    return out


def _opw_field(text, index):
    records, current = [], None
    for item in text.children:
        if item.id == 0x0011:
            current = _u16(item, 0)
        elif current == index:
            records.append(item)
    return records


@pytest.mark.parametrize("scope", ["sub", "sui", "ami", "all"])
@_NO_OPW
def test_org_plus_3_works_out_formulas_by_scope(scope):
    # docs/format/records/0x0013-formula.md: each box's Salary is a different power of ten, so Team's value says
    # which boxes each scope added
    saved, _ = _opw_formula_chart()
    chart = opx.parse(saved)
    chart.find(0x0013)[0].payload[:] = chart.find(0x0013)[0].payload.replace(b"sub", scope.encode())
    boxes = _opw_boxes(chart)
    salary = {}
    for k, (group, number, _, text) in enumerate(boxes):
        salary[group, number] = 10 ** k
        records = _opw_field(text, _SALARY)
        next(r for r in records if r.id == 0x0099).payload[2] &= ~1  # a valid number
        value = next(r for r in records if r.id == 0x0060)
        value.payload[:] = str(10 ** k).encode() + b"\0"
        text.children.insert(text.children.index(value), opx.Item(0x0070, 0, bytearray(struct.pack("<d", 10 ** k))))
    parent = {(g, n): p for g, n, p, _ in boxes}
    subordinates = {key: [k for k, p in parent.items() if p == key] for key in parent}

    def managers(key):
        while parent[key] in parent:
            key = parent[key]
            yield key

    expected = {
        "sub": lambda key: sum(salary[k] for k in subordinates[key]),
        "sui": lambda key: salary[key] + sum(salary[k] for k in subordinates[key]),
        "ami": lambda key: salary[key] + sum(salary[k] for k in managers(key)),
        "all": lambda key: sum(salary.values()),
    }[scope]
    verdict = _opw_app().open(opx.fix_footer(opx.serialize(chart)), save=True)  # recalculated on opening
    assert verdict.accepted
    got = {}
    for group, number, _, text in _opw_boxes(opx.parse(verdict.saved)):
        records = _opw_field(text, _TEAM)
        value = struct.unpack("<d", next(r for r in records if r.id == 0x0070).payload)[0]
        shown = bytes(next(r for r in records if r.id == 0x0060).payload).rstrip(b"\0").decode()
        assert shown == (f"{value:,.2f}" if value else ".00")  # Windows 3.1's US [intl]: no leading zero
        got[group, number] = value
    assert got == {key: expected(key) for key in parent} and len(got) == 9


def _bmp(width, height, bits_per_pixel):
    """A Windows bitmap file with a full colour table and a pattern in its rows, its biSizeImage filled in."""
    colours = 1 << bits_per_pixel if bits_per_pixel <= 8 else 0
    table = b"".join(struct.pack("<4B", i * 37 & 255, i * 91 & 255, i * 13 & 255, 0) for i in range(colours))
    stride = (width * bits_per_pixel + 31) // 32 * 4
    rows = bytes((x * 7 + y * 3) & 255 for y in range(height) for x in range(stride))
    info = struct.pack("<IiiHHIIiiII", 40, width, height, 1, bits_per_pixel, 0, len(rows), 2835, 2835, 0, 0)
    start = 14 + len(info) + len(table)
    return struct.pack("<2sIHHI", b"BM", start + len(rows), 0, 0, start) + info + table + rows


def _opw_import(data):
    """SAMPLE3.OPX with `data` added by File > Import Picture..., saved."""
    opw = _opw_app()
    assert opw.open(orgplus3.files()["SAMPLE3.OPX"]).accepted
    opw.import_picture(data)
    assert not opw.w.messages
    return opx.parse(opw.save())


@_NO_OPW
def test_org_plus_3_runs_the_dlls_on_its_disc():
    # docs/reverse-engineering/program.md#org-plus-for-windows-30: CTL3DV2 and IMAGEMAN start with the program.
    # IMAGEMAN's start-up loads each IMG*.DIL in the current directory, its own and the PATH (here only IMGBMP.DIL)
    # to ask its extension, and frees it again; CTL3D finds SetWindowsHookEx in USER. CTL3D's CBT hook then
    # subclasses every dialog and its controls as they are made
    from windowsharness import user16
    from orgharness.opw import DEFINE_LABELS

    opw = _opw_app()
    w = opw.w
    loads = [(w.far_cstr(e[1][0]), e[3].split("!")[0]) for e in opw.boot_log if e[0] == "KERNEL.LoadLibrary"]
    assert loads == [(b"IMGBMP.DIL", "IMAGEMAN"), (b"user.exe", "CTL3DV2")]
    assert [e for e in opw.boot_events if e[0] in ("LibMain", "FreeModule")] == [
        ("LibMain", "IMGBMP", 1), ("FreeModule", "IMGBMP"), ("LibMain", "IMAGEMAN", 1), ("LibMain", "CTL3DV2", 1)]
    assert list(w.modules) == ["ORGPLUS", "IMAGEMAN", "CTL3DV2"]  # OPW.EXE names itself ORGPLUS
    owners = {}

    def define(d):
        for hwnd in [d.hwnd] + user16.window(opw.w, d.hwnd).children:
            proc = user16.window(opw.w, hwnd).wndproc
            owners[user16.window(opw.w, hwnd).cls.name] = opw.w.segment_owner.get(proc >> 16, ("", 0))[0]
        d.cancel()

    assert opw.open(orgplus3.files()["SAMPLE3.OPX"]).accepted
    opw.command(DEFINE_LABELS, {"DEFINEFIELDS": define})
    assert owners == {"#32770": "CTL3DV2", "BUTTON": "CTL3DV2", "EDIT": "CTL3DV2", "LISTBOX": "CTL3DV2",
                      "STATIC": "CTL3DV2"}


@_NO_OPW
@pytest.mark.parametrize("bits_per_pixel", [1, 4, 8, 24])
def test_org_plus_3_imports_a_bitmap_as_a_packed_dib(bits_per_pixel):
    # docs/format/pictures.md#versions: IMAGEMAN reads the .BMP with its driver IMGBMP.DIL; OPW stores a picture
    # shape whose 0x0085 holds the file less its 14-byte header, with biSizeImage 0, at one view unit a pixel
    data = _bmp(40, 20, bits_per_pixel)
    chart = _opw_import(data)
    events = [e[:2] for e in _opw_app().w.events if e[0] in ("LoadLibrary", "LibMain", "FreeModule")]
    assert events == [("LibMain", "IMGBMP"), ("LoadLibrary", "IMGBMP.DIL"), ("FreeModule", "IMGBMP")]  # for the file
    assert [item.id for item in chart.find(0x400E)[0].children] == [0x0083, 0x0053, 0x0092, 0x0085, 0x0080, 0x0088]
    shape = struct.unpack_from("<HH4I", chart.find(0x0083)[0].payload)
    assert shape[1] == 8 and (shape[4] - shape[3], shape[2] - shape[5]) == (48, -28)  # the picture plus 8
    (chunk,) = chart.find(0x0085)
    dib = bytearray(data[14:])
    struct.pack_into("<I", dib, 20, 0)
    assert struct.unpack_from("<4H4h", chunk.payload) == (1, len(dib), 1, 0, 0, 0, 0, 0)
    assert bytes(chunk.payload[16:]) == bytes(dib)
    size = struct.unpack_from("<H6I", chart.find(0x0080)[0].payload)
    assert size[1:] == (60, 40, 60, 40, 0, 0)  # the picture plus 20


@_NO_OPW
def test_org_plus_3_fits_an_imported_picture_in_five_inches_square():
    # docs/format/pictures.md#versions: scaled to 720 x 720 view units at most, keeping its proportions; the DIB is
    # kept whole, in chunks of 65,000 bytes
    for (width, height, bits_per_pixel), shown in [((800, 100, 1), (720, 90)), ((300, 1000, 8), (216, 720))]:
        data = _bmp(width, height, bits_per_pixel)
        chart = _opw_import(data)
        size = struct.unpack_from("<H2I", chart.find(0x0080)[0].payload)
        assert (size[1] - 20, size[2] - 20) == shown
        chunks = [bytes(item.payload) for item in chart.find(0x0085)]
        assert [struct.unpack_from("<H", c, 2)[0] for c in chunks[:-1]] == [65000] * (len(chunks) - 1)
        assert struct.unpack_from("<H", chunks[0], 4)[0] == len(chunks)
        dib = bytearray(data[14:])
        struct.pack_into("<I", dib, 20, 0)
        assert b"".join(c[16:] for c in chunks) == bytes(dib)


@_NO_OPW
def test_org_plus_3_installer_display_check_runs_from_bbdisp():
    # docs/reverse-engineering/program.md#org-plus-for-windows-30: no program imports BBDISP.DLL; its installer's
    # script calls BBISVGA to pick the screen fonts. It answers 0 when the screen has 120 pixels an inch both ways
    # (the 8514 fonts), else 1 (VGA), and also writes the answer to the dword at +2 of its last argument
    opw = _opw_app()
    w = opw.w
    w.restore(opw.booted)
    module = w.load_library(b"BBDISP.DLL")
    assert module.path == b"C:\\OPW\\BBDISP.DLL" and ("LibMain", "BBDISP", 1) in w.events
    out = w.far_bytes(bytes(8))
    assert w.call(w.export("BBISVGA", "BBDISP"), "wpp", (0, 0, out)) & 0xFFFF == 1  # the harness's screen: 96
    assert w.read(w.lin(out), 8) == bytes([0, 0, 1, 0, 0, 0, 0, 0])
    w.free_module(module)
    assert "BBDISP" not in w.modules and ("FreeModule", "BBDISP") in w.events


def _contour(emu, depth, left, right, left_last=None, right_last=None):
    """A contour in the program's memory: each side a header (height, last step) and depth + 7 steps."""
    from orgharness import contours

    def side(steps, last):
        steps = steps + [(0, 0)] * (depth + 7 - len(steps))
        return [sum(h for h, _ in steps), len([s for s in steps if s[0]]) - 1 if last is None else last] + [
            v for step in steps for v in step]

    values = side(left, left_last) + side(right, right_last)
    address = emu.alloc(4 * len(values))
    emu.write(address, struct.pack(f"<{len(values)}i", *values))
    return address, lambda: list(struct.unpack(f"<{len(values)}i", emu.read(address, 4 * len(values))))


def test_a_contour_packs_by_the_widest_overlap_of_its_steps(chart):
    # docs/rendering/contours.md#packing-a-row: the clearance is the largest sum of the reaches of overlapping steps,
    # the row's first (its stem) left out; starting a row moves the first subtree a step down and clamps its reaches
    # at 2,881; the room is depth + 7 steps a side
    from orgharness import contours

    emu = chart.emu
    emu.restore(chart.booted)
    row, _ = _contour(emu, 1, [(10, 0), (40, 92)], [(10, 999), (40, 92), (30, 60)])
    nxt, _ = _contour(emu, 0, [(25, 80), (60, 20)], [(85, 0)])
    assert emu.call(contours.CLEARANCE, row, 1, nxt, 0, 23) == 92 + 80 + 23
    start, read = _contour(emu, 1, [], [])
    emu.call(contours.START, start, 1, nxt, 0, 0, 3000)
    after = read()
    assert after[0:4] == [85, 2, 0, 0]  # the left side's height and last step; step 0 left for the stem
    assert after[4:8] == [25, 80 - 3000, 60, 20 - 3000]
    right = after[2 * (1 + 8):]
    assert right[1] == 1 and right[4:6] == [85, 2881]  # 0 + 3000, held at one past 2,880


def test_taking_a_contours_first_step_off_clears_the_left_side_by_the_right_sides_count(chart):
    # docs/rendering/contours.md#slips-the-program-makes
    from orgharness import contours

    emu = chart.emu
    emu.restore(chart.booted)
    contour, read = _contour(emu, 0, [(10, 1), (20, 2), (30, 3), (40, 4)], [(10, 5), (20, 6)])
    group = emu.alloc(0x100)
    emu.write(group + contours.GROUP_DEPTH, struct.pack("<i", 0))
    emu.write(group + contours.GROUP_CONTOUR, struct.pack("<i", contour - group))
    emu.call(contours.DROP_FIRST, group)
    after = read()
    left, right = after[:16], after[16:]
    assert left[:2] == [90, 2] and right[:2] == [20, 0]
    # The steps move up one, and the left side's old last (3) is cleared; then the left side's step 1, numbered by
    # the right side's old last, loses its height too, while the right side's old last keeps its stale copy
    assert left[2:10] == [20, 2, 0, 3, 40, 4, 0, 4]
    assert right[2:6] == [20, 6, 20, 6]


@pytest.mark.parametrize("gap, apart", [(22, 206), (40, 224), (100, 284)])
def test_the_gap_between_subtrees(chart, gap, apart):
    # docs/format/records/0x0020-page-info.md#the-gap-between-subtrees: 0x0020 offset 20 is the gap the layout keeps
    # between neighbouring subtrees (0x5310D0, added to each clearance at 0x42455A); the boxes in a row keep their
    # group's gap between boxes
    from orgharness import rows

    data = mutate.edit(trees.build([[[], []], [[], []]]), [f"set=0x0020#0:20:u32={gap}"])
    scene = Scene.of(chart.open(data, metafile=True))
    assert struct.unpack("<i", chart.emu.read(rows.SUBTREE_GAP, 4))[0] == gap
    lefts = sorted(b[0] for b in scene.boxes)
    assert lefts[4] - lefts[2] == apart  # the two subtrees' nearest boxes
    assert lefts[1] - lefts[0] == lefts[6] - lefts[5] == 103  # boxes side by side: 81 wide, 22 apart


@pytest.mark.parametrize("width, height, ratio, corner", [
    (100, 50, 0.5, 20),   # held at 0.4: 50 x 0.4
    (45, 100, 0.1, 4),    # 4.5, truncated
    (50, 80, 0.15, 8),    # 7.5 -> 7, made even upward
    (10, 90, 0.3, 4),     # 3.0000000000000004 at 53-bit precision -> 3 -> 4
])
def test_a_shaped_boxs_corner(chart, width, height, ratio, corner):
    # docs/rendering/groups.md#evidence: 0x42D580, the smaller side times the shape's ratio, at most 0.4, made even upward
    emu = chart.emu
    emu.restore(chart.booted)
    rect = emu.alloc(16)
    emu.write(rect, struct.pack("<4i", 0, 0, width, height))
    lo, hi = struct.unpack("<2I", struct.pack("<d", ratio))
    assert emu.call(0x42D580, rect, lo, hi) == corner


@pytest.mark.parametrize("shadow", [0, 8])
def test_a_single_columns_lines_allow_for_the_last_boxs_shadow(chart, shadow):
    # docs/rendering/groups.md#slips-the-program-makes: the line from a single column (style 16) into each box starts
    # inside it by the room beside the last box's lines, not the box's own. Only the last box has a drop shadow, 8
    # across: the lines into the two boxes above it start 8 inside them.
    data = trees.build([[], [], []], style=16)
    if shadow:
        data = mutate.edit(data, ["set=0x0092#4:2:u16=1", f"set=0x0092#4:6:i16={shadow}"])
    scene = Scene.of(chart.open(data, metafile=True))
    column = sorted(b for b in scene.boxes if b[1] > 250)  # the three children, below the root
    for left, top, right, bottom in sorted(column, key=lambda b: b[1])[:2]:
        middle = (top + bottom) // 2
        starts = [min(a[0], b[0]) for a, b in scene.lines if a[1] == b[1] == middle]
        assert starts == [right - shadow], (starts, right)


# Box templates as the program compiles them (docs/format/records/0x0023-box-template.md#compiling).

TEMPLATE_SAMPLE = os.path.join(REPO, "Samples", "Generated", "Text", "FieldLabelsShadow.opx")
# A fifth field, a picture, which no box has text for.
PICTURE_FIELD = ["set=0x0010:0:u16=5", "insert=0x0060#3:0x0011:0400", "insert=0x0011#4:0x0012:0400",
                 "insert=0x0012#4:0x0060:5069637475726500"]


def _measured_templates(chart, data):
    """Each box measure's template: (box, class, id, the fields it places)."""
    from orgharness.measures import MeasureRecorder

    recorder = MeasureRecorder()
    verdict = chart.open(data, probes=[recorder])
    result = []
    for case in recorder.cases:
        block = base64.b64decode(case["template"])
        count, at = struct.unpack_from("<2i", block, 0x2C)[0], struct.unpack_from("<i", block, 0x34)[0]
        result.append((case["box"], struct.unpack_from("<H", block, 2)[0], struct.unpack_from("<H", block, 0)[0],
                       [struct.unpack_from("<i", block, at + 0x14 * k + 12)[0] for k in range(count)]))
    return verdict, result


def test_the_1995_build_lays_every_box_out_with_template_0(chart):
    """docs/rendering/text.md#which-lines-a-box-has: in a chart the 1995 build wrote, 0x49C325 gives every box
    template 0 as the chart opens, whatever 0x0051 offset 32 says; with no template 0 the chart is refused."""
    data = read(TEMPLATE_SAMPLE)
    assert {struct.unpack_from("<H", bytes(b.payload), 32)[0] for b in opx.parse(data).find(0x51)} == {3}
    verdict, measured = _measured_templates(chart, data)
    assert sorted({(box, kind, ident) for box, kind, ident, _ in measured}) == [(0, 0x67, 0), (1, 0x67, 0), (2, 0x67, 0)]
    assert not chart.open(mutate.edit(data, ["delete=0x0023#0"])).accepted


def test_a_box_marked_by_0x0087_is_measured_without_its_picture_fields(chart):
    """docs/format/records/0x0087-picture-box.md: the program compiles a template that places a picture field twice,
    the copy (class 0x68) without the picture fields (0x42B674); a box after 0x0087 is measured with the copy."""
    edits = PICTURE_FIELD + ["truncate=0x0023#0:10", "extend=0x0023#0:0401000601040601010600",
                             "insert=0x0051#0:0x0087:0000"]
    verdict, measured = _measured_templates(chart, mutate.edit(read(TEMPLATE_SAMPLE), edits))
    assert verdict.accepted
    assert sorted({(box, kind, tuple(fields)) for box, kind, _, fields in measured}) == [
        (0, 0x68, (0, 1)), (1, 0x67, (0, 4, 1)), (2, 0x67, (0, 4, 1))]


def test_a_template_with_no_end_reads_on_into_the_template_before(chart):
    """docs/format/records/0x0023-box-template.md#compiling: the compiler (0x49424E) reads opcodes up to the record's
    length from after its header, so template 1 without its 00 runs on into what template 0 left in the read buffer:
    four lines of one field, as template 0."""
    from orgharness.templates import TemplateRecorder

    recorder = TemplateRecorder()
    chart.open(mutate.edit(read(TEMPLATE_SAMPLE), ["truncate=0x0023#1:14"]), probes=[recorder])
    compiled = {}
    for case in recorder.cases:
        block = base64.b64decode(case["compiled"])
        compiled[struct.unpack_from("<H", block, 0)[0]] = struct.unpack_from("<2i", block, 0x2C)
    assert compiled[1] == compiled[0] == (4, 4)


def test_the_program_crashes_on_a_copy_without_pictures_that_keeps_no_line(chart):
    """docs/format/records/0x0023-box-template.md#the-copy-without-picture-fields: a template whose only line is
    empty, its frame from line 1 and its picture field after that line, leaves a copy with no line; spacing it reads
    line 0 from the block's header and writes far outside it."""
    edits = PICTURE_FIELD + ["truncate=0x0023#0:10", "extend=0x0023#0:0604010400"]
    verdict = chart.open(mutate.edit(read(TEMPLATE_SAMPLE), edits))
    assert not verdict.accepted
    assert "bad-memory at 0x0042A684" in str(verdict.error)


def test_a_group_with_assistants_hangs_below_their_silent_position(chart):
    """docs/rendering/groups.md#reading-the-groups: a 0x0041 with an assistant and a subordinate makes two groups. The
    assistants' group (style 29 until its 0x0042) ends in a silent position (flag 0x80) whose level step (+0x108) is
    -1, and hangs below the manager; the subordinate's group hangs below that silent position, on the assistants'
    level, one group deeper. The top group's box isn't counted in the table of levels."""
    from orgharness.opened import OpenedRecorder

    recorder = OpenedRecorder()
    chart.open(read(os.path.join(REPO, "Samples", "Generated", "Structure", "AssistantAndSubordinate.opx")),
               probes=[recorder])

    def field(block, at):
        return struct.unpack_from("<i", block, at)[0]

    groups = {g: base64.b64decode(b) for g, b in recorder.groups.items()}
    assistants, subordinates = groups[1], groups[2]
    silent = field(assistants, 0xC4 + 4 * (field(assistants, 0x8C) - 1))
    assert field(assistants, 0x90) == 1 and field(assistants, silent + 0xF4) == 0x80
    assert field(assistants, silent + 0x108) == -1
    assert (field(assistants, 0x2C), field(assistants, 0x38), field(assistants, 0x3C)) == (0, 1, 1)
    assert (field(subordinates, 0x2C), field(subordinates, 0x30)) == (1, field(assistants, 0x8C) - 1)
    assert (field(subordinates, 0x38), field(subordinates, 0x3C)) == (2, 1)
    levels = base64.b64decode(recorder.levels)
    assert field(levels, 0x10) == 2 and field(levels, 0x14) == 0 and field(levels, 0x14 + 0x28) == 2


def test_the_style_table_has_no_routine_for_some_styles(chart):
    """docs/rendering/groups.md#the-order-of-the-layout: the table of style routines (0x52DE00, filled at 0x4C46A8)
    holds 0x438614 for the row styles and 0x438703 for the column styles, and 0 for the styles it leaves out."""
    chart.open(read(ONE_BOX))
    table = struct.unpack_from("<35I", chart.emu.uc.read_bytes(0x52DE00, 35 * 4))
    rows = {i for i, a in enumerate(table) if a == 0x438614}
    columns = {i for i, a in enumerate(table) if a == 0x438703}
    assert rows == {0, 1, 2, 24, 26, 32, 34}
    assert columns == {3, 4, 5, 6, 8, 9, 12, 13, 14, 15, 16, 18, 19, 22, 23, 25, 28, 29, 33}
    assert {i for i, a in enumerate(table) if a == 0} == {7, 10, 11, 17, 20, 21, 27, 30, 31}


def test_the_open_builds_each_text_from_the_canvas_defaults_and_gives_the_name_field_a_companion(chart):
    """docs/rendering/groups.md#reading-the-texts: the field definitions are kept in document object 100, 0x67, the
    name field (kind 1) shown through a name format with the first undefined field, 4, as its companion (+0x48). A
    box's text starts from the canvas's text style, here 14 points, and is left unmeasured (+0x3C is -1) until the
    sizing; its characters follow one line and one run."""
    from orgharness.opened import OpenedRecorder

    recorder = OpenedRecorder()
    chart.open(read(os.path.join(REPO, "Samples", "Generated", "Structure", "AssistantAndSubordinate.opx")),
               probes=[recorder])

    def text(block, index):
        at = 0xAC + struct.unpack_from("<i", block, 0x30 + 4 * index)[0]
        return block[at:at + struct.unpack_from("<i", block, at + 12)[0]]

    name = text(base64.b64decode(recorder.fields), 0)
    assert struct.unpack_from("<i", name, 0x20)[0] & 0x4000 and struct.unpack_from("<i", name, 0x48)[0] == 4
    assert name[0xD0:0xD4] == b"Name"
    box = text(base64.b64decode(recorder.texts[0]), 0)
    runs, lines, length = struct.unpack_from("<3i", box, 0x10)
    assert (runs, lines, struct.unpack_from("<i", box, 0x3C)[0]) == (1, 1, -1)
    assert struct.unpack_from("<i", box, 0x80 + 4)[0] == 14  # the run's size, from the canvas
    assert box[0xD0:0xD0 + length] == b"Name"


def test_a_face_that_isnt_installed_takes_the_last_font_of_its_character_set(chart):
    """docs/rendering/text.md#faces: the open looks each face up by name, then through its aliases for faces of
    other systems, then takes the last installed font of the alias's character set. Helvetica is looked up as Arial;
    Courier and a made-up face, which the harness doesn't have, take Verdana, its last ANSI font; Symbol takes
    Wingdings, its last symbol font, though the 0x009C before it says ANSI. An index the table doesn't give is -1."""
    from orgharness.opened import OpenedRecorder

    tree = opx.parse(read(os.path.join(REPO, "Samples", "Lots.opx")))
    names = {0: b"Helvetica", 1: b"Courier", 2: b"Nonesuch", 4: b"Symbol", 5: b"times new roman"}
    tree.find(0x400B)[0].children = [
        opx.Item(id=ident, offset=0, payload=bytearray(payload)) for index, name in names.items()
        for ident, payload in ((0x9C, struct.pack("<HH", index, 0)), (0x25, struct.pack("<H", index) + name + b"\0"))]
    recorder = OpenedRecorder()
    chart.open(opx.fix_footer(opx.serialize(tree)), probes=[recorder])

    faces = base64.b64decode(recorder.setup["faces"])
    families = [struct.unpack_from("<i", faces, 4 + 4 * i)[0] for i in range(struct.unpack_from("<i", faces)[0])]
    # The harness's fonts in the order it lists them: Arial 0, Times New Roman 8, Verdana 10, Wingdings 11.
    assert families == [0, 10, 10, -1, 11, 8]


def test_the_paint_walk_draws_each_box_after_the_subtree_below_it(chart):
    """docs/rendering/groups.md#drawing-the-groups: the paint walk (0x42BA58) draws a group's lines, then for each box
    the subtree below it and then the box; a group's origin is its parent's plus where the line leaves the parent box,
    less its stem, and down its joining line and level top. In Lots.opx the group below the second box is drawn before
    that box. A stack (style 14, group 3 of GroupStyle3) has its lines drawn after its boxes."""
    from orgharness.app import WHOLE_CHART
    from orgharness.opened import OpenedRecorder

    recorder = OpenedRecorder()
    chart.open(read(os.path.join(REPO, "Samples", "Lots.opx")), probes=[recorder], metafile=True, area=WHOLE_CHART)
    assert recorder.anchor == [612, 41]
    assert recorder.walk == [["L", 0, 314, 85], ["B", 0, 0, 314, 85], ["L", 1, 406, 169], ["B", 1, 0, 406, 169],
                             ["B", 1, 1, 406, 169], ["B", 0, 1, 314, 85], ["B", 0, 2, 314, 85]]

    recorder = OpenedRecorder()
    chart.open(read(os.path.join(REPO, "Samples", "Generated", "Org", "GroupStyle3.opx")), probes=[recorder],
               metafile=True, area=WHOLE_CHART)
    assert recorder.walk == [["L", 1, 562, 700], ["L", 2, 562, 797], ["B", 3, 0, 564, 894], ["B", 3, 1, 564, 894],
                             ["L", 3, 564, 894], ["B", 2, 0, 562, 797], ["B", 1, 0, 562, 700]]



def _lines_with_clips(scene):
    # {((x1, y1), (x2, y2)): (pen width, pen colour, clip)} for each line as drawn
    return {line: (pen["width"], pen["colour"] & 0xFFFFFF, clip)
            for line, pen, clip in zip(scene.lines, scene.line_pens, scene.line_clips)}


def test_arrowheads_on_a_groups_segments_go_at_the_ends_that_meet_a_box(chart):
    """docs/rendering/connecting-lines.md#on-a-groups-lines: a segment's heads go only on an end that meets a box, end 0
    on its upper end and end 1 on its lower; with both, one head at the box; the line stops a pen short of each head."""
    def scene(name):
        verdict = chart.open(read(os.path.join(REPO, "Samples", "Generated", "Lines", name + ".opx")), metafile=True)
        assert verdict.accepted
        return Scene.of(verdict)

    drops = scene("ArrowDrops")
    assert sorted(p[0] for p in drops.polygons if len(p) == 3) == [(406, 86), (612, 86), (818, 86)]
    assert ((406, 63), (406, 84)) in drops.lines
    up = scene("ArrowDropsUp")
    assert sorted(p[0] for p in up.polygons if len(p) == 3) == [(406, 63), (818, 63)]
    assert ((406, 65), (406, 86)) in up.lines
    # Both ends of the line down to a pair: one head, at the box, and the line drawn both ways from 126
    stem = scene("ArrowStem")
    assert [list(p) for p in stem.polygons if len(p) == 3] == [[(612, 124), (617, 132), (607, 132)]]
    assert ((612, 126), (612, 245)) in stem.lines and ((612, 245), (612, 126)) in stem.lines


def _painted_scene(chart, path, seed):
    # A sample printed with its groups' drawing changed as orgharness.painted changes it for that seed
    from orgharness.app import WHOLE_CHART
    from orgharness.painted import PaintedRecorder

    recorder = PaintedRecorder(seed)
    verdict = chart.open(read(os.path.join(REPO, "Samples", *path.split("/"))), probes=[recorder], metafile=True,
                         area=WHOLE_CHART)
    assert verdict.accepted and recorder.painted is not None
    return Scene.of(verdict)


def test_a_patterned_octagons_outer_line_starts_level_with_its_inner_line(chart):
    """docs/rendering/drawing.md#shapes: an octagon's double border draws a solid piece over the offset between where
    its inner and outer edges start, which can be negative, then the pattern from a unit past it; the program tests the
    inner edge's start for 0 before taking the outer's from it, so an inner edge at the group's x of 0 gives no offset."""
    lines = _lines_with_clips(_painted_scene(chart, "Connectors/Co6.opx", 1000))
    # Offset −1: the piece from the corner at 261 back to 260, then dots of 3 from 263
    assert lines[((260, 119), (261, 119))][2] == (260, 19, 261, 219)
    assert lines[((263, 119), (266, 119))][2] == (263, 19, 266, 219)
    lines = _lines_with_clips(_painted_scene(chart, "Generated/Style/Style23.opx", 1000))
    # No piece: the dashes start at 510, a unit of 5 from the corner at 505
    assert lines[((510, 141), (525, 141))][2] == (510, 41, 525, 241)
    assert not any(a == (505, 141) for a, _ in lines)


def test_a_shaped_edge_cut_to_a_point_keeps_its_direction(chart):
    """docs/rendering/drawing.md#shapes: the pattern painter (0x42C754) takes a unit off each end of a shaped box's edge
    after deciding its direction, so a horizontal edge 10 long in a unit of 5 is drawn at a point and clipped across."""
    lines = _lines_with_clips(_painted_scene(chart, "Generated/Layout/HiddenBoxColumn.opx", 1001))
    assert lines[((623, 482), (623, 482))][2] == (623, 382, 623, 582)


def test_the_join_across_a_hidden_box_is_drawn_in_the_pages_black_pen(chart):
    """docs/rendering/drawing.md#hidden-boxes: 0x433B56 draws with the pen the DC holds, so the line joining a stack's
    frame across a hidden box is black, of width 0, though the border is white."""
    lines = _lines_with_clips(_painted_scene(chart, "Generated/Layout/HiddenBoxStack.opx", 1000))
    assert lines[((612, 238), (612, 375))][:2] == (0, 0)


def test_a_shadows_steps_in_a_metafile_are_the_offset_divided(chart):
    """docs/rendering/drawing.md#shadows: 0x4E5808 makes the first step of an offset of 1 a device pixel only when
    0x53367C is clear; drawing into a metafile sets it, so a block shadow of (−2, 1) steps (−1, 0) then (−2, 1)."""
    from orgharness.app import WHOLE_CHART
    from orgharness.painted import PaintedRecorder

    steps = []

    class Steps:
        def start(self, emu):
            emu.watch(0x42FAF7, lambda e: steps.append((e.u32(0x53367C), e.reg("eax"))))

        def stop(self, emu):
            pass

    verdict = chart.open(read(os.path.join(REPO, "Samples", "Border", "DashedLine.opx")),
                         probes=[PaintedRecorder(1000), Steps()], metafile=True, area=WHOLE_CHART)
    # Into the metafile, then on the screen alongside it
    assert steps == [(1, 0), (1, 1), (0, 1), (0, 1)]
    outlines = [p[0] for p, brush in zip(Scene.of(verdict).polygons, Scene.of(verdict).polygon_brushes) if brush["style"] == 1]
    assert (532, 93) in outlines and (531, 94) in outlines


def _walk_anchor(chart, data, monkeypatch):
    """Where the program's walk starts the top group when it prints the chart, its groups left as they are."""
    from orgharness import painted
    from orgharness.app import WHOLE_CHART

    monkeypatch.setattr(painted, "_change", lambda block, rng: None)
    recorder = painted.PaintedRecorder(1000)
    assert chart.open(data, probes=[recorder], metafile=True, area=WHOLE_CHART).accepted
    return tuple(recorder.anchor)


@pytest.mark.parametrize("scale, across, down, anchor", [
    (0, 1, 1, (812, 41)), (0, 1, 2, (812, 41)), (0, 2, 1, (1274, 41)), (500, 1, 1, (674, 41)), (750, 1, 1, (739, 41)),
])
def test_fitting_to_pages_scales_the_margins_with_the_chart(chart, monkeypatch, scale, across, down, anchor):
    """docs/rendering/page.md#fitting-to-pages: with 0x009B on, 0x4D23C0 finds the scale (under 1) at which the chart
    fits the pages, enlarges the page by its inverse and keeps the margins so; two pages of 1-inch margins on one page
    move the chart's stem from 1274 to 812. The stored scale is the last one, by which the margins are taken first."""
    data = read(os.path.join(REPO, "Samples", "Generated", "Layout", "MarginsTwoPages.opx"))
    assert _walk_anchor(chart, data, monkeypatch) == (1274, 41)
    fitted = mutate.edit(data, ["set=0x009B:2:u16=1", f"set=0x009B:4:u16={scale}", f"set=0x009B:6:u16={across}",
                                f"set=0x009B:8:u16={down}"])
    assert _walk_anchor(chart, fitted, monkeypatch) == anchor


@pytest.mark.parametrize("side, anchor", [(300, (612, 41)), (500, (612, 74)), (1000, (612, 734))])
def test_the_title_side_width_narrows_the_centre_title(chart, monkeypatch, side, anchor):
    """docs/format/records/0x0020-page-info.md: offset 24 of 0x0020 is the title's side width (0x48D237 to +0xA6),
    which 0x4D3558 takes off each side of the centre part, at most what leaves its text and 10; a narrower centre
    title wraps taller and pushes the chart down."""
    data = mutate.edit(read(os.path.join(REPO, "Samples", "Lots.opx")), [f"set=0x0020:24:u32={side}"])
    assert _walk_anchor(chart, data, monkeypatch) == anchor


def test_a_title_part_of_negative_width_never_finishes_wrapping(chart):
    """docs/rendering/text-control.md#laying-out-the-lines: on a page 58 wide a side width over 25 leaves the centre
    title, less its insets of 4, a negative width, at which 0x4E7BE0 breaks a word before its first character and
    loops, fitting characters (0x4E74BD) for ever; at a side width of 20 it lays the title out."""
    data = read(os.path.join(REPO, "Samples", "Generated", "Layout", "TitleWrappedInWords.opx"))

    def fits(side):
        calls = []

        class Fits:
            def start(self, emu):
                def fit(e):
                    calls.append(1)
                    if len(calls) == 10_000:
                        e.uc.emu_stop()
                emu.watch(0x4E74BD, fit)

            def stop(self, emu):
                pass

        verdict = chart.open(mutate.edit(data, [f"set=0x0020:24:u32={side}"]), probes=[Fits()])
        return len(calls), verdict.accepted

    calls, accepted = fits(20)
    assert accepted and calls < 100
    calls, accepted = fits(100)
    assert not accepted and calls > 5_000


@pytest.mark.parametrize("program, saved", [
    ("01 00 02 05 03 07 06 00", "04 01 00 06 00"),
    ("04 01 00 07 08 06 01 01 06 00", "04 01 00 06 01 01 06 00"),
    ("01 07 06 01 00 06 00 00", "04 01 ff 06 01 00 06 00"),
    ("01 00 06 05 04 00", "01 00 06 00"),
    ("01 00 02 00 03 01 09 06 00", "04 01 00 09 03 01 06 00"),
])
def test_the_save_writes_each_template_again_from_its_compiled_lines(chart, program, saved):
    """docs/format/records/0x0023-box-template.md#saving: the save writes template 0 again from its compiled lines
    (0x46EB64): ignored opcodes, bad operands, a marker after the last line and bytes after the end are dropped, a
    field the chart doesn't define becomes 0xFF, and a field's opcodes come in the order 01, 09, 02, 03."""
    data = read(os.path.join(REPO, "Samples", "Layout", "Text.opx"))
    edits = ["truncate=0x0023#0:10", "extend=0x0023#0:" + program.replace(" ", "")]
    template = opx.parse(chart.open(mutate.edit(data, edits), save=True).saved).find(0x0023)[0]
    assert bytes(template.payload)[10:] == bytes.fromhex(saved)


def test_a_text_box_stored_above_the_page_is_read_far_below_it_and_clipped_to_the_page(chart):
    """docs/rendering/shapes.md#size: the reader converts a shape's edges unsigned (0x495134), so a top of -150 and a
    bottom of -109 become 29826011 and 29826052. Sizing the text (0x44C91D) takes the bottom, past the page, to 32700
    less 6; keeping it on the page (0x4D4060) moves it up to end 6 inside the page's bottom margin and leaves its top
    where that puts it."""
    data = read(os.path.join(REPO, "Samples", "Layout", "Text.opx"))
    saved = opx.parse(chart.open(mutate.edit(data, ["set=0x0083#0:4:i32=-150", "set=0x0083#0:16:i32=-109"]),
                                 save=True).saved)
    shape = saved.find(0x0083)[0]
    assert [_u32(shape, offset) for offset in (4, 8, 12, 16)] == [29826011 - (32694 - 1578), 865, 928, 1578]


@pytest.mark.parametrize("summary, style", [(0x29, 1), (0, 0)])
def test_a_text_box_with_no_border_gets_the_single_one_with_a_shadow_that_a_none_record_leaves(chart, summary, style):
    """docs/rendering/shapes.md#borders: a text box with border style 0 whose border record summarises a shadow gets
    the single border; the shadow record of type None after it removes the shadow but not the border, and the save
    writes both as the open made them (0x46B07D, 0x46AC46)."""
    data = read(os.path.join(REPO, "Samples", "Layout", "Text.opx"))
    edits = ["set=0x0053#2:2:u16=0", f"set=0x0053#2:6:u16={summary}"]
    items = [item for item, _ in opx.parse(chart.open(mutate.edit(data, edits), save=True).saved).root.walk()]
    after = items[[item.id for item in items].index(0x0083):]
    border = next(item for item in after if item.id == 0x0053)
    shadow = next(item for item in after if item.id == 0x0092)
    assert (_u16(border, 2), _u16(border, 6), _u16(shadow, 2)) == (style, 0, 0)


@pytest.mark.parametrize("box, onto, where, zone", [
    ("B02", "B14", "before", 11), ("B02", "B14", "after", 12), ("B02", "B14", "below", 18),
    ("B03", "B02", "after", 11), ("B04", "B02", "after", 12),
])
def test_where_a_box_is_dropped_on_another_chooses_before_after_or_below(chart, box, onto, where, zone):
    """docs/editing.md#moving-a-box: the left and right halves of the target's top two thirds drop a box before (11) or
    after (12) it and its bottom third below it (18), as CHF_InvPos (0x43B844) passes to 0x415177; a drop on the right
    half of the box's own left-hand neighbour puts it before, so that the drop moves it."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    assert edits.run(chart, base, [["drag", box, onto, where]])["drops"] == [zone]


def test_clearing_every_box_keeps_the_top_box_with_its_text_emptied(chart):
    """docs/editing.md#deleting-boxes: Edit > Clear on a chart's only box keeps the box and empties its texts
    (0x4AEB3A)."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "New.opx"))
    saved = edits.run(chart, base, [["select", "B01"], ["command", 211]])["saved"]
    boxes = [item for item in opx.parse(saved).records() if item.id == 0x0051]
    assert len(boxes) == 1 and b"B01" in base and b"B01" not in saved


def test_the_assistants_style_saves_its_silent_position_at_a_size_it_never_set(chart):
    """docs/editing.md#group-styles: the silent position the assistants' style adds (0x417E0C) is made from a rectangle
    on the stack that the routine never sets, so its saved size isn't 0 as a new silent position's is."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    result = edits.run(chart, base, [["select", "B02"], ["command", 1106], ["command", 325]])
    assert len(result["silent_sizes"]) == 1 and result["silent_sizes"][0] != [0, 0]


def _connectors(saved):
    return [item for item in opx.parse(saved).records() if item.id == 0x0055]


def test_a_box_takes_at_most_four_connectors_and_none_to_itself(chart):
    """docs/editing.md#connectors: the connector tool refuses a connector from a box to itself and a fifth on a box,
    as its four slots (0x447452) are full, with message 0x28."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    itself = edits.run(chart, base, [["connect", "B02", "left", "B02", "right"]])
    assert not _connectors(itself["saved"]) and any(m.startswith("Drag FROM") for m in itself["messages"])
    five = [["connect", "B01", side, box, "top"] for side, box in
            (("left", "B02"), ("right", "B03"), ("bottom", "B04"), ("top", "B05"), ("left", "B06"))]
    result = edits.run(chart, base, five)
    assert len(_connectors(result["saved"])) == 4 and any(m.startswith("Drag FROM") for m in result["messages"])


def test_clear_takes_out_a_boxs_connectors_with_their_lines(chart):
    """docs/editing.md#connectors: Edit > Clear takes out the connectors of the boxes it takes out, with the line
    record after each."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    drawn = edits.run(chart, base, [["connect", "B02", "bottom", "B04", "bottom"]])["saved"]
    cleared = edits.run(chart, base, [["connect", "B02", "bottom", "B04", "bottom"], ["select", "B04"],
                                      ["command", 211]])["saved"]
    lines = lambda data: sum(item.id == 0x0056 for item in opx.parse(data).records())
    assert len(_connectors(drawn)) == 1 and not _connectors(cleared)
    assert lines(drawn) == lines(cleared) + 1


@pytest.mark.parametrize("sides, offsets", [
    (("top", "top"), (18, 18, 18)),
    (("bottom", "bottom"), (18, 18, 18)),
])
def test_a_drawn_connectors_unset_offsets_take_the_stub_from_the_groups_gap(chart, sides, offsets):
    """docs/rendering/connectors.md#routing-sets-the-offsets: the router (0x44FFA1) sets each unset offset to the start
    box's group's gap from the joining line to the boxes, 22, less 4; sides other than a left start with a right end
    or a top start with a bottom end change nothing more."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    saved = edits.run(chart, base, [["connect", "B02", sides[0], "B04", sides[1]]])["saved"]
    (connector,) = _connectors(saved)
    assert (_u32(connector, 14), _u32(connector, 18), _u32(connector, 22)) == offsets


@pytest.mark.parametrize("start, end, offsets", [
    ("B12", "B02", (553, 18, 18)),  # facing: B02 lies wholly left of B12, so the turn is half way across the gap
    ("B07", "B02", (18, 81, 18)),  # apart: B02 overlaps B07 across but is a level above, so the crossing is half way
])
def test_a_left_start_with_a_right_end_sets_the_offset_its_route_sizes(chart, start, end, offsets):
    """docs/rendering/connectors.md#routing-sets-the-offsets: from a box's left side to another's right side the router
    (0x44FFA1) sets the first offset when the end box lies wholly beyond the start's side, and the second when the
    boxes don't overlap the other way, to half the distance; the others take the stub of 18."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    saved = edits.run(chart, base, [["connect", start, "left", end, "right"]])["saved"]
    (connector,) = _connectors(saved)
    assert (_u32(connector, 14), _u32(connector, 18), _u32(connector, 22)) == offsets


@pytest.mark.parametrize("command, alignment", [(407, 0), (408, 2), (409, 1)])
def test_the_text_menus_alignments_save_as_0_2_and_1(chart, command, alignment):
    """docs/editing.md#text-styles: Text > Left, Right and Center (407, 408, 409) save the alignment 0, 2 and 1."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    saved = edits.run(chart, base, [["select", "B02"], ["command", command]])["saved"]
    found = {_u32(item, 2) for item in opx.parse(saved).records() if item.id == 0x0061 and _u16(item, 0) == 7}
    assert alignment in found  # 0x0061 property 7, the alignment


def test_seven_styles_commands_are_disabled_for_good(chart):
    """docs/editing.md#group-styles: the program builds the Styles menu from pictures at startup (0x4C1620) and
    disables commands 307, 310, 311, 317, 320, 321 and 331; nothing enables them again."""
    from orgharness.ui import UI

    chart.open(read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx")))
    disabled = {item.id for item in UI(chart).commands() if 300 <= item.id < 340 and not item.enabled}
    assert disabled == {307, 310, 311, 317, 320, 321, 331}


def test_nothing_in_the_program_reaches_the_hiding_routines(chart):
    """docs/editing.md#hiding-boxes-and-branches: _PGShowPos, _PGShowBr and _PGShowPic are exported, but no call or
    table in the image reaches them, while the menu dispatcher (0x406917) holds _PGSetBorder's and _PGSetLine's
    addresses."""
    from windowsharness import disasm

    pe, base, img, _, _, (start, size) = disasm._image()
    exports = {e.name.decode(): chart.emu.base + e.address for e in chart.emu.pe.DIRECTORY_ENTRY_EXPORT.symbols if e.name}

    def referenced(address):
        code = img[start - base:start - base + size]
        calls = any(code[i] == 0xE8 and struct.unpack_from("<i", code, i + 1)[0] == address - (start + i + 5)
                    for i in range(len(code) - 5))
        return calls or struct.pack("<I", address) in img

    assert not any(referenced(exports[name]) for name in ("_PGShowPos", "_PGShowBr", "_PGShowPic"))
    assert all(referenced(exports[name]) for name in ("_PGSetBorder", "_PGSetLine"))


def test_a_drag_that_frees_a_text_block_goes_on_when_its_lock_fails(chart):
    """docs/editing.md#moving-a-box: dragging B02 of SilentPositions.opx frees a block that 0x479491 then locks; the
    lock gives NULL, as on Windows, and the move is saved."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "SilentPositions.opx"))
    result = edits.run(chart, base, [["drag", "B02", "B04", "after"]])
    assert "sha256" in result and result["drops"] == [12]


def test_a_selected_box_moves_only_when_pressed_on_its_border(chart):
    """docs/editing.md#selecting: a press inside a selected box's text area marks its text for editing, so a drag
    from there moves nothing and selects more boxes; a drag from its border moves it (CHF_SelPos, 0x43ABCA)."""
    from orgharness import edits
    from orgharness.ui import UI

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))

    def drag(inset):
        chart.open(base)
        ui = UI(chart)
        edits.enlarge(ui)
        box, onto = edits.box_point(ui, "B03", "rect"), edits.box_point(ui, "B05", "rect")
        ui.tool(3001)
        ui.click(ui.chart_window, (box[0] + box[2]) // 2, (box[1] + box[3]) // 2)
        start = ((box[0] + box[2]) // 2, box[1] + inset if inset else (box[1] + box[3]) // 2)
        ui.drag(ui.chart_window, start, (onto[0] + 3 * (onto[2] - onto[0]) // 4, onto[1] + (onto[3] - onto[1]) // 3))
        # Each box's records in order: its 0x0051, a 0x0088 when it is selected, then its texts (0x0060).
        names, selected, box = [], 0, None
        for item in _flat(opx.parse(chart.save()).root):
            if item.id == 0x0051:
                box = "new"
            elif item.id == 0x0088 and box == "new":
                selected += 1
            elif item.id == 0x0060 and box == "new":
                names.append(bytes(item.payload).rstrip(b"\0").decode())
                box = None
        return names.index("B03") > names.index("B05"), selected

    assert drag(None) == (False, 5)
    assert drag(1) == (True, 1)


def test_a_new_charts_save_leaves_out_templates_no_box_uses(chart):
    """docs/editing.md#a-new-chart: typing a title into the box File > New makes moves it to template 3, and the
    save then writes template 3 alone after template 0; the first field definition stays a text field."""
    from orgharness import edits

    edits.run(chart, read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx")),
              [["command", 101], ["type", None, ["Ann Lee", "Sales"]]])
    tree = opx.parse(chart.save())
    templates = sorted(struct.unpack_from("<H", r.payload)[0] for r in tree.find(0x0023))
    assert templates == [0, 3, 3]  # the template table, and the global section's template for new boxes
    assert struct.unpack_from("<H", tree.find(0x0012)[0].payload)[0] == 2


def test_an_edit_keeps_connectors_on_the_pages(chart):
    """docs/rendering/connectors.md#kept-on-the-pages: after Styles 26 on B02's group the chart is one page wide, and
    the connector from B12's left to B02's right would run out to -286. The program cuts its first offset by 288, to
    265, and its second, whose segment starts there too, to 1."""
    from orgharness import edits

    edits.run(chart, read(os.path.join(REPO, "Samples", "Editing", "Connectors.opx")),
              [["select", "B02"], ["command", 1106], ["command", 314]])
    connectors = [struct.unpack_from("<7H3I", r.payload) for r in opx.parse(chart.save()).find(0x0055)]
    assert [c[7:] for c in connectors] == [(265, 1, 18), (104, 18, 18), (18, 18, 18)]


def test_typing_over_a_field_drops_its_later_styles(chart):
    """docs/editing.md#typing-a-boxs-text: B02's name in Runs.opx has styles from characters 4, 8 and 9. Typed over,
    it keeps only the styles at character 0."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Runs.opx"))
    def positions(data):
        return sorted({struct.unpack_from("<H", r.payload, 6)[0] for r in opx.parse(data).find(0x0061)})
    assert positions(base) == [0, 4, 8, 9]
    edits.run(chart, base, [["type", "B02", ["Jowain"]]])
    assert positions(chart.save()) == [0]


def test_a_text_lists_boxes_take_no_border(chart):
    """docs/editing.md#box-styles: Border Style on a text list's group (internal style 13) changes nothing, so the
    chart saves as it did after the style."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    styled = [["select", "B02"], ["command", 1106], ["command", 313]]
    edits.run(chart, base, styled)
    before = chart.save()
    edits.run(chart, base, styled + [["command", 1582]])
    assert chart.save() == before


def test_no_border_keeps_a_single_lines_widths(chart):
    """docs/editing.md#box-styles: Border Style None on B02, an assistant, keeps the widths (2, 0, 0) and marks it
    borderless, so its room goes and it shrinks by 4 each way; Shadow 3 then clears the mark, makes the pen 1502 and
    adds the widths and the shadow back."""
    from unicorn import UC_HOOK_CODE
    from unicorn.x86_const import UC_X86_REG_ESP
    from orgharness import edits

    def rd(u, a, n):
        return struct.unpack(f"<{n}i", bytes(u.mem_read(a, 4 * n)))
    calls, pending = [], []

    def enter(u, addr, size, data):
        sp = u.reg_read(UC_X86_REG_ESP)
        pending.append((rd(u, sp, 1)[0] & 0xFFFFFFFF, rd(u, sp + 4, 1)[0]))

    def back(u, addr, size, data):
        for ret, entry in list(pending):
            if addr == ret:
                calls.append((rd(u, entry + 0x38, 2), rd(u, entry + 0x70, 4), rd(u, entry + 0x2C, 1)[0] & 0x2000))
                pending.remove((ret, entry))

    opened = chart.open

    def open_and_hook(*a, **k):
        result = opened(*a, **k)
        chart.emu.uc.hook_add(UC_HOOK_CODE, enter, begin=0x43ED30, end=0x43ED30)
        chart.emu.uc.hook_add(UC_HOOK_CODE, back)
        return result

    chart.open = open_and_hook
    try:
        edits.run(chart, read(os.path.join(REPO, "Samples", "Editing", "AssistantAndSubordinate.opx")),
                  [["select", "B02"], ["command", 1500], ["command", 1603]])
    finally:
        chart.open = opened
    assert calls == [((67, 49), (2, 0, 0, 1500), 0x2000), ((75, 57), (2, 0, 0, 1502), 0)]


def test_paste_on_a_box_that_shows_nothing_fills_it(chart):
    """docs/editing.md#copy-cut-and-paste: with one box copied, Paste on a box the Subordinate tool has just made, which
    shows no text, gives that box the copied box's records instead of adding one below it."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    def boxes(data):
        return len(opx.parse(data).find(0x0051))
    made = [["select", "B02"], ["command", 203], ["tool", 3004, "B01"]]
    edits.run(chart, base, made)
    before = boxes(chart.save())
    edits.run(chart, base, made + [["command", 205]])
    after = chart.save()
    assert boxes(after) == before
    assert after.count(b"B02") == 2


def test_a_paste_past_the_size_limit_changes_nothing(chart):
    """docs/editing.md#copy-cut-and-paste: Select > All, Copy and Paste on B01 of Tree00 would pass 22 by 17 inches.
    The program says so and saves the chart as it did before the paste, with B01 selected."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    picked = [["command", 1101], ["command", 203], ["deselect"], ["select", "B01"]]
    edits.run(chart, base, picked)
    before = chart.save()
    edits.run(chart, base, picked + [["command", 205]])
    assert chart.save() == before


def test_a_group_style_leaves_boxes_beside_silent_positions_anywhere(chart):
    """docs/editing.md#group-styles: B02 of Anywhere.opx stands beside a silent position in a group whose silent
    positions may stand anywhere. _PGGroup never styles that group, so Select > Group and Styles > 23 save what
    Select > Group alone saves."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Anywhere.opx"))
    picked = [["select", "B02"], ["command", 1106]]
    edits.run(chart, base, picked)
    before = chart.save()
    edits.run(chart, base, picked + [["command", 306]])
    assert chart.save() == before


def test_co_managers_refuse_a_group_with_a_hidden_branch(chart):
    """docs/editing.md#co-managers: _PGSetBranchID refuses co-managers when a box of the group has its branch hidden,
    and the group is saved as it was."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "HiddenBranch.opx"))
    edits.run(chart, base, [["select", "B02"], ["command", 1106], ["command", 334]])
    assert any("hidden branch" in m for m in chart.emu.messages)
    saved = opx.parse(chart.save())
    assert [bytes(g.payload) for g in saved.find(0x0002)] == [bytes(g.payload) for g in opx.parse(base).find(0x0002)]


def test_a_group_style_clears_space_before_and_offset_24(chart):
    """docs/editing.md#group-styles: _PGSetBranchID clears each box's 0x0051 offsets 20 and 24."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Spaced.opx"))
    assert any(struct.unpack_from("<II", b.payload, 20) != (0, 0) for b in opx.parse(base).find(0x0051))
    edits.run(chart, base, [["select", "B02"], ["command", 1106], ["command", 306]])
    saved = opx.parse(chart.save())
    assert all(struct.unpack_from("<II", b.payload, 20) == (0, 0) for b in saved.find(0x0051))


def test_a_style_on_one_box_splits_its_group(chart):
    """docs/editing.md#group-styles: a column (306) on B04 alone, the middle of Tree00's group of five, splits the group
    into three silent positions, with B02 and B03, B04, and B05 and B06 in groups below them."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Tree00.opx"))
    edits.run(chart, base, [["select", "B04"], ["command", 306]])
    saved = opx.parse(chart.save())
    kinds = [struct.unpack_from("<H", bytes(b.payload), 2)[0] for b in saved.find(0x0051)]
    assert kinds.count(4) == 3  # 0x0051 offset 2: a silent position
    assert len(kinds) == len(opx.parse(base).find(0x0051)) + 3


def test_cut_beside_silent_positions_anywhere_is_refused(chart):
    """docs/editing.md#evidence: Cut of B02 in Anywhere.opx, which stands beside a silent position in a group whose
    silent positions may stand anywhere, says the group would pass 100 boxes and takes nothing out."""
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Anywhere.opx"))
    edits.run(chart, base, [["select", "B02"], ["command", 202]])
    assert any("maximum number of boxes" in m for m in chart.emu.messages)
    assert b"B02" in chart.save()


def test_the_manager_tool_measures_the_box_below_the_new_box_in_the_same_pass(chart):
    """docs/editing.md#the-box-tools: the Manager tool marks the new box's place as having boxes below it to measure
    and counts the new box in its level again, unmeasured. On B03 of Anywhere.opx the first pass of the sizing
    (0x43F494) shares the new box's width and then B03's before any level is worked out again (0x43F098)."""
    import struct
    from unicorn import UC_HOOK_CODE
    from unicorn.x86_const import UC_X86_REG_ESP
    from orgharness import edits

    base = read(os.path.join(REPO, "Samples", "Editing", "Anywhere.opx"))
    calls = []

    def share(u, addr, size, data):
        group, _, value, _, side, _ = struct.unpack("<6i", bytes(u.mem_read(u.reg_read(UC_X86_REG_ESP) + 4, 24)))
        if side == 0:
            calls.append(value)

    open_ = chart.open

    def opened(*args, **kwargs):
        verdict = open_(*args, **kwargs)
        chart.emu.uc.hook_add(UC_HOOK_CODE, lambda *a: calls.append("driver"), begin=0x43F494, end=0x43F494)
        chart.emu.uc.hook_add(UC_HOOK_CODE, lambda *a: calls.append("reshare"), begin=0x43F098, end=0x43F098)
        chart.emu.uc.hook_add(UC_HOOK_CODE, share, begin=0x44050A, end=0x44050A)
        return verdict

    chart.open = opened
    try:
        edits.run(chart, base, [["tool", 3007, "B03"]])
    finally:
        chart.open = open_
    last = len(calls) - 1 - calls[::-1].index("driver")
    first_pass = calls[last + 1:calls.index("reshare", last)]
    assert first_pass == [180, 67]
