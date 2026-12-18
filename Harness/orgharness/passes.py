"""Calls of the top of the program's layout, for the C# layout's tests.

    python -m orgharness.passes OUT.json.gz CHART.opx ... [--more CHART.opx ... | @LIST] [--jobs N]

The top of the layout (0x4375BE, docs/rendering/groups.md#the-order-of-the-layout) lays a chart out from its top
group: through the table of style routines (0x52DE00), each group by the row or column routine, the groups below
first, sizing the boxes again where a level's size changed. Each case is one call, a pass of the layout: its arguments,
every group block it reads, as it was when the pass first came to it ("before"), the table of levels before and after
("levelsBefore", "levelsAfter"), each box it measured (0x440DAD), which a test takes from the recording ("measures", as
orgharness.sizing records them), and every block as the pass left it ("after"). Blocks are base64, keyed by group id.
"""

from __future__ import annotations

import argparse
import gzip
import json
import os
import sys
from typing import List, Optional, Set

from .rows import GROUP_KIND, _b64, _block, _id, _parallel_with, _signed
from .sizing import LEVELS_ID, LEVELS_KIND, LOOKUP, LOOKUP_RET, MEASURE, MEASURED

TOP, TOP_RET = 0x4375BE, 0x4377A5
# The routines a pass runs, less the box measure: the column and row routines and their helpers, the contours, the
# top and the style routines, and the sizing driver.
RANGES = [(0x41CDD0, 0x426000), (0x4358C0, 0x4388A0), (0x43F098, 0x44050A)]


class PassRecorder:
    """A probe (orgharness.app.OrgChart.open) that records each pass of the layout."""

    def __init__(self):
        self.cases: List[dict] = []
        self.frame: Optional[dict] = None
        self.lookups: List[tuple] = []

    def start(self, emu) -> None:
        if not getattr(emu, "pass_hooks", False):
            emu.pass_hooks = True
            for address, name in [(TOP, "_enter"), (TOP_RET, "_leave"), (MEASURE, "_measure"),
                                  (MEASURED, "_measured"), (LOOKUP, "_lookup"), (LOOKUP_RET, "_looked_up")]:
                emu.watch(address, lambda e, n=name: e.pass_recorder and getattr(e.pass_recorder, n)(e))
            from unicorn import UC_HOOK_BLOCK

            def block(uc, address, size, _, e=emu):
                if e.pass_recorder:
                    e.pass_recorder._block(address)

            for begin, end in RANGES:
                emu.uc.hook_add(UC_HOOK_BLOCK, block, begin=begin, end=end - 1)
        emu.pass_recorder = self

    def stop(self, emu) -> None:
        emu.pass_recorder = None

    def _enter(self, emu) -> None:
        if self.frame:
            self.frame["nested"] += 1
            return
        esp = emu.reg("esp")
        handle = emu.u32(esp + 16)
        data = _block(emu, handle)
        gid = _id(data)
        self.frame = {"group": gid, "subtreeGap": _signed(emu.u32(esp + 12)), "force": _signed(emu.u32(esp + 20)),
                      "handles": {gid: handle}, "before": {gid: _b64(data)}, "levels": None, "levelsBefore": None,
                      "measures": [], "depth": 0, "nested": 0, "edges": set(), "previous": 0}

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
        frame = self.frame
        if not frame:
            return
        if frame["nested"]:
            frame["nested"] -= 1
            return
        self.frame = None
        after = {}
        for gid, handle in frame["handles"].items():
            data = _block(emu, handle)
            if data is not None:
                after[gid] = _b64(data)
        levels = _block(emu, frame["levels"]) if frame["levels"] else None
        self.cases.append({
            "group": frame["group"], "subtreeGap": frame["subtreeGap"], "force": frame["force"],
            "result": _signed(emu.reg("eax")), "before": frame["before"], "levelsBefore": frame["levelsBefore"],
            "measures": frame["measures"], "after": after, "levelsAfter": _b64(levels) if levels else None,
            "_edges": frame["edges"]})


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.passes")
    p.add_argument("out")
    p.add_argument("charts", nargs="+", help="charts whose every pass is kept, or @FILE for a file listing them")
    p.add_argument("--more", nargs="*", default=[], help="charts whose passes are kept only for a new branch, or "
                   "@FILE for a file listing them")
    p.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 2) - 1))
    a = p.parse_args(argv)

    def listed(names: List[str]) -> List[str]:
        out: List[str] = []
        for m in names:
            if m.startswith("@"):
                with open(m[1:]) as f:
                    out += [line.strip() for line in f if line.strip()]
            else:
                out.append(m)
        return out

    charts, more = listed(a.charts), listed(a.more)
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

    for case in _parallel_with(PassRecorder, charts, None, a.jobs):
        keep(case, False)
    kept = len(cases)
    # The other charts a thousand at a time, each batch's passes kept only for a branch no pass before took, so
    # that few are held at once.
    for start in range(0, len(more), 1000):
        print(f"charts {start + 1} to {min(start + 1000, len(more))} of {len(more)} more", file=sys.stderr, flush=True)
        for case in _parallel_with(PassRecorder, more[start:start + 1000], edges, a.jobs):
            keep(case, True)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    measures = sum(len(c["measures"]) for c in cases)
    print(f"{len(cases)} passes ({kept} from the charts, {len(cases) - kept} more for new branches), "
          f"{measures} boxes measured, {len(edges)} branches")
    return 0


if __name__ == "__main__":
    sys.exit(main())
