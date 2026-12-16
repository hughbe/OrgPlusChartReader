"""Cases of the program's contour routines, for the C# contour's tests.

    python -m orgharness.contours OUT.json [CHART.opx ...] [--random N] [--seed S] [--per-op K]

A contour is a subtree's outline: a left and a right side of steps, each a height and how far the subtree reaches
on that side (docs/rendering/contours.md). Every case is one call of one of the program's contour routines, its
inputs and what it left: recorded from the calls the program makes while it lays out the charts given, and from
calls made directly on random contours. Each side is kept as it lies in memory, a header (the total height, the
last step in use) and depth + 7 steps, flattened to integers.
"""

from __future__ import annotations

import argparse
import json
import random
import struct
import sys
from typing import Dict, List, Optional

from windowsharness import cfg

CLEARANCE = 0x4358DA     # (row, rowDepth, next, nextDepth, offset) -> the least offset that clears the row
MERGE = 0x435A1E         # (row, rowDepth, next, nextDepth, offset): next joins the row at offset
START = 0x4367DB         # (row, rowDepth, first, firstDepth, firstGroup, offset): the row starts with first
CLEAR = 0x436768         # (contour, depth)
INSERT_STEP = 0x435F7C   # (left, right, room): room for a new first step
DROP_FIRST = 0x436D8E    # (group): the first step goes
OUTLINE = 0x436BF7       # (group, contour): the group's rectangle from its contour

GROUP_LINE_Y, GROUP_RECT, GROUP_DEPTH, GROUP_CONTOUR = 0x18, 0x1C, 0x94, 0xA4


def slots(depth: int) -> int:
    """Integers in one side: the header and depth + 7 steps, two each."""
    return 2 * (depth + 8)


def _read(emu, address: int, depth: int) -> List[int]:
    n = 2 * slots(depth)
    return list(struct.unpack(f"<{n}i", emu.read(address, 4 * n)))


def _write(emu, address: int, values: List[int]) -> None:
    emu.write(address, struct.pack(f"<{len(values)}i", *values))


def _ret(address: int) -> int:
    fn = cfg.function(address)
    rets = [fn.last[b] for b, s in fn.blocks.items() if cfg.EXIT in s]
    assert len(rets) == 1, hex(address)
    return rets[0]


class ContourRecorder:
    """A probe (orgharness.app.OrgChart.open) that records each call of the contour routines."""

    def __init__(self, limit: int = 1 << 30):
        self.cases: List[dict] = []
        self.pending: Dict[int, List[dict]] = {}
        self.limit = limit

    def start(self, emu) -> None:
        # Unicorn keeps hooks for the emulator's life, so they are added once and find the current recorder.
        if not getattr(emu, "contour_hooks", False):
            emu.contour_hooks = True
            for address in (CLEARANCE, MERGE, START, CLEAR, INSERT_STEP, DROP_FIRST, OUTLINE):
                emu.watch(address, lambda e, a=address: e.contour_recorder and e.contour_recorder._enter(e, a))
                emu.watch(_ret(address), lambda e, a=address: e.contour_recorder and e.contour_recorder._leave(e, a))
        emu.contour_recorder = self

    def stop(self, emu) -> None:
        emu.contour_recorder = None

    def _enter(self, emu, address: int) -> None:
        if self is not emu.contour_recorder:
            return
        esp = emu.reg("esp")
        args = [emu.u32(esp + 4 + 4 * i) for i in range(6)]
        self.pending.setdefault(address, []).append(_snapshot(emu, address, args))

    def _leave(self, emu, address: int) -> None:
        if self is not emu.contour_recorder or not self.pending.get(address):
            return
        case = self.pending[address].pop()
        if len(self.cases) < self.limit:
            self.cases.append(_finish(emu, address, case, emu.reg("eax")))


def _signed(v: int) -> int:
    return v - (1 << 32) if v & 0x80000000 else v


def _snapshot(emu, address: int, args: List[int]) -> dict:
    a = [_signed(v) for v in args]
    if address in (CLEARANCE, MERGE, START):
        row, row_depth, nxt, next_depth = args[0], a[1], args[2], a[3]
        offset = a[5] if address == START else a[4]
        return {"op": {CLEARANCE: "clearance", MERGE: "merge", START: "start"}[address], "depth": row_depth,
                "nextDepth": next_depth, "offset": offset, "row": _read(emu, row, row_depth),
                "next": _read(emu, nxt, next_depth), "_at": row}
    if address == CLEAR:
        return {"op": "clear", "depth": a[1], "row": _read(emu, args[0], a[1]), "_at": args[0]}
    if address == INSERT_STEP:
        depth = (args[1] - args[0] - 0x40) // 8
        return {"op": "insertStep", "depth": depth, "room": a[2], "row": _read(emu, args[0], depth),
                "_at": args[0]}
    group = args[0]
    depth = _signed(emu.u32(group + GROUP_DEPTH))
    contour = args[1] if address == OUTLINE else group + emu.u32(group + GROUP_CONTOUR)
    case = {"op": "outline" if address == OUTLINE else "dropFirst", "depth": depth,
            "row": _read(emu, contour, depth), "_at": contour}
    if address == OUTLINE:
        case["lineY"] = _signed(emu.u32(group + GROUP_LINE_Y))
        case["_group"] = group
    return case


def _finish(emu, address: int, case: dict, eax: int) -> dict:
    at = case.pop("_at")
    group = case.pop("_group", None)
    if address == CLEARANCE:
        case["result"] = _signed(eax)
    elif address == OUTLINE:
        case["result"] = list(struct.unpack("<4i", emu.read(group + GROUP_RECT, 16)))
    else:
        case["after"] = _read(emu, at, case["depth"])
    return case


def random_contour(rng: random.Random, depth: int) -> List[int]:
    """A contour as the program keeps one: on each side, steps 0 to last hold heights and reaches, the rest no
    height, and the header holds the total height and the last step."""
    values = []
    height = 0
    last = rng.randint(0, depth + 6)
    for side in range(2):
        side_last = last if side == 0 or rng.random() < 0.5 else rng.randint(0, depth + 6)
        steps = []
        for i in range(depth + 7):
            if i <= side_last:
                h = rng.choice([0, 1, 2, 4, 8, 16, 22, 36, 40, 54, 76, 100, 150]) if rng.random() < 0.8 else rng.randint(0, 400)
                r = rng.choice([0, 1, 23, 46, 91, 92, 184, 300]) if rng.random() < 0.6 else rng.randint(-200, 3000)
                steps += [h, r]
            else:
                # Past the last step the heights are zero, but a reach can remain (a row's start leaves one).
                steps += [0, 0 if rng.random() < 0.6 else rng.randint(-1500, 1500)]
        total = sum(steps[0::2]) if side == 0 else (height if rng.random() < 0.7 else sum(steps[0::2]))
        if side == 0:
            height = total
        values += [total, side_last] + steps
    return values


def random_cases(emu, rng: random.Random, per_op: int) -> List[dict]:
    """Calls each routine directly on random contours."""
    cases = []
    group = emu.alloc(0x400)
    for _ in range(per_op):
        d1, d2 = rng.randint(0, 6), rng.randint(0, 6)
        offset = rng.choice([0, 23, -23, 46, 92, -92]) if rng.random() < 0.5 else rng.randint(-1500, 1500)
        row, nxt = random_contour(rng, d1), random_contour(rng, d2)
        a, b = emu.alloc(4 * len(row)), emu.alloc(4 * len(nxt))
        for op, address in (("clearance", CLEARANCE), ("merge", MERGE), ("start", START)):
            _write(emu, a, row)
            _write(emu, b, nxt)
            args = (a, d1, b, d2, group, offset & 0xFFFFFFFF) if op == "start" else (a, d1, b, d2, offset & 0xFFFFFFFF)
            eax = emu.call(address, *args)
            case = {"op": op, "depth": d1, "nextDepth": d2, "offset": offset, "row": row, "next": nxt}
            if op == "clearance":
                case["result"] = _signed(eax)
            else:
                case["after"] = _read(emu, a, d1)
            cases.append(case)
        _write(emu, a, row)
        emu.call(CLEAR, a, d1)
        cases.append({"op": "clear", "depth": d1, "row": row, "after": _read(emu, a, d1)})
        _write(emu, a, row)
        emu.call(INSERT_STEP, a, a + 0x40 + 8 * d1, d1 + 6)
        cases.append({"op": "insertStep", "depth": d1, "room": d1 + 6, "row": row, "after": _read(emu, a, d1)})
        line_y = rng.choice([0, 22, 44, 100]) if rng.random() < 0.7 else rng.randint(-200, 400)
        _write(emu, group, [0] * 64)
        _write(emu, group + GROUP_DEPTH, [d1])
        _write(emu, group + GROUP_LINE_Y, [line_y])
        _write(emu, a, row)
        emu.call(OUTLINE, group, a)
        cases.append({"op": "outline", "depth": d1, "lineY": line_y, "row": row,
                      "result": list(struct.unpack("<4i", emu.read(group + GROUP_RECT, 16)))})
        _write(emu, group + GROUP_CONTOUR, [a - group])
        _write(emu, a, row)
        emu.call(DROP_FIRST, group)
        cases.append({"op": "dropFirst", "depth": d1, "row": row, "after": _read(emu, a, d1)})
        emu.free(b)
        emu.free(a)
    return cases


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.contours")
    p.add_argument("out")
    p.add_argument("charts", nargs="*")
    p.add_argument("--random", type=int, default=0, help="random calls of each routine")
    p.add_argument("--seed", type=int, default=1)
    p.add_argument("--per-chart", type=int, default=1 << 30, help="cases kept from each chart, at most")
    a = p.parse_args(argv)
    from .app import OrgChart

    app = OrgChart()
    cases: List[dict] = []
    seen = set()
    for path in a.charts:
        recorder = ContourRecorder(a.per_chart)
        with open(path, "rb") as f:
            app.open(f.read(), probes=[recorder])
        for case in recorder.cases:
            key = json.dumps(case, sort_keys=True)
            if key not in seen:
                seen.add(key)
                cases.append(case)
    if a.random:
        app.emu.restore(app.booted)
        cases += random_cases(app.emu, random.Random(a.seed), a.random)
    with open(a.out, "w") as f:
        json.dump(cases, f, separators=(",", ":"))
    counts: Dict[str, int] = {}
    for c in cases:
        counts[c["op"]] = counts.get(c["op"], 0) + 1
    print(len(cases), "cases:", ", ".join(f"{k} {v}" for k, v in sorted(counts.items())))
    return 0


if __name__ == "__main__":
    sys.exit(main())
