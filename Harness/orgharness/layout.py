"""The program's layout code: which of it runs, what it computes, and its decompiled source.

    python -m orgharness.layout functions                  # the layout routines and their sizes
    python -m orgharness.layout coverage OUT.json FILE...  # which blocks of them each chart runs
    python -m orgharness.layout report COVERAGE.json...    # blocks run, and the branch sides never taken
    python -m orgharness.layout state FILE                 # each group as the row and column routines leave it
    python -m orgharness.layout decompile OUTDIR [--roots ADDR...]  # C for each routine, by Ghidra (brew install ghidra)

The layout routines are those reached by direct calls from the group layout (0x421A80), the row routine
(0x421E72) and the column routine (0x41D011), less the box measure and the name formatter, which size boxes
(docs/reverse-engineering/program.md#sizing-and-layout). Coverage says which of their branches our charts
exercise, so a chart can be built for each side not yet taken. The state is the group block each routine
returns: a port of the routines must leave the same values, group by group.
"""

from __future__ import annotations

import argparse
import json
import multiprocessing
import os
import shutil
import struct
import subprocess
import sys
import tempfile
from typing import Dict, List, Tuple

import capstone
from windowsharness import binary, cfg, disasm

ROOTS = (0x421A80, 0x421E72, 0x41D011)
SIZING = frozenset({0x43F494, 0x440DAD, 0x444E40})  # the sizing driver, the box measure, the name formatter

# Each routine that lays out a group: the instruction after it locks the group's block, and its ret.
STATE_POINTS = {
    "row": (0x421F7C, 0x425F81),
    "column": (0x41D053, 0x4216EB),
}
GROUP_COUNT = 0x8C  # boxes in the group
GROUP_ENTRIES = 0xC4  # each box entry's offset from the block


def functions(roots=ROOTS, skip=SIZING) -> Dict[int, "cfg.Function"]:
    """The layout routines by address: those reached by direct calls from `roots`, less `skip`."""
    names = disasm.names()
    _, base, img, *_ = disasm._image()
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_32)
    seen: Dict[int, cfg.Function] = {}
    work = list(roots)
    while work:
        a = work.pop()
        if a in seen or a in names and a not in roots or a in skip or a >= 0x500000:  # 0x500000 up: the C library
            continue
        try:
            fn = cfg.function(a)
        except Exception:
            continue
        seen[a] = fn
        for x in fn.block_of:
            insn = next(md.disasm(img[x - base:x - base + 16], x, 1))
            if insn.mnemonic == "call" and insn.op_str.startswith("0x"):
                work.append(int(insn.op_str, 16))
    return seen


class LayoutState:
    """A probe (orgharness.app.OrgChart.open) that keeps each group block as the row and column routines return
    it: the block's first 256 bytes and each box entry's first 320, as 32-bit integers."""

    def __init__(self):
        self.stack: List[Tuple[str, int]] = []
        self.groups: List[Tuple[str, List[int], List[List[int]]]] = []

    def start(self, emu) -> None:
        # Unicorn keeps hooks for the life of the emulator, so they are added once and find the current probe.
        if getattr(emu, "layout_state", None) is None:
            for name, (locked, ret) in STATE_POINTS.items():
                emu.watch(locked, lambda e, n=name: e.layout_state._locked(e, n))
                emu.watch(ret, lambda e, n=name: e.layout_state._returned(e, n))
        emu.layout_state = self

    def stop(self, emu) -> None:
        emu.layout_state = _Idle()

    def _locked(self, emu, name: str) -> None:
        self.stack.append((name, emu.reg("eax")))

    def _returned(self, emu, name: str) -> None:
        while self.stack and self.stack[-1][0] != name:
            self.stack.pop()
        if not self.stack:
            return
        _, block = self.stack.pop()
        head = list(struct.unpack("<64i", emu.read(block, 256)))
        boxes = []
        for i in range(max(0, min(head[GROUP_COUNT // 4], 256))):
            entry = block + emu.u32(block + GROUP_ENTRIES + 4 * i)
            boxes.append(list(struct.unpack("<80i", emu.read(entry, 320))))
        self.groups.append((name, head, boxes))


class _Idle:
    def _locked(self, emu, name):
        pass

    def _returned(self, emu, name):
        pass


def _cover(args) -> Dict[str, List[int]]:
    from windowsharness.coverage import BranchCoverage
    from .app import OrgChart

    files, = args
    fns = functions()
    lo, hi = min(fns), max(f.end for f in fns.values())
    app = OrgChart()
    per = {}
    for path in files:
        cov = BranchCoverage(app.emu, lo, hi)
        with open(path, "rb") as f:
            app.open(f.read())
        cov.stop()
        per[path] = sorted(a for a in cov.blocks if any(fn.start <= a < fn.end for fn in fns.values()))
    return per


def coverage(files: List[str], jobs: int = 0) -> Dict[str, List[int]]:
    """The layout blocks each file runs as the program opens it."""
    jobs = jobs or max(1, (os.cpu_count() or 2) - 1)
    chunks = [files[i::jobs] for i in range(jobs)]
    per: Dict[str, List[int]] = {}
    with multiprocessing.get_context("spawn").Pool(jobs) as pool:
        for part in pool.map(_cover, [(c,) for c in chunks if c]):
            per.update(part)
    return per


def report(per: Dict[str, List[int]]) -> str:
    fns = functions()
    run = set()
    for blocks in per.values():
        run.update(blocks)
    lines, total, hit, sides = [], 0, 0, 0
    rows = []
    for a, fn in sorted(fns.items()):
        n = len(fn.blocks)
        h = sum(1 for b in fn.blocks if b in run)
        untaken = [(b, s) for b in fn.blocks if b in run for s in fn.blocks[b] if s != cfg.EXIT and s not in run]
        total, hit, sides = total + n, hit + h, sides + len(untaken)
        rows.append((a, n, h, untaken))
    lines.append(f"{len(per)} charts: {hit} of {total} blocks run ({100 * hit / max(total, 1):.1f}%), "
                 f"{sides} branch sides never taken")
    for a, n, h, untaken in sorted(rows, key=lambda r: -len(r[3])):
        if untaken:
            lines.append(f"  {a:#x}: {h}/{n} blocks, untaken: " + ", ".join(f"{fns[a].last[b]:#x}->{s:#x}" for b, s in untaken))
    return "\n".join(lines)


def decompile(out_dir: str, project: str = os.path.join(tempfile.gettempdir(), "orgharness-ghidra"),
              roots=ROOTS) -> None:
    """Decompile the layout routines into OUT_DIR/<address>.c with Ghidra's headless analyser, applying
    ghidra/layout.h (the structures) and ghidra/names.txt (routine signatures and variable names). The analysed
    program is kept in PROJECT, so later runs skip the analysis; Ghidra refuses a project path with a folder whose
    name starts with a dot, so it is in the temporary folder."""
    ghidra = shutil.which("analyzeHeadless") or next(
        (os.path.join(root, "analyzeHeadless") for root, _, files in os.walk("/opt/homebrew/Cellar/ghidra")
         if "analyzeHeadless" in files), None)
    if ghidra is None:
        raise SystemExit("Ghidra's analyzeHeadless not found (brew install ghidra)")
    here = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "ghidra")
    project = os.path.abspath(project)
    fresh = not os.path.exists(os.path.join(project, "orgchart.gpr"))
    os.makedirs(project, exist_ok=True)
    with tempfile.TemporaryDirectory() as work:
        listing = os.path.join(work, "functions.txt")
        with open(listing, "w") as f:
            f.write("\n".join(f"{a:#x}" for a in sorted(functions(roots, SIZING if roots == ROOTS else ()))))
        source = ["-import", binary.path("ORGCHART.EXE")] if fresh else ["-process", "ORGCHART.EXE", "-noanalysis"]
        subprocess.run([ghidra, project, "orgchart", *source, "-scriptPath", here, "-postScript", "Decomp.java",
                        listing, os.path.abspath(out_dir), os.path.join(here, "layout.h"),
                        os.path.join(here, "names.txt")], check=True, stdout=subprocess.DEVNULL)


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.layout")
    sub = p.add_subparsers(dest="cmd", required=True)
    sub.add_parser("functions")
    c = sub.add_parser("coverage")
    c.add_argument("out")
    c.add_argument("files", nargs="+")
    c.add_argument("--jobs", type=int, default=0)
    r = sub.add_parser("report")
    r.add_argument("files", nargs="+")
    s = sub.add_parser("state")
    s.add_argument("file")
    d = sub.add_parser("decompile")
    d.add_argument("out_dir")
    d.add_argument("--roots", nargs="*", type=lambda v: int(v, 0), default=list(ROOTS),
                   help="decompile what these reach instead of the layout routines (the sizing driver 0x43F494, say)")
    a = p.parse_args(argv)
    if a.cmd == "functions":
        fns = functions()
        print(f"{len(fns)} routines, {sum(len(f.block_of) for f in fns.values())} instructions")
        for addr, fn in sorted(fns.items(), key=lambda kv: -len(kv[1].block_of)):
            print(f"  {addr:#x} {len(fn.block_of)}")
    elif a.cmd == "coverage":
        with open(a.out, "w") as f:
            json.dump(coverage(a.files, a.jobs), f)
    elif a.cmd == "report":
        per: Dict[str, List[int]] = {}
        for path in a.files:
            with open(path) as f:
                per.update(json.load(f))
        print(report(per))
    elif a.cmd == "state":
        from .app import OrgChart
        probe = LayoutState()
        with open(a.file, "rb") as f:
            print(OrgChart().open(f.read(), probes=[probe]))
        for name, head, boxes in probe.groups:
            print(f"{name} style {head[0x34 // 4]} boxes {head[GROUP_COUNT // 4]}: {head[:48]}")
            for b in boxes:
                print(f"    {b[:64]}")
    elif a.cmd == "decompile":
        decompile(a.out_dir, roots=tuple(a.roots))
    return 0


if __name__ == "__main__":
    sys.exit(main())
