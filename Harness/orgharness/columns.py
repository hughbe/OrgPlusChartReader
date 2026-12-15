"""Calls of the program's column routine, for the C# column routine's tests.

    python -m orgharness.columns OUT.json.gz CHART.opx ... [--more CHART.opx ... | @LIST] [--jobs N]

The column routine (0x41D011, docs/rendering/groups.md) lays out a group whose boxes stand in columns: it has the
group layout (0x421A80) place each row of boxes, then moves the rows into columns and draws their lines; a chain's
column then has the chain's last group laid out through the style table and hangs it below (0x4216EC). Each case is
one call: its arguments, every group block it reads, whole, as it was when the routine first came to it ("before"),
each call it makes that a test takes from the recording ("calls": a row of boxes laid out by the group layout, or the
group below laid out through the style table, each with the block handed to it, its result, the block it left and any
group first seen in it ("laidOut"), and the runs of bytes it changed in the others ("changes")), and every block as
the routine left it ("after"). Blocks are base64, keyed by group id.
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

from .rows import GROUP_KIND, RELAYING, SUBTREE_GAP, _b64, _block, _changes, _id, _parallel_with, _signed

COLUMN = 0x41D011
LOCKED = 0x41D053      # just after the group's block is locked
RET = 0x4216EB
COLUMN_END = 0x421A7F  # the routine, and the chain's hanging below (0x4216EC) after it
LOOKUP, LOOKUP_RET = 0x476B89, 0x476C97
# The calls a test takes from the recording: where each is made, where it returns, and what it is.
CALLS = {0x41DA63: "rows", 0x41DB07: "rows", 0x421780: "below"}


class ColumnRecorder:
    """A probe (orgharness.app.OrgChart.open) that records each call of the column routine."""

    def __init__(self):
        self.cases: List[dict] = []
        self.frames: List[dict] = []
        self.lookups: List[tuple] = []

    def start(self, emu) -> None:
        if not getattr(emu, "column_hooks", False):
            emu.column_hooks = True
            hooks = [(COLUMN, "_enter"), (LOCKED, "_locked"), (RET, "_leave"), (LOOKUP, "_lookup"),
                     (LOOKUP_RET, "_looked_up")]
            for site in CALLS:
                hooks += [(site, "_call"), (site + (7 if CALLS[site] == "below" else 5), "_returned")]
            for address, name in hooks:
                emu.watch(address, lambda e, n=name: e.column_recorder and getattr(e.column_recorder, n)(e))
            from unicorn import UC_HOOK_BLOCK

            def block(uc, address, size, _, e=emu):
                if e.column_recorder:
                    e.column_recorder._block(address)

            emu.uc.hook_add(UC_HOOK_BLOCK, block, begin=COLUMN, end=COLUMN_END - 1)
        emu.column_recorder = self

    def stop(self, emu) -> None:
        emu.column_recorder = None

    def _enter(self, emu) -> None:
        esp = emu.reg("esp")
        args = [emu.u32(esp + 4 + 4 * i) for i in range(7)]
        self.frames.append({
            "handle": args[2], "force": _signed(args[3]), "across": _signed(args[4]), "errorAt": args[5],
            "progress": args[6], "subtreeGap": _signed(emu.u32(SUBTREE_GAP)),
            "relaying": _signed(emu.u32(RELAYING)), "error": _signed(emu.u32(args[5])) if args[5] else 0,
            "handles": {}, "before": {}, "calls": [], "depth": 0, "edges": set(), "previous": 0})

    def _block(self, address: int) -> None:
        if self.frames and self.frames[-1]["depth"] == 0:
            frame = self.frames[-1]
            frame["edges"].add(frame["previous"] << 32 | address)
            frame["previous"] = address

    def _see(self, emu, frame: dict, handle: int) -> Optional[int]:
        data = _block(emu, handle)
        if data is None:
            return None
        gid = _id(data)
        frame["handles"].setdefault(gid, handle)
        if frame["depth"] == 0:
            frame["before"].setdefault(gid, _b64(data))
        # A block looked up inside a call, by the call itself or a column it lays out, is one the call may change.
        for outer in self.frames:
            if outer["depth"]:
                outer["calls"][-1]["touched"].setdefault(gid, handle)
        return gid

    def _locked(self, emu) -> None:
        if self.frames:
            frame = self.frames[-1]
            frame["group"] = self._see(emu, frame, frame["handle"])

    def _lookup(self, emu) -> None:
        # Every lookup of a document object (kind, id): a lookup never starts or ends a call of the routine, so one
        # made while a call is open returns while it is still open.
        if self.frames:
            esp = emu.reg("esp")
            self.lookups.append((emu.u32(esp + 8), emu.u32(esp + 16)))

    def _looked_up(self, emu) -> None:
        if not self.frames:
            return
        kind, out = self.lookups.pop()
        if emu.reg("eax") == 0 and kind == GROUP_KIND:
            self._see(emu, self.frames[-1], emu.u32(out))

    def _call(self, emu) -> None:
        if not self.frames or self.frames[-1]["depth"]:
            return
        frame = self.frames[-1]
        esp = emu.reg("esp")
        handle = emu.u32(esp + 8)
        data = _block(emu, handle)
        call = {"kind": CALLS[emu.reg("eip")], "group": _id(data), "handed": _b64(data), "touched": {}}
        if call["kind"] == "rows":
            call.update(first=_signed(emu.u32(esp + 12)), last=_signed(emu.u32(esp + 16)),
                        levelTop=_signed(emu.u32(esp + 20)), force=_signed(emu.u32(esp + 24)))
        else:
            call.update(force=_signed(emu.u32(esp + 20)))
        frame["handles"].setdefault(call["group"], handle)
        call["others"] = {gid: _block(emu, h) for gid, h in frame["handles"].items() if gid != call["group"]}
        frame["calls"].append(call)
        frame["depth"] = 1

    def _returned(self, emu) -> None:
        if not self.frames or not self.frames[-1]["depth"]:
            return
        frame = self.frames[-1]
        frame["depth"] = 0
        call = frame["calls"][-1]
        call["result"] = _signed(emu.reg("eax"))
        call["error"] = _signed(emu.u32(frame["errorAt"])) if frame["errorAt"] else 0
        touched, others = call.pop("touched"), call.pop("others")
        # The call's group whole, and each group first seen in the call; of the others, what the call changed.
        call["laidOut"], call["changes"] = {}, {}
        for gid, handle in [(call["group"], frame["handles"][call["group"]])] + list(touched.items()):
            if gid not in others and gid not in call["laidOut"]:
                data = _block(emu, handle)
                if data is not None:
                    call["laidOut"][gid] = _b64(data)
                    frame["handles"].setdefault(gid, handle)
        for gid, old in others.items():
            new = _block(emu, frame["handles"][gid])
            if old is not None and new is not None and new != old:
                call["changes"][gid] = _changes(old, new)

    def _leave(self, emu) -> None:
        if not self.frames:
            return
        frame = self.frames.pop()
        after = {}
        for gid, handle in frame["handles"].items():
            data = _block(emu, handle)
            if data is not None:
                after[gid] = _b64(data)
        self.cases.append({
            "group": frame.get("group"), "force": frame["force"], "across": frame["across"],
            "progress": 1 if frame["progress"] else 0, "subtreeGap": frame["subtreeGap"],
            "relaying": frame["relaying"], "errorBefore": frame["error"],
            "error": _signed(emu.u32(frame["errorAt"])) if frame["errorAt"] else 0,
            "result": _signed(emu.reg("eax")), "before": frame["before"], "calls": frame["calls"],
            "after": after, "_edges": frame["edges"]})


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.columns")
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

    for case in _parallel_with(ColumnRecorder, a.charts, None, a.jobs):
        keep(case, False)
    kept = len(cases)
    if more:
        for case in _parallel_with(ColumnRecorder, more, edges, a.jobs):
            keep(case, True)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    styles: Dict[int, int] = {}
    for c in cases:
        style = struct.unpack_from("<i", base64.b64decode(c["before"][c["group"]]), 0x34)[0]
        styles[style] = styles.get(style, 0) + 1
    print(f"{len(cases)} cases ({kept} from the charts, {len(cases) - kept} more for new branches), "
          f"{len(edges)} branches; by style:", ", ".join(f"{k} {v}" for k, v in sorted(styles.items())))
    return 0


if __name__ == "__main__":
    sys.exit(main())
