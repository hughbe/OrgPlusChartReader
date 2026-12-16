"""Calls of the program's box measure, for the C# box measure's tests.

    python -m orgharness.measures OUT.json.gz CHART.opx ... [--more CHART.opx ... | @LIST] [--jobs N]

The box measure (0x440DAD, docs/rendering/box-size.md) sizes one box from its template and its text: it has the
text control measure each field that isn't measured at the width it needs, places the fields row by row, gives the
box's width and height to its level (0x44050A) and takes the level's back. Each case is one call: the group block
handed to it ("handed"), the entry and box, the table of levels ("levelsHanded"), the box's compiled template
("template"), the text the control starts a missing field from ("blank"), the box's text objects ("texts") and the
document's fields ("fields") as the measure found them, the text control's width ("width": it keeps the last it
was given, from one measure to the next), its state block ("control") and the document's font list and face map it
takes faces from ("fonts", "faces"); each text object the measure stored ("stores": where, which field, the
text control's width, and the object), each label's width it measured (0x44092D, "labels"); and its result, the
group block, table of levels, template and the two collections as it left them.
"""

from __future__ import annotations

import argparse
import gzip
import json
import os
import struct
import sys
from typing import List, Optional, Set

from windowsharness.winapi import HANDLERS

from .rows import _b64, _block, _id, _parallel_with, _signed

MEASURE, MEASURE_RET = 0x440DAD, 0x4438C0
LOOKUP, LOOKUP_RET = 0x476B89, 0x476C97
STORE = 0x4D9D6A           # a text object stored in a collection (collection, index, object, 1)
SET_WIDTH = 0x441C30       # SendMessageA(control, 0x472, 0, width | 32000 << 16): the width to measure at
START_WIDTH = 0x43F7F3     # the sizing driver's, 32000, when it makes the text control
LABEL, LABELLED = 0x44211A, 0x44211F  # the call of the label's width (0x44092D), and where it returns
FIELDS = 0x5310E4          # the handle of the document's fields (object 100, 0x66)
TEXTS_KIND = 0x66
# The stores' places in the measure: a missing field made from the blank text, the text control's measure of a
# field, of a field put through its name format, and of a field at the width it is to wrap at.
STORES = {0x441798: "blank", 0x441802: "blank", 0x441A5B: "measured", 0x441B1E: "named", 0x441CAB: "wrapped"}


def _control(emu, hwnd: int) -> dict:
    """The text control's state block, and the font list (+0x1E4) and face map (+0x1E0) it measures with."""
    from .textcontrol import STATE_SIZE, _global
    handle = HANDLERS["GetWindowLongA"][0](emu, hwnd, 0) if hwnd else 0
    if not handle:
        return {"control": None, "fonts": None, "faces": None}
    block = bytes(emu.read(HANDLERS["GlobalLock"][0](emu, handle), STATE_SIZE))
    faces, fonts = struct.unpack_from("<2I", block, 0x1E0)
    return {"control": _b64(block), "fonts": _b64(_global(emu, fonts)), "faces": _b64(_global(emu, faces))}


class MeasureRecorder:
    """A probe (orgharness.app.OrgChart.open) that records each call of the box measure."""

    def __init__(self):
        self.cases: List[dict] = []
        self.frame: Optional[dict] = None
        self.lookups: List[tuple] = []
        self.width = 0  # the text control's width: it keeps it from one measure to the next

    def start(self, emu) -> None:
        if not getattr(emu, "measure_hooks", False):
            emu.measure_hooks = True
            hooks = [(MEASURE, "_enter"), (MEASURE_RET, "_leave"), (LOOKUP, "_lookup"), (LOOKUP_RET, "_looked_up"),
                     (SET_WIDTH, "_width"), (START_WIDTH, "_width"), (LABELLED, "_labelled")]
            hooks += [(site, "_store") for site in STORES]
            for address, name in hooks:
                emu.watch(address, lambda e, n=name: e.measure_recorder and getattr(e.measure_recorder, n)(e))
            from unicorn import UC_HOOK_BLOCK

            def block(uc, address, size, _, e=emu):
                if e.measure_recorder:
                    e.measure_recorder._block(address)

            emu.uc.hook_add(UC_HOOK_BLOCK, block, begin=MEASURE, end=MEASURE_RET)
        emu.measure_recorder = self

    def stop(self, emu) -> None:
        emu.measure_recorder = None

    def _enter(self, emu) -> None:
        esp = emu.reg("esp")
        args = [emu.u32(esp + 4 + 4 * i) for i in range(9)]
        group = _block(emu, args[2])
        fields = emu.u32(FIELDS)
        self.frame = {
            "handle": args[2], "levels": args[6], "fieldsHandle": fields, "textsHandle": None, "templateHandle": args[5],
            "case": {"group": _id(group), "index": _signed(args[3]), "box": _signed(args[4]), "handed": _b64(group),
                     "levelsHanded": _b64(_block(emu, args[6])), "template": _b64(_block(emu, args[5])),
                     "blank": _b64(_block(emu, args[8])) if args[8] else None, "width": self.width,
                     "fields": _b64(_block(emu, fields)) if fields else None, "texts": None,
                     **_control(emu, args[7]),
                     "stores": [], "labels": []},
            "edges": set(), "previous": 0}

    def _block(self, address: int) -> None:
        frame = self.frame
        if frame:
            frame["edges"].add(frame["previous"] << 32 | address)
            frame["previous"] = address

    def _lookup(self, emu) -> None:
        if self.frame:
            esp = emu.reg("esp")
            self.lookups.append((emu.u32(esp + 8), emu.u32(esp + 16)))

    def _looked_up(self, emu) -> None:
        frame = self.frame
        if not frame or not self.lookups:
            return
        kind, out = self.lookups.pop()
        if emu.reg("eax") == 0 and kind == TEXTS_KIND and frame["textsHandle"] is None:
            frame["textsHandle"] = emu.u32(out)
            frame["case"]["texts"] = _b64(_block(emu, frame["textsHandle"]))

    def _width(self, emu) -> None:
        self.width = emu.u32(emu.reg("esp") + 12) & 0xFFFF

    def _store(self, emu) -> None:
        frame = self.frame
        if not frame:
            return
        esp = emu.reg("esp")
        collection, index, data = emu.u32(esp), emu.u32(esp + 4), emu.u32(esp + 8)
        size = emu.u32(data + 12)
        where = STORES[emu.reg("eip")]
        frame["case"]["stores"].append({
            "where": where, "index": _signed(index),
            "into": "texts" if collection == frame["textsHandle"] else "fields" if collection == frame["fieldsHandle"]
            else "other",
            "width": self.width, "object": _b64(bytes(emu.read(data, size)))})

    def _labelled(self, emu) -> None:
        if self.frame:
            self.frame["case"]["labels"].append(_signed(emu.reg("eax")))

    def _leave(self, emu) -> None:
        frame, self.frame = self.frame, None
        if not frame:
            return
        case = frame["case"]
        case["result"] = _signed(emu.reg("eax"))
        case["left"] = _b64(_block(emu, frame["handle"]))
        case["levelsLeft"] = _b64(_block(emu, frame["levels"]))
        case["templateLeft"] = _b64(_block(emu, frame["templateHandle"]))
        case["textsLeft"] = _b64(_block(emu, frame["textsHandle"])) if frame["textsHandle"] else None
        case["fieldsLeft"] = _b64(_block(emu, frame["fieldsHandle"])) if frame["fieldsHandle"] else None
        case["_edges"] = frame["edges"]
        self.cases.append(case)


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.measures")
    p.add_argument("out")
    p.add_argument("charts", nargs="+", help="charts whose every call is kept")
    p.add_argument("--more", nargs="*", default=[], help="charts whose calls are kept only for a new branch, or "
                   "@FILE for a file listing them")
    p.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 2) - 1))
    a = p.parse_args(argv)
    more: List[str] = []
    for m in a.more:
        if m.startswith("@"):
            with open(m[1:]) as f:
                more += [line.strip() for line in f if line.strip()]
        else:
            more.append(m)

    cases: List[dict] = []
    seen_cases = set()
    edges: Set[int] = set()

    def keep(case: dict, only_new: bool) -> None:
        case_edges = set(case.pop("_edges"))
        case.pop("_chart", None)
        if only_new and case_edges <= edges:
            return
        key = json.dumps(case, sort_keys=True)
        if key not in seen_cases:
            seen_cases.add(key)
            cases.append(case)
            edges.update(case_edges)

    for case in _parallel_with(MeasureRecorder, a.charts, None, a.jobs):
        keep(case, False)
    kept = len(cases)
    if more:
        for case in _parallel_with(MeasureRecorder, more, edges, a.jobs):
            keep(case, True)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    stores = sum(len(c["stores"]) for c in cases)
    print(f"{len(cases)} cases ({kept} from the charts, {len(cases) - kept} more for new branches), {stores} text "
          f"objects stored, {len(edges)} branches")
    return 0


if __name__ == "__main__":
    sys.exit(main())
