"""Record what the program saves after editing a chart through its tools and menus, as test data for the C# editing API.

    python -m orgharness.edits OUT.json.gz [--only PATTERN] [--jobs N]

The charts are the bases in Samples/Editing, whose boxes are named B01, B02 and so on in the order the file holds them
(OrganizationChart.Boxes). Each case opens a base, runs its steps, puts the view back to Size to Window, the samples'
view, and saves. A step names a box by its name: the program's chart window is painted at actual size and the box is
the one its name is drawn in. The SHA-256 of the saved file is recorded with what the program refused or said. The C#
EditingTests make the same edits through the API, apply ProgramSave.Apply and compare (docs/editing.md).

Steps:
  ["tool", ID, BOX]        the box tool ID (3004 Subordinate, 3005 and 3006 Co-worker left and right, 3007 Manager,
                            3008 Assistant) on the box
  ["select", BOX]          the selection tool on the box
  ["select", BOX, FROM, KEYS]  the selection tool on the box FROM, then the arrow keys KEYS (virtual-key codes) to
                            reach BOX: a base saved with BOX selected opens its text when it's clicked, as with the
                            co-managers in CoManagers.opx
  ["command", ID]          a menu command, on what is selected
  ["drag", BOX, ONTO, WHERE]  the selection tool drags the box onto the box ONTO and drops it "before" or "after" it
                            or "below" it as a subordinate
  ["draw", ID, X1, Y1, X2, Y2]  the drawing tool ID (3009 straight line, 3010 diagonal line, 3012 rectangle) dragged
                            from one point to another, in view units from the page's top left: at actual size,
                            scrolled to the top left, a window pixel is a view unit
  ["deselect"]               the selection tool clicked on an empty part of the page, which deselects every box and
                             drawing object. A press on a selected box opens its text, so a box the chart was saved with
                             selected is dragged only after this
  ["text", X, Y, TEXT]     the text tool clicked at a point, as for "draw", and TEXT typed: a carriage return starts a
                            new line
"""

from __future__ import annotations

import argparse
import fnmatch
import gzip
import hashlib
import json
import os
import struct
import sys
from typing import Dict, List, Optional, Sequence, Tuple

from unicorn import UC_HOOK_CODE
from unicorn.x86_const import UC_X86_REG_ESP

from .app import OrgChart
from .ui import UI, CommandDisabled

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
BASES = os.path.join(ROOT, "Samples", "Editing")
# Boxes the base charts were saved with selected. A press inside a selected box marks its text for editing
# (CHF_SelPos, 0x43ABCA), so a click can't select it alone; the keyboard reaches it instead, and a drag clicks the
# page first ("deselect").
REACH = {("AssistantAndSubordinate", "B03"): ("B01", [0x28, 0x28]),
         ("CoManagers", "B02"): ("B01", [0x28]),
         ("CoManagers", "B03"): ("B01", [0x28, 0x27])}
# A point of the enlarged chart window left of every base chart's boxes, inside the page.
BLANK = (60, 560)
TOOLS = {3004: "Subordinate", 3005: "CoWorkerLeft", 3006: "CoWorkerRight", 3007: "Manager", 3008: "Assistant"}

_chart: Optional[OrgChart] = None


def _windows(ui: UI) -> List[int]:
    """The chart window and the windows that hold it, outermost first."""
    from windowsharness import user32

    known = user32.windows(ui.emu)
    chain, h = [], ui.chart_window
    while h in known:
        chain.append(h)
        h = getattr(known[h], "parent", 0)
    return chain[::-1]


def enlarge(ui: UI) -> List[tuple]:
    """Make the program's windows large enough that a chart at actual size is painted whole: the painter draws only
    the boxes in its window. Returns the windows' rectangles, for shrink()."""
    from windowsharness import user32

    known = user32.windows(ui.emu)
    saved = [(h, list(known[h].rect)) for h in _windows(ui)]
    for h, _ in saved:
        user32.MoveWindow(ui.emu, h, 0, 0, 5000, 4000, 1)
    return saved


def shrink(ui: UI, saved: List[tuple]) -> None:
    from windowsharness import user32

    for h, (l, t, r, b) in saved:
        user32.MoveWindow(ui.emu, h, l, t, r - l, b - t, 1)


def box_point(ui: UI, name: str, where: str = "middle") -> Optional[Tuple[int, int]]:
    """Where to click the box named `name`, in the chart window's client coordinates at actual size: the middle of
    the box drawn round its name, or a point just inside its left or right edge. None when the name isn't drawn.
    Call enlarge() first."""
    from windowsharness import user32
    from windowsharness.gdi32 import to_device

    ui.actual_size()
    for message in (0x0114, 0x0115):  # WM_HSCROLL, WM_VSCROLL: SB_TOP, SB_ENDSCROLL
        user32.send(ui.emu, ui.chart_window, message, 6, 0)
        user32.send(ui.emu, ui.chart_window, message, 8, 0)
    start = len(ui.emu.gdi_log)
    user32.send(ui.emu, ui.chart_window, 0x000F, 0, 0)  # WM_PAINT, to the active chart's window alone
    wanted = name.encode()
    boxes, text = [], None
    for kind, hdc, args, transform in ui.emu.gdi_log[start:]:
        if kind == "Polygon" and len(args[0]) == 5:
            xs, ys = zip(*(to_device(transform, x, y) for x, y in args[0]))
            boxes.append((min(xs), min(ys), max(xs), max(ys)))
        elif kind == "Text" and (args[1] == wanted or args[1].startswith(wanted + b" ")) and text is None:
            text = to_device(transform, *args[0])
    if text is None:
        return None
    # The centre of the smallest box drawn round the name's start.
    x, y = text[0] + 1, text[1] + 1
    around = [b for b in boxes if b[0] <= x <= b[2] and b[1] <= y <= b[3]]
    if not around:
        return x + 1, y + 2
    l, t, r, b = min(around, key=lambda b: (b[2] - b[0]) * (b[3] - b[1]))
    if where == "rect":
        return l, t, r, b
    return (l + r) // 2, (t + b) // 2


def run(chart: OrgChart, base: bytes, steps: Sequence[list]) -> dict:
    from windowsharness import user32

    chart.open(base)
    ui = UI(chart)
    said = len(chart.emu.messages)
    refused = []
    rects = enlarge(ui)
    seen = {}
    drops = []
    for step in steps:
        kind = step[0]
        if kind in ("tool", "select"):
            tool, name = (step[1], step[2]) if kind == "tool" else (3001, step[2] if len(step) > 2 else step[1])
            # A box keeps its place when its text is typed, so one renamed by an earlier step is found where it was.
            point = box_point(ui, name) or seen.get(name)
            if point is None:
                return {"missing": name}
            ui.tool(tool)
            ui.click(ui.chart_window, *point)
            for key in step[3] if kind == "select" and len(step) > 3 else ():
                user32.send(ui.emu, ui.chart_window, 0x0100, key, 1)  # WM_KEYDOWN
                user32.send(ui.emu, ui.chart_window, 0x0101, key, 1)  # WM_KEYUP
        elif kind == "deselect":
            ui.tool(3001)
            ui.click(ui.chart_window, *BLANK)
        elif kind == "drag":
            # Where the button is let go on the other box (CHF_InvPos, 0x43B844): the top two thirds of its left or
            # right half put the box before or after it, the bottom third below it.
            box, onto = box_point(ui, step[1], "rect"), box_point(ui, step[2], "rect")
            if box is None or onto is None:
                return {"missing": step[1] if box is None else step[2]}
            l, t, r, b = onto
            w, h = r - l, b - t
            end = {"before": (l + w // 4, t + h // 3), "after": (l + 3 * w // 4, t + h // 3),
                   "below": (l + w // 2, t + 5 * h // 6)}[step[3]]
            # The drop zone the program chose (0x415177's fifth argument): 0x0C or 0x0E after the box, 0x12 below
            # it, any other before it. CHF_InvPos swaps before and after for a drop beside the box's neighbour, and
            # turns below into after for a drop on its own manager.
            uc = chart.emu.uc
            hook = uc.hook_add(UC_HOOK_CODE, lambda u, a, s, d: drops.append(
                struct.unpack("<i", bytes(u.mem_read(u.reg_read(UC_X86_REG_ESP) + 20, 4)))[0]), begin=0x415177, end=0x415177)
            ui.tool(3001)
            ui.drag(ui.chart_window, ((box[0] + box[2]) // 2, (box[1] + box[3]) // 2), end)
            uc.hook_del(hook)
        elif kind == "connect":
            # The connector tool dragged from one side of a box to a side of another (ui.connect picks a point in
            # each side's zone).
            first, second = box_point(ui, step[1], "rect"), box_point(ui, step[3], "rect")
            if first is None or second is None:
                return {"missing": step[1] if first is None else step[3]}
            ui.connect(first, second, step[2], step[4])
        elif kind == "draw":
            focus = user32.windows(ui.emu).get(user32._state(ui.emu)["focus"])
            if focus is not None and focus.cls.name == "TENCLASS":  # as for "text"
                ui.click(ui.chart_window, step[2], step[3])
            ui.actual_size()
            for message in (0x0114, 0x0115):  # WM_HSCROLL, WM_VSCROLL: SB_TOP, SB_ENDSCROLL
                user32.send(ui.emu, ui.chart_window, message, 6, 0)
                user32.send(ui.emu, ui.chart_window, message, 8, 0)
            ui.tool(step[1])
            ui.drag(ui.chart_window, (step[2], step[3]), (step[4], step[5]))
        elif kind == "text":
            # The text tool (0x4A74B9) opens a text control at the point (0x47B10A); the characters go to it, and the
            # save ends the editing, which makes the text box (0x47BC30).
            # A text box still being typed ends with a click on the chart, as a hand would end it; pressing the tool
            # again keeps it open.
            focus = user32.windows(ui.emu).get(user32._state(ui.emu)["focus"])
            if focus is not None and focus.cls.name == "TENCLASS":
                ui.click(ui.chart_window, step[1], step[2])
            ui.actual_size()
            for message in (0x0114, 0x0115):
                user32.send(ui.emu, ui.chart_window, message, 6, 0)
                user32.send(ui.emu, ui.chart_window, message, 8, 0)
            ui.tool(3002)
            ui.click(ui.chart_window, step[1], step[2])
            target = user32._state(ui.emu)["focus"]
            for c in step[3]:
                user32.send(ui.emu, target, 0x0102, ord(c), 1)  # WM_CHAR
                target = user32._state(ui.emu)["focus"]
        elif kind == "type":
            # Typing into a box (0x4C8E27): the first character, sent to the chart window, opens the selected box's
            # text for editing and replaces its first field; the rest go to the text's window, and Tab moves to the
            # next field. The box is clicked first unless the step names none (the box a tool just made). The save
            # ends the editing.
            if step[1] is not None:
                point = seen[step[1]] = box_point(ui, step[1])
                if point is None:
                    return {"missing": step[1]}
                ui.tool(3001)
                ui.click(ui.chart_window, *point)
            target = ui.chart_window
            focus = user32.windows(ui.emu).get(user32._state(ui.emu)["focus"])
            if step[1] is None and focus is not None and focus.cls.name == "TENCLASS":
                target = focus.hwnd  # File > New opens its box's text for typing
            for f, text in enumerate(step[2]):
                if f:
                    user32.send(ui.emu, target, 0x0100, 0x09, 1)  # WM_KEYDOWN VK_TAB
                    user32.send(ui.emu, target, 0x0101, 0x09, 1)
                for c in text:
                    user32.send(ui.emu, target, 0x0102, ord(c), 1)  # WM_CHAR
                    target = user32._state(ui.emu)["focus"]
        elif kind == "colour":
            # A colour command and the swatch its dialog is answered with (generate._pick).
            from orgharness.generate import _pick

            ui.answer("ColorDlgName", _pick(step[2], step[3]))
            try:
                ui.command(step[1])
            except CommandDisabled as exc:
                refused.append(str(exc))
        elif kind == "font":
            # Text > Font with the common Font dialog answered (ui.choose_font: face, points, bold, italic, underline,
            # strikeout).
            ui.choose_font(**step[1])
            try:
                ui.command(401)
            except CommandDisabled as exc:
                refused.append(str(exc))
        elif kind == "command":
            try:
                ui.command(step[1])
            except CommandDisabled as exc:
                refused.append(str(exc))
        else:
            raise ValueError(f"unknown step {step!r}")
    shrink(ui, rects)
    ui.restore_view()
    saved = chart.save()
    result = {"sha256": hashlib.sha256(saved).hexdigest() if saved else None, "saved": saved}
    if refused:
        result["refused"] = refused
    if drops:
        result["drops"] = drops
    if saved and any(step[:2] == ["command", 325] for step in steps):
        result["silent_sizes"] = silent_sizes(saved)
    if len(chart.emu.messages) > said:
        result["messages"] = [str(m) for m in chart.emu.messages[said:]]
    return result


def silent_sizes(data: bytes) -> List[List[int]]:
    """The width and height each silent position's 0x0054 holds, in the order of the file.

    The program makes the silent position the assistants' style adds (0x417E0C) from a rectangle on the stack that it
    never sets, so the size it saves is left over from other code: in the harness, a heap address taken from a stack
    address. A writer saves 0 there, and the test puts the program's in its place before comparing."""
    from . import opx

    sizes, silent = [], False
    for item in opx.parse(data).records():
        if item.id == 0x0051:
            silent = int.from_bytes(item.payload[2:4], "little") == 4
        elif item.id == 0x0054 and silent:
            sizes.append([int.from_bytes(item.payload[6:8], "little"), int.from_bytes(item.payload[8:10], "little")])
            silent = False
    return sizes


def cases(only: Optional[str] = None) -> List[Tuple[str, str, list]]:
    """(key, base, steps) for every case: each box tool on each box of each base, Edit > Clear on each box, and a few
    edits one after another."""
    out = []
    for file in sorted(os.listdir(BASES)):
        if not file.endswith(".opx") or " " in file:
            continue
        base = os.path.splitext(file)[0]
        with open(os.path.join(BASES, file), "rb") as f:
            count = _box_count(f.read())
        for n in range(1, count + 1):
            box = f"B{n:02}"
            for tool, name in TOOLS.items():
                out.append((f"{base}/{box}/{name}", file, [["tool", tool, box]]))
            select = ["select", box, *REACH[(base, box)]] if (base, box) in REACH else ["select", box]
            out.append((f"{base}/{box}/Delete", file, [select, ["command", 211]]))
            if (base, box) not in REACH:
                out.append((f"{base}/{box}/TypeShort", file, [["type", box, ["Q"]]]))
                out.append((f"{base}/{box}/TypeLong", file, [["type", box, ["Bartholomew Fitzwilliam-Smythe", "Head of Corporate Strategy"]]]))
        # The selection tool dragging each box onto another: before it, after it, and below it as a subordinate.
        for n in range(2, count + 1):
            box = f"B{n:02}"
            for m in sorted({2, count}):
                onto = f"B{m:02}"
                if m == n:
                    continue
                # A box the chart was saved with selected opens its text when pressed, so the page is clicked first.
                first = [["deselect"]] if (base, box) in REACH or (base, onto) in REACH else []
                for where in ("before", "after", "below"):
                    out.append((f"{base}/{box}/Move{onto}{where.title()}", file, first + [["drag", box, onto, where]]))
        # Edits one after another, which the program makes on the chart as it laid it out after the edit before: a tool
        # leaves its new box selected, so Clear then takes that out.
        chains = {
            "SubordinateThenClear": [["tool", 3004, "B01"], ["command", 211]],
            "CoWorkerThenClear": [["tool", 3006, "B01"], ["command", 211]],
            "SubordinateThenAssistant": [["tool", 3004, "B01"], ["tool", 3008, "B01"]],
            "ManagerThenSubordinate": [["tool", 3007, "B01"], ["tool", 3004, "B01"]],
            "SubordinateThenType": [["tool", 3004, "B01"], ["type", None, ["Ann Lee", "Sales"]]],
        }
        if count >= 2 and (base, "B02") not in REACH:
            chains["ClearThenSubordinate"] = [["select", "B02"], ["command", 211], ["tool", 3004, "B01"]]
            # A tool used on another box ends the typing; used on the box being typed it is refused.
            chains["TypeThenSubordinate"] = [["type", "B02", ["Jowain"]], ["tool", 3004, "B01"]]
        if count >= 3 and (base, "B02") not in REACH and (base, "B03") not in REACH:
            chains["ClearTwice"] = [["select", "B02"], ["command", 211], ["select", "B03"], ["command", 211]]
        from orgharness.generate import BORDER_COMMANDS

        # Edit > Copy (203) or Cut (202) of a box, its branch (Select > Branch, 1107) or its group (1106), then
        # Edit > Paste (205) on another box.
        def pick(name):
            return ["select", name, *REACH[(base, name)]] if (base, name) in REACH else ["select", name]

        # Edit > Copy, Cut and Paste. A click on a box that is already selected opens its text, where Paste pastes
        # text, so the page is clicked first to deselect the copied boxes.
        def onto(name):
            return [["deselect"], pick(name)]

        last = f"B{count:02}"
        for n in range(1, count + 1):
            box_ = f"B{n:02}"
            for target in sorted({"B01", last}):
                out.append((f"{base}/Clipboard/Copy{box_}Paste{target}", file, [pick(box_), ["command", 203], *onto(target), ["command", 205]]))
            if n > 1:
                out.append((f"{base}/Clipboard/Cut{box_}PasteB01", file, [pick(box_), ["command", 202], *onto("B01"), ["command", 205]]))
        if count >= 2:
            out.append((f"{base}/Clipboard/CopyBranchB02Paste{last}", file, [pick("B02"), ["command", 1107], ["command", 203], *onto(last), ["command", 205]]))
            out.append((f"{base}/Clipboard/CopyGroup{last}PasteB01", file, [pick(last), ["command", 1106], ["command", 203], *onto("B01"), ["command", 205]]))
            out.append((f"{base}/Clipboard/CopyB02PasteB01Twice", file, [pick("B02"), ["command", 203], *onto("B01"), ["command", 205], ["command", 205]]))
            out.append((f"{base}/Clipboard/CopyB02PasteNewBox", file, [pick("B02"), ["command", 203], ["tool", 3004, "B01"], ["command", 205]]))
            out.append((f"{base}/Clipboard/CutB02Only", file, [pick("B02"), ["command", 202]]))
        out.append((f"{base}/Clipboard/CopyAllPasteB01", file, [["command", 1101], ["command", 203], *onto("B01"), ["command", 205]]))
        if base == "Tree05":
            # A paste the program refuses as too large, then more edits on the chart as it was before the paste: a
            # second paste, a tool on the box pasted on, typing, a box style and a smaller paste.
            too_big = [["command", 1101], ["command", 203], *onto("B01"), ["command", 205]]
            out.append((f"{base}/Clipboard/TooBigTwice", file, [*too_big, ["command", 205]]))
            out.append((f"{base}/Clipboard/TooBigThenSubordinate", file, [*too_big, ["tool", 3004, "B01"]]))
            out.append((f"{base}/Clipboard/TooBigThenType", file, [*too_big, ["type", "B02", ["Jowain"]]]))
            out.append((f"{base}/Clipboard/TooBigThenBorder", file, [*too_big, ["command", BORDER_COMMANDS[2]]]))
            out.append((f"{base}/Clipboard/TooBigThenCopyB02PasteB03", file,
                        [*too_big, *onto("B02"), ["command", 203], *onto("B03"), ["command", 205]]))
        # The Boxes and Styles menus on one box: each border, shadow and border line, a fill and a border colour, and
        # each group style.

        box = "B02" if count >= 2 and (base, "B02") not in REACH else "B01"
        commands = {f"Border{n}": c for n, c in enumerate(BORDER_COMMANDS, 1)}
        commands.update({f"Shadow{n}": 1600 + n for n in range(1, 9)})
        commands.update({"BorderLineDotted": 2102, "BorderLineDashed": 2103})
        # Styles > 1 to 40 by the label each has in the menu; 325 and 331 set the style of assistants.
        commands.update({f"Style{label}": c for c, label in
                         {311: "1", 300: "2", 303: "5", 307: "7", 310: "10", 321: "11", 306: "23", 313: "22", 317: "17",
                          320: "20", 331: "21", 305: "25", 314: "26", 325: "28", 334: "40"}.items()})
        for name, command in commands.items():
            if name.startswith("Style"):
                # A group style on the box's whole group (Select > Group), which keeps the group whole; with the box
                # alone selected, the program splits its group round it.
                out.append((f"{base}/Style/{name}", file, [["select", box], ["command", 1106], ["command", command]]))
            else:
                out.append((f"{base}/Style/{name}", file, [["select", box], ["command", command]]))
        if base == "Tree00":
            # A group style with one box selected alone, which the program splits its group round (0x417636, and
            # 0x417C0F for assistants): the first, a middle and the last box of a group.
            for one in ("B02", "B04", "B06"):
                for name, command in commands.items():
                    if name.startswith("Style"):
                        out.append((f"{base}/StyleBox/{one}{name}", file, [["select", one], ["command", command]]))
        # A border, shadow or border line on a box in a text list or a stack, whose boxes keep no border of their own:
        # on the whole group, and on the box alone.
        for style, label in ((313, "TextList"), (314, "Stack")):
            made = [["select", box], ["command", 1106], ["command", style]]
            for name in ("Border1", "Border3", "Border8", "Shadow1", "Shadow3", "BorderLineDotted"):
                out.append((f"{base}/Style/{label}Group{name}", file, made + [["command", commands[name]]]))
                out.append((f"{base}/Style/{label}One{name}", file, made + [["deselect"], ["select", box], ["command", commands[name]]]))
                if count >= 3 and (base, "B03") not in REACH:
                    out.append((f"{base}/Style/{label}Second{name}", file, made + [["deselect"], ["select", "B03"], ["command", commands[name]]]))
            out.append((f"{base}/Style/{label}GroupBorderColour04", file, made + [["colour", 513, 0, 4]]))
            # The group selected again after the style: Select > Group selects the group's lines too.
            again = made + [["deselect"], ["select", box], ["command", 1106]]
            out.append((f"{base}/Style/{label}AgainBorder3", file, again + [["command", commands["Border3"]]]))
        # A shadow, border line or border colour on a box with no border.
        none = [["select", box], ["command", commands["Border1"]]]
        out.append((f"{base}/Style/NoBorderThenShadow3", file, none + [["command", commands["Shadow3"]]]))
        out.append((f"{base}/Style/NoBorderThenBorderLineDotted", file, none + [["command", 2102]]))
        out.append((f"{base}/Style/NoBorderThenBorderColour04", file, none + [["colour", 513, 0, 4]]))
        for name, command in (("Fill", 511), ("BorderColour", 513)):
            for swatch in (4, 9):
                out.append((f"{base}/Style/{name}{swatch:02}", file, [["select", box], ["colour", command, swatch // 8, swatch % 8]]))
        # The Lines menu on the box's group (Select > Group) and on every group (Select > Connecting Lines): each
        # thickness, each style, and a colour.
        lines = {f"Thickness{label}": c for c, label in ((1700, "None"), (1701, "Hairline"), (1702, "1pt"), (1704, "2pt"),
                                                         (1706, "3pt"), (1708, "4pt"), (1710, "5pt"), (1712, "6pt"))}
        lines.update({"StyleSolid": 1801, "StyleDotted": 1802, "StyleDashed": 1803})
        for name, command in lines.items():
            out.append((f"{base}/Lines/Group{name}", file, [["select", box], ["command", 1106], ["command", command]]))
            out.append((f"{base}/Lines/All{name}", file, [["command", 1109], ["command", command]]))
        for swatch in (4, 9):
            out.append((f"{base}/Lines/GroupColour{swatch:02}", file, [["select", box], ["command", 1106], ["colour", 512, swatch // 8, swatch % 8]]))
            out.append((f"{base}/Lines/AllColour{swatch:02}", file, [["command", 1109], ["colour", 512, swatch // 8, swatch % 8]]))
        # The drawing tools: the straight line tool each way, too short and along the page's top edge, the diagonal
        # line tool from each corner and made 10 one way, and the rectangle tool. A drag that leaves the page scrolls
        # the window as it goes (0x4A42B7), which the API leaves out.
        draws = {"LineAcross": (3009, 190, 300, 490, 340), "LineDown": (3009, 190, 300, 230, 600),
                 "LineBack": (3009, 490, 450, 190, 300), "LineShort": (3009, 190, 300, 199, 305),
                 "LineTen": (3009, 190, 300, 200, 300), "LineSquare": (3009, 190, 300, 290, 400),
                 "DiagonalDown": (3010, 190, 300, 490, 450), "DiagonalUp": (3010, 190, 450, 490, 300),
                 "DiagonalBackUp": (3010, 490, 450, 190, 300), "DiagonalBackDown": (3010, 490, 300, 190, 450),
                 "DiagonalFlat": (3010, 190, 300, 490, 300), "DiagonalFlatBack": (3010, 490, 300, 190, 300),
                 "DiagonalNarrow": (3010, 190, 300, 193, 450), "DiagonalShort": (3010, 190, 300, 195, 305),
                 "Rectangle": (3012, 190, 300, 490, 450), "RectangleBack": (3012, 490, 450, 190, 300),
                 "RectangleThin": (3012, 190, 300, 490, 305), "RectangleTen": (3012, 190, 300, 200, 310),
                 "LineFromCorner": (3009, 0, 0, 300, 5)}
        for name, (tool, *points) in draws.items():
            out.append((f"{base}/Draw/{name}", file, [["draw", tool, *points]]))
        # The text tool clicked on blank page and typed into: short, long, several lines, one letter, low on the page
        # and nothing. A click on a box or the title edits that instead, which the API leaves to Box.SetText.
        texts = {"TextShort": (190, 400, "Hello"), "TextLong": (190, 400, "Bartholomew Fitzwilliam-Smythe, Head of Strategy"),
                 "TextLines": (190, 400, "First line\rSecond, longer line\rThird"), "TextOne": (190, 400, "Q"),
                 "TextLow": (300, 1500, "Low"), "TextEmpty": (190, 400, ""), "TextTooLow": (300, 1530, "Gone")}
        for name, (x, y, text) in texts.items():
            out.append((f"{base}/Draw/{name}", file, [["text", x, y, text]]))
        # The connector tool: every pair of sides from one box to the next, the same sides the other way, a box to
        # itself, and a fifth connector on one box.
        if count >= 3 and (base, "B02") not in REACH and (base, "B03") not in REACH:
            sides = ("left", "top", "right", "bottom")
            for a in sides:
                for b in sides:
                    out.append((f"{base}/Connect/{a.title()}To{b.title()}", file, [["connect", "B02", a, "B03", b]]))
            for a in ("left", "right"):
                out.append((f"{base}/Connect/{a.title()}To{a.title()}Back", file, [["connect", "B03", a, "B02", a]]))
            out.append((f"{base}/Connect/Itself", file, [["connect", "B02", "right", "B02", "left"]]))
            out.append((f"{base}/Connect/ToTop", file, [["connect", "B02", "top", "B01", "bottom"]]))
            chains["ConnectFive"] = [["connect", "B02", s1, "B03", s2] for s1, s2 in
                                     (("top", "top"), ("bottom", "bottom"), ("right", "left"), ("top", "bottom"), ("bottom", "top"))]
            chains["ConnectThenClear"] = [["connect", "B02", "bottom", "B03", "bottom"], ["select", "B03"], ["command", 211]]
            chains["ConnectThenSubordinate"] = [["connect", "B02", "bottom", "B03", "bottom"], ["tool", 3004, "B02"]]
            # Connectors whose offsets the program sets when they're drawn, and boxes that move after: does the
            # offset keep the boxes' places when drawn?
            chains["ConnectAcrossThenCoWorker"] = [["connect", "B02", "top", "B03", "bottom"], ["tool", 3006, "B02"]]
            chains["ConnectUpThenCoWorker"] = [["connect", "B02", "top", "B01", "bottom"], ["tool", 3005, "B02"]]
            # A connector past a box, then that box cleared, so the boxes come closer than the offset.
            if count >= 4 and (base, "B04") not in REACH:
                chains["ConnectPastThenClear"] = [["connect", "B02", "top", "B04", "bottom"], ["select", "B03"], ["command", 211]]
                chains["ConnectPastLeftThenClear"] = [["connect", "B04", "left", "B02", "right"], ["select", "B03"], ["command", 211]]
            chains["ConnectAcrossThenType"] = [["connect", "B02", "top", "B03", "bottom"],
                                               ["type", "B02", ["Bartholomew Fitzwilliam-Smythe", "Head of Strategy"]]]
        # A click on a box deselects the drawing objects.
        if count >= 2:
            chains["DrawThenSubordinate"] = [["draw", 3012, 190, 300, 490, 450], ["tool", 3004, "B02"]]
        # A click on an empty part of the page deselects the boxes and the drawing objects.
        chains["Deselect"] = [["deselect"]]
        chains["DrawThenDeselect"] = [["draw", 3012, 190, 300, 490, 450], ["deselect"]]
        chains["TextTwo"] = [["text", 190, 400, "One"], ["text", 600, 700, "Two"]]
        chains["TextAfterRectangle"] = [["draw", 3012, 190, 300, 490, 450], ["text", 600, 700, "Note"]]
        chains["RectangleAfterText"] = [["text", 600, 700, "Note"], ["draw", 3012, 190, 300, 490, 450]]
        chains["TextTooLowAfterRectangle"] = [["draw", 3012, 190, 300, 490, 450], ["text", 300, 1530, "Gone"]]
        chains["DrawTwo"] = [["draw", 3012, 190, 300, 490, 450], ["draw", 3009, 100, 600, 700, 600]]
        chains["DrawThree"] = [["draw", 3009, 100, 600, 700, 600], ["draw", 3010, 190, 300, 490, 450], ["draw", 3012, 600, 700, 900, 900]]
        # Chart > Background Color: two swatches, and the default after one.
        for swatch in (4, 9):
            out.append((f"{base}/Chart/Background{swatch:02}", file, [["colour", 611, swatch // 8, swatch % 8]]))
        chains["BackgroundThenDefault"] = [["colour", 611, 0, 4], ["colour", 611, 1, 8]]
        chains["LinesDottedThenNone"] = [["command", 1109], ["command", 1802], ["command", 1700]]
        chains["LinesNoneThenThick"] = [["command", 1109], ["command", 1700], ["command", 1706]]
        # The Text menu on one box: each alignment, a colour, and fonts of other faces, sizes and styles; then two
        # fonts in turn, the second on another box, and a colour put back to black.
        for name, command in (("TextLeft", 407), ("TextRight", 408), ("TextCenter", 409)):
            out.append((f"{base}/Text/{name}", file, [["select", box], ["command", command]]))
        for swatch in (0, 4, 9):
            out.append((f"{base}/Text/Colour{swatch:02}", file, [["select", box], ["colour", 404, swatch // 8, swatch % 8]]))
        fonts = {
            "TimesBold": {"face": "Times New Roman", "points": 14, "bold": True},
            "Arial20": {"face": "Arial", "points": 20},
            "ArialItalic8": {"face": "Arial", "points": 8, "italic": True},
            "CourierBoldItalic10": {"face": "Courier New", "points": 10, "bold": True, "italic": True},
        }
        for name, font in fonts.items():
            out.append((f"{base}/Text/Font{name}", file, [["select", box], ["font", font]]))
        chains["FontThenFont"] = [["select", box], ["font", fonts["TimesBold"]], ["select", "B01"], ["font", fonts["CourierBoldItalic10"]]]
        chains["FontTwice"] = [["select", box], ["font", fonts["TimesBold"]], ["select", "B01"], ["font", fonts["TimesBold"]]]
        chains["ColourTwice"] = [["select", box], ["colour", 404, 0, 4], ["colour", 404, 0, 0]]
        # The Color dialog's "default" swatch (generate.DEFAULT_SWATCH) after a colour: the default fill. Text Color
        # and Border Color ignore that cell, and leave the colour as it was.
        chains["FillColourThenDefault"] = [["select", box], ["colour", 511, 0, 4], ["colour", 511, 1, 8]]
        if base == "Tree00":
            # Moves of assistants, and onto boxes with assistants, in a column, and after a group style: the tool's
            # new boxes are named as they are made so that they can be dragged, and a click on another box ends the
            # typing, which shows the name. A box selected isn't a place to drop on (CHF_InvPos), so a click on
            # another box also ends Select > Group. ❓ Dragging the box just clicked leaves three boxes selected.
            end = [["select", "B11"]]
            a1 = [["tool", 3008, "B01"], ["type", None, ["A1"]]] + end
            a2 = [["tool", 3008, "B01"], ["type", None, ["A2"]]] + end
            b04 = [["tool", 3008, "B04"], ["type", None, ["A1"]]] + end
            column = [["select", "B02"], ["command", 1106], ["command", 306]] + end
            comanagers = [["select", "B02"], ["command", 1106], ["command", 334]] + end
            chains.update({
                "MoveAssistantBefore": a1 + [["drag", "A1", "B02", "before"]],
                "MoveAssistantBelow": a1 + [["drag", "A1", "B03", "below"]],
                "MoveAssistantAfterAssistant": a1 + a2 + [["drag", "A1", "A2", "after"]],
                "MoveAssistantOfTwoBelow": a1 + a2 + [["drag", "A1", "B03", "below"]],
                "MoveAssistantOfTwoBefore": a1 + a2 + [["drag", "A2", "B05", "before"]],
                "MoveBelowManagerWithAssistants": a1 + [["drag", "B05", "B01", "below"]],
                "MoveBelowAssistant": a1 + [["drag", "B05", "A1", "below"]],
                "MoveBelowAssistantsOnly": b04 + [["drag", "B14", "B04", "below"]],
                "MoveAssistantBelowAssistantsOnly": b04 + a2 + [["drag", "A2", "B04", "below"]],
                "MoveAssistantBelowManager": b04 + [["drag", "A1", "B01", "below"]],
                "MoveInColumnAfter": column + [["drag", "B03", "B05", "after"]],
                "MoveInColumnBefore": column + [["drag", "B06", "B02", "before"]],
                "MoveIntoColumn": column + [["drag", "B14", "B04", "after"]],
                "MoveOutOfColumn": column + [["drag", "B04", "B13", "before"]],
                "MoveTwice": [["drag", "B03", "B14", "after"], ["drag", "B13", "B03", "below"]],
                "MoveThenSubordinate": [["drag", "B07", "B04", "below"], ["tool", 3004, "B07"]],
                "MoveLastOfGroup": [["drag", "B08", "B05", "before"], ["drag", "B07", "B10", "below"]],
                "MoveIntoCoManagers": comanagers + [["drag", "B14", "B03", "after"]],
                "MoveBelowCoManager": comanagers + [["drag", "B14", "B03", "below"]],
                "MoveCoManager": comanagers + [["drag", "B03", "B11", "before"]],
                "MoveOutOfGathered": comanagers + [["drag", "B07", "B03", "before"]],
                "MoveIntoGathered": comanagers + [["drag", "B04", "B10", "after"]],
                "MoveBelowGathered": comanagers + [["drag", "B04", "B07", "below"]],
                "StyleGathered": comanagers + [["select", "B07"], ["command", 1106], ["command", 306]],
            })
        for name, steps in chains.items():
            out.append((f"{base}/Chain/{name}", file, steps))
    # File > New, which builds a chart of one box when the program finds no TEMPLATE.MSO, as in the harness. New.opx
    # among the bases is the file this saves, so the edits above also run on a new chart as saved and opened again.
    out.append(("New/Save", "Tree00.opx", [["command", 101]]))
    # Typing into the box File > New opens for typing, then a tool on it.
    typed = [["command", 101], ["type", None, ["Ann Lee", "Sales"]]]
    out.append(("New/Type", "Tree00.opx", typed))
    out.append(("New/TypeThenSubordinate", "Tree00.opx", typed + [["tool", 3004, "Ann"]]))
    out.append(("New/TypeThenAssistant", "Tree00.opx", typed + [["tool", 3008, "Ann"]]))
    # Runs.opx is Tree00 with B02's name in three runs (bold, then coloured, then larger), for the Text menu only.
    out = [c for c in out if not c[0].startswith("Runs/") or "/Text/" in c[0]]
    # Typing over a name in runs, and over it and the field after it.
    out.append(("Runs/Type/Name", "Runs.opx", [["type", "B02", ["Jowain"]]]))
    out.append(("Runs/Type/Letter", "Runs.opx", [["type", "B02", ["Q"]]]))
    out.append(("Runs/Type/NameAndTitle", "Runs.opx", [["type", "B02", ["Jowain", "Boss"]]]))
    # HiddenBranch.opx is Tree00.opx with B04's branch hidden (0x0051 offset 8), which the program keeps in its own
    # chart. Its cases are the group styles on B02's group, whose boxes have groups below some shown and one hidden.
    out = [c for c in out if not c[0].startswith("HiddenBranch/") or c[0].split("/")[1] == "Style"]
    # Spaced.opx is Tree00.opx with space before B04 and values at 0x0051 offset 24 of B04 and B05, which a group
    # style clears (_PGSetBranchID).
    out = [c for c in out if not c[0].startswith("Spaced/") or c[0].split("/")[1] == "Style"]
    return [c for c in out if only is None or fnmatch.fnmatchcase(c[0], only + "*")]


def _box_count(data: bytes) -> int:
    """How many boxes the base names: the highest Bnn in its texts."""
    import re

    return max((int(m) for m in re.findall(rb"\x00?B(\d\d)\x00", data)), default=0)


def _work(item: Tuple[str, str, list]) -> Tuple[str, dict]:
    global _chart
    if _chart is None:
        _chart = OrgChart()
    key, file, steps = item
    with open(os.path.join(BASES, file), "rb") as f:
        base = f.read()
    try:
        return key, run(_chart, base, steps)
    except Exception as e:  # noqa: BLE001 - recorded, so the C# test can skip it
        _chart = OrgChart()
        return key, {"error": f"{type(e).__name__}: {e}"}


def main(argv: Sequence[str] = None) -> int:
    ap = argparse.ArgumentParser(prog="orgharness.edits", description=__doc__,
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("out")
    ap.add_argument("--only", help="only the cases whose key starts with this (a glob pattern)")
    ap.add_argument("--jobs", type=int, default=1)
    ap.add_argument("--write", help="also write each saved file to this folder, named by its case")
    args = ap.parse_args(argv)

    def keep(key: str, value: dict) -> dict:
        saved = value.pop("saved", None)
        if args.write and saved:
            os.makedirs(args.write, exist_ok=True)
            with open(os.path.join(args.write, key.replace("/", "_") + ".opx"), "wb") as f:
                f.write(saved)
        return value

    items = cases(args.only)
    steps = {key: s for key, _, s in items}
    result: Dict[str, dict] = {}
    step = max(1, len(items) // 20)
    if args.jobs > 1:
        from concurrent.futures import ProcessPoolExecutor

        with ProcessPoolExecutor(args.jobs) as pool:
            for n, (key, value) in enumerate(pool.map(_work, items, chunksize=4), 1):
                result[key] = {"steps": steps[key], "base": key.split("/")[0], **keep(key, value)}
                if n % step == 0:
                    print(f"{n}/{len(items)}", flush=True)
    else:
        for n, item in enumerate(items, 1):
            key, value = _work(item)
            result[key] = {"steps": item[2], "base": key.split("/")[0], **keep(key, value)}
            if n % step == 0:
                print(f"{n}/{len(items)}", flush=True)

    with gzip.open(args.out, "wt") as f:
        json.dump(dict(sorted(result.items())), f, indent=0)
    print(f"{len(result)} cases written to {args.out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
