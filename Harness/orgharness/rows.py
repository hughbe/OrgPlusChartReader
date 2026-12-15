"""Calls of the program's row routine, for the C# row routine's tests.

    python -m orgharness.rows OUT.json.gz CHART.opx ... [--more CHART.opx ... | @LIST] [--jobs N]

The row routine (0x421E72, docs/rendering/groups.md) lays out one group: it has each subtree below the group laid out
through the style table, then places the boxes and packs the subtrees with the group's contour. Each case is one
call: its arguments, and every group block it reads or writes, whole, as it was when the routine first looked the
group up ("before"), each subtree as the routine handed it to be laid out ("handed") and as it was after ("laidOut"),
and every block as the routine left it ("after"); and what each layout below returned ("results") and changed in the
other blocks ("changes": runs of bytes). A test can so rerun the routine with the subtrees' layouts taken
from the recording, and check everything it did. Blocks are base64, keyed by group id.
"""

from __future__ import annotations

import argparse
import base64
import gzip
import json
import multiprocessing
import os
import struct
import sys
from typing import Dict, List, Optional, Set

from windowsharness import winapi

ROW = 0x421E72
LOCKED = 0x421F7C      # just after the group's block is locked
LOOKUPS = (0x422783, 0x422CD4, 0x422ED0, 0x424301)  # just after looking a group up: one below, the parent, a grandchild
DISPATCH = 0x4232BC    # the call that lays out the group below, through the style table
DISPATCHED = 0x4232C3  # just after it
LAID_OUT = 0x4232ED    # after it, or after deciding not to
RET = 0x425F81
ROW_END = 0x425F90
ADD_ROW_TOP, ADD_ROW_TOP_END = 0x4360FD, 0x436768
ADD_ROW_TOP_CALL = 0x425A29  # the row routine's call of it; the column routine calls it too
SUBTREE_GAP, RELAYING = 0x5310D0, 0x531074  # globals the routine reads: the gap between subtrees (0x0020 offset 20)
GROUP_KIND = 0x65


def _signed(v: int) -> int:
    return v - (1 << 32) if v & 0x80000000 else v


def _block(emu, handle: int) -> Optional[bytes]:
    block = winapi._moveable(emu, handle)
    if block is None or not block[0]:
        return None
    return bytes(emu.read(block[0], block[1]))


def _id(data: bytes) -> int:
    return struct.unpack_from("<I", data, 0)[0] & 0xFFFF


def _b64(data: bytes) -> str:
    return base64.b64encode(data).decode()


def _changes(old: bytes, new: bytes) -> List[list]:
    """The runs of bytes that differ between two blocks of the same length, each [offset, base64 of the new bytes];
    the bookkeeping at 4 to 0x0F is left out."""
    runs: List[list] = []
    i = 0x10
    while i < len(new):
        if old[i] != new[i]:
            j = i
            while j < len(new) and old[j] != new[j]:
                j += 1
            runs.append([i, _b64(new[i:j])])
            i = j
        else:
            i += 1
    return runs


class RowRecorder:
    """A probe (orgharness.app.OrgChart.open) that records each call of the row routine."""

    def __init__(self):
        self.cases: List[dict] = []
        self.frames: List[dict] = []

    def start(self, emu) -> None:
        # Unicorn keeps hooks for the emulator's life, so they are added once and find the current recorder.
        if not getattr(emu, "row_hooks", False):
            emu.row_hooks = True
            for address, name in [(ROW, "_enter"), (LOCKED, "_locked"), (DISPATCH, "_dispatch"),
                                  (DISPATCHED, "_dispatched"), (LAID_OUT, "_laid_out"), (RET, "_leave"), (ADD_ROW_TOP_CALL, "_top"),
                                  (ADD_ROW_TOP_CALL + 5, "_topped")] + [(a, "_looked_up") for a in LOOKUPS]:
                emu.watch(address, lambda e, n=name: e.row_recorder and getattr(e.row_recorder, n)(e))
            from unicorn import UC_HOOK_BLOCK

            def block(uc, address, size, _, e=emu):
                if e.row_recorder:
                    e.row_recorder._block(address)

            emu.uc.hook_add(UC_HOOK_BLOCK, block, begin=ROW, end=ROW_END - 1)
            emu.uc.hook_add(UC_HOOK_BLOCK, block, begin=ADD_ROW_TOP, end=ADD_ROW_TOP_END - 1)
        emu.row_recorder = self

    def stop(self, emu) -> None:
        emu.row_recorder = None

    def _enter(self, emu) -> None:
        esp = emu.reg("esp")
        args = [emu.u32(esp + 4 + 4 * i) for i in range(9)]
        self.frames.append({
            "handle": args[2], "first": _signed(args[3]), "last": _signed(args[4]), "arg6": _signed(args[5]),
            "arg7": _signed(args[6]), "progress": args[8], "errorAt": args[7],
            "subtreeGap": _signed(emu.u32(SUBTREE_GAP)), "relaying": _signed(emu.u32(RELAYING)),
            "error": _signed(emu.u32(args[7])) if args[7] else 0,
            "handles": {}, "before": {}, "handed": {}, "laidOut": [], "dispatched": False, "results": {},
            "changes": {}, "others": {},
            "edges": set(), "previous": 0, "inTop": False})

    def _block(self, address: int) -> None:
        # The branches each call takes: pairs of blocks run one after the other, in the row routine or in its call
        # of AddRowTop. A nested call keeps its own.
        if not self.frames:
            return
        frame = self.frames[-1]
        if address >= ADD_ROW_TOP and not frame["inTop"]:
            return
        frame["edges"].add(frame["previous"] << 32 | address)
        frame["previous"] = address

    def _top(self, emu) -> None:
        if self.frames:
            self.frames[-1]["inTop"] = True

    def _topped(self, emu) -> None:
        if self.frames:
            self.frames[-1]["inTop"] = False

    def _see(self, emu, frame: dict, handle: int) -> Optional[int]:
        data = _block(emu, handle)
        if data is None:
            return None
        gid = _id(data)
        frame["handles"].setdefault(gid, handle)
        frame["before"].setdefault(gid, _b64(data))
        return gid

    def _locked(self, emu) -> None:
        if self.frames:
            frame = self.frames[-1]
            frame["group"] = self._see(emu, frame, frame["handle"])

    def _looked_up(self, emu) -> None:
        if not self.frames:
            return
        esp = emu.reg("esp")
        if emu.reg("eax") == 0 and emu.u32(esp + 4) == GROUP_KIND:
            self._see(emu, self.frames[-1], emu.u32(emu.u32(esp + 12)))

    def _child(self, emu) -> int:
        return emu.u32(emu.reg("ebp") - 0x80)

    def _dispatch(self, emu) -> None:
        if self.frames:
            frame = self.frames[-1]
            data = _block(emu, self._child(emu))
            frame["handed"][_id(data)] = _b64(data)
            frame["dispatched"] = True
            # The other blocks, to see what the layout below changes in them: a column's layout can change its
            # parent's entry, say.
            frame["others"] = {gid: _block(emu, h) for gid, h in frame["handles"].items() if gid != _id(data)}

    def _dispatched(self, emu) -> None:
        if self.frames:
            frame = self.frames[-1]
            gid = _id(_block(emu, self._child(emu)))
            frame["results"][gid] = _signed(emu.reg("eax"))
            changes = {}
            for other, old in frame["others"].items():
                new = _block(emu, frame["handles"][other])
                if old is not None and new is not None and new != old:
                    changes[other] = _changes(old, new)
            if changes:
                frame["changes"][gid] = changes

    def _laid_out(self, emu) -> None:
        if self.frames:
            frame = self.frames[-1]
            data = _block(emu, self._child(emu))
            frame["laidOut"].append({"id": _id(data), "dispatched": frame["dispatched"], "block": _b64(data)})
            frame["dispatched"] = False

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
            "group": frame.get("group"), "first": frame["first"], "last": frame["last"], "arg6": frame["arg6"],
            "arg7": frame["arg7"], "progress": 1 if frame["progress"] else 0, "subtreeGap": frame["subtreeGap"],
            "relaying": frame["relaying"], "errorBefore": frame["error"],
            "error": _signed(emu.u32(frame["errorAt"])) if frame["errorAt"] else 0,
            "result": _signed(emu.reg("eax")), "before": frame["before"], "handed": frame["handed"],
            "laidOut": frame["laidOut"], "results": frame["results"], "changes": frame["changes"], "after": after,
            "_edges": frame["edges"]})


def _record(args) -> List[dict]:
    """The calls a list of charts makes, each with the branches it took. With `seen`, only the calls that take a
    branch no call before them took."""
    files, seen, recorder_type = args
    import importlib

    from .app import OrgChart

    module, name = recorder_type.rsplit(".", 1)
    make = getattr(importlib.import_module(module), name)
    app = OrgChart()
    seen = set(seen) if seen is not None else None
    cases: List[dict] = []
    for path in files:
        recorder = make()
        with open(path, "rb") as f:
            data = f.read()
        try:
            app.open(data, probes=[recorder])
        except Exception as e:  # a chart the program refuses still leaves the calls it made
            print(path, type(e).__name__, e, file=sys.stderr)
        for case in recorder.cases:
            edges = case["_edges"]
            if seen is not None:
                if edges <= seen:
                    continue
                seen |= edges
            case["_edges"] = sorted(edges)
            case["_chart"] = os.path.basename(path)
            cases.append(case)
    return cases


def _record_counted(args) -> tuple:
    return _record(args), len(args[0])


def _parallel_with(recorder_type: type, files: List[str], seen: Optional[Set[int]], jobs: int) -> List[dict]:
    """The calls a recorder (RowRecorder, or another with the same `cases`) records from the charts, shared out
    among `jobs` processes."""
    # A hundred pieces, so the run can say how far it has got (to stderr, every 5%).
    size = max(1, -(-len(files) // 100))
    chunks = [files[i:i + size] for i in range(0, len(files), size)]
    name = f"{recorder_type.__module__}.{recorder_type.__qualname__}"
    parts, done, reported = [], 0, 0
    with multiprocessing.get_context("spawn").Pool(jobs) as pool:
        for part, count in pool.imap_unordered(_record_counted, [(c, None if seen is None else sorted(seen), name)
                                                                  for c in chunks]):
            parts.append(part)
            done += count
            if done * 20 // len(files) > reported or done == len(files):
                reported = done * 20 // len(files)
                print(f"{done}/{len(files)} charts ({100 * done // len(files)}%)", file=sys.stderr, flush=True)
    # In the files' order again, so the choice doesn't depend on how they were shared out.
    order = {os.path.basename(f): i for i, f in enumerate(files)}
    return sorted((c for part in parts for c in part), key=lambda c: order.get(c["_chart"], 0))


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.rows")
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

    for case in _parallel_with(RowRecorder, a.charts, None, a.jobs):
        keep(case, False)
    kept = len(cases)
    if more:
        for case in _parallel_with(RowRecorder, more, edges, a.jobs):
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
