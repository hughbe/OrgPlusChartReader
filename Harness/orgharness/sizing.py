"""Calls of the program's sizing driver, for the C# sizing's tests.

    python -m orgharness.sizing OUT.json.gz CHART.opx ... [--more CHART.opx ... | @LIST] [--jobs N]

The sizing driver (0x43F494, docs/rendering/box-size.md) measures the boxes of a group and the groups below it that
are to be measured, sharing their widths and heights through the table of levels (document object 100, 0x68), and
measures again those whose level's size changed. Each case is one call: its arguments, every group block it reads, as
it was when the driver first came to it ("before"), the table of levels before and after ("levelsBefore",
"levelsAfter"), each box it has measured (0x440DAD), which a test takes from the recording ("measures": the group,
the entry and box, the block handed to it, its result, and the block and table of levels it left), and every block as
the driver left it ("after"). Blocks are base64, keyed by group id.
"""

from __future__ import annotations

import argparse
import base64
import gzip
import json
import os
import struct
import sys
from typing import Dict, List, Optional, Set

from .rows import GROUP_KIND, _b64, _block, _id, _parallel_with, _signed

SIZE, SIZE_RET = 0x43F494, 0x44006F
MEASURE, MEASURED = 0x440374, 0x440379  # the walk's call of the box measure, and where it returns
LOOKUP, LOOKUP_RET = 0x476B89, 0x476C97
LEVELS_KIND, LEVELS_ID = 100, 0x68
# The driver, the level sharing again (0x43F098) and the walk (0x440070): the branches a case takes.
SIZING, SIZING_END = 0x43F098, 0x44050A


class SizingRecorder:
    """A probe (orgharness.app.OrgChart.open) that records each call of the sizing driver."""

    def __init__(self):
        self.cases: List[dict] = []
        self.frame: Optional[dict] = None
        self.lookups: List[tuple] = []

    def start(self, emu) -> None:
        if not getattr(emu, "sizing_hooks", False):
            emu.sizing_hooks = True
            for address, name in [(SIZE, "_enter"), (SIZE_RET, "_leave"), (MEASURE, "_measure"),
                                  (MEASURED, "_measured"), (LOOKUP, "_lookup"), (LOOKUP_RET, "_looked_up")]:
                emu.watch(address, lambda e, n=name: e.sizing_recorder and getattr(e.sizing_recorder, n)(e))
            from unicorn import UC_HOOK_BLOCK

            def block(uc, address, size, _, e=emu):
                if e.sizing_recorder:
                    e.sizing_recorder._block(address)

            emu.uc.hook_add(UC_HOOK_BLOCK, block, begin=SIZING, end=SIZING_END - 1)
        emu.sizing_recorder = self

    def stop(self, emu) -> None:
        emu.sizing_recorder = None

    def _enter(self, emu) -> None:
        esp = emu.reg("esp")
        handle = emu.u32(esp + 12)
        data = _block(emu, handle)
        gid = _id(data)
        # The driver never calls itself: one frame at a time.
        self.frame = {"group": gid, "force": _signed(emu.u32(esp + 16)), "progress": 1 if emu.u32(esp + 20) else 0,
                      "handles": {gid: handle}, "before": {gid: _b64(data)}, "levels": None, "levelsBefore": None,
                      "measures": [], "depth": 0, "edges": set(), "previous": 0}

    def _block(self, address: int) -> None:
        frame = self.frame
        if frame and frame["depth"] == 0:
            frame["edges"].add(frame["previous"] << 32 | address)
            frame["previous"] = address

    def _lookup(self, emu) -> None:
        if self.frame:
            esp = emu.reg("esp")
            self.lookups.append((emu.u32(esp + 8), emu.u32(esp + 12), emu.u32(esp + 16)))

    def _looked_up(self, emu) -> None:
        frame = self.frame
        if not frame or not self.lookups:
            return
        kind, ident, out = self.lookups.pop()
        if emu.reg("eax") != 0 or frame["depth"]:
            return
        handle = emu.u32(out)
        if kind == LEVELS_KIND and ident == LEVELS_ID and frame["levels"] is None:
            frame["levels"] = handle
            frame["levelsBefore"] = _b64(_block(emu, handle))
        elif kind == GROUP_KIND:
            data = _block(emu, handle)
            if data is not None:
                gid = _id(data)
                frame["handles"].setdefault(gid, handle)
                frame["before"].setdefault(gid, _b64(data))

    def _measure(self, emu) -> None:
        frame = self.frame
        if not frame:
            return
        esp = emu.reg("esp")
        handle = emu.u32(esp + 8)
        data = _block(emu, handle)
        gid = _id(data)
        frame["handles"].setdefault(gid, handle)
        frame["before"].setdefault(gid, _b64(data))
        frame["measures"].append({"group": gid, "index": _signed(emu.u32(esp + 12)),
                                  "box": _signed(emu.u32(esp + 16)), "handed": _b64(data),
                                  "levelsHanded": _b64(_block(emu, frame["levels"]))})
        frame["depth"] = 1

    def _measured(self, emu) -> None:
        frame = self.frame
        if not frame or not frame["depth"]:
            return
        frame["depth"] = 0
        call = frame["measures"][-1]
        call["result"] = _signed(emu.reg("eax"))
        call["left"] = _b64(_block(emu, frame["handles"][call["group"]]))
        call["levelsLeft"] = _b64(_block(emu, frame["levels"]))

    def _leave(self, emu) -> None:
        frame, self.frame = self.frame, None
        if not frame:
            return
        after = {}
        for gid, handle in frame["handles"].items():
            data = _block(emu, handle)
            if data is not None:
                after[gid] = _b64(data)
        levels = _block(emu, frame["levels"]) if frame["levels"] else None
        self.cases.append({
            "group": frame["group"], "force": frame["force"], "progress": frame["progress"],
            "result": _signed(emu.reg("eax")), "before": frame["before"], "levelsBefore": frame["levelsBefore"],
            "measures": frame["measures"], "after": after, "levelsAfter": _b64(levels) if levels else None,
            "_edges": frame["edges"]})


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.sizing")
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

    for case in _parallel_with(SizingRecorder, a.charts, None, a.jobs):
        keep(case, False)
    kept = len(cases)
    if more:
        for case in _parallel_with(SizingRecorder, more, edges, a.jobs):
            keep(case, True)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    measures = sum(len(c["measures"]) for c in cases)
    forced = sum(1 for c in cases if c["force"])
    print(f"{len(cases)} cases ({kept} from the charts, {len(cases) - kept} more for new branches, {forced} forced), "
          f"{measures} boxes measured, {len(edges)} branches")
    return 0


if __name__ == "__main__":
    sys.exit(main())
