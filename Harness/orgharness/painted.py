"""Charts printed with their groups' drawing changed at random, for the C# painters' tests.

    python -m orgharness.painted OUT.json.gz CHART ... [--variants N] [--seed S] [--jobs N] [--embed]

The program opens each chart, lays it out and prints it whole into a metafile (app.WHOLE_CHART). When the paint walk
(0x42BA58) first starts at the top group, before any group is drawn, the probe changes the fields of every group block
that only the line painter (CHFDrawPGLines, 0x4347A6) and the box painter (DrawPosition, 0x431EDC) read: the lines'
thickness, colour and shadow (+0xA8 to +0xC0), each segment's dotted, dashed, both-ways and arrowhead flags (0x400,
0x1000, 0x2000, 8 and 0x10), and each box's border (+0x70 to +0x78, +0x94, +0xB0), fill (+0xB4), shape (+0x120 and
+0x124) and shadow (+0x130 to +0x140). No file record sets the arrowhead flags, and only charts from another edition
give groups a line shadow, so this is how the tests reach those branches.

Each case is one chart and variant: its path relative to the repository ("chart"), the variant's seed ("seed"), the
emulated day, which a date code shows ("today"), with --embed the chart itself, base64 ("file"), where
the walk started the top group ("anchor"), every group block as the walk found it after the change ("painted", base64
keyed by group id) and the printed picture in orgharness.goldens' format ("picture"). A chart the program refuses, or
whose store holds two blocks for one group, is left out.
"""

from __future__ import annotations

import argparse
import base64
import gzip
import json
import multiprocessing
import os
import random
import struct
import sys
from typing import List, Optional

from . import REPO_DIR
from .opened import GROUP_CLASS, WALK

ENTRY_SIZE = 0x208


def _change(block: bytearray, rng: random.Random) -> None:
    """Changes a group block's drawing fields in place."""
    i = lambda at: struct.unpack_from("<i", block, at)[0]
    put = lambda at, v: struct.pack_into("<I", block, at, v & 0xFFFFFFFF)
    colour = lambda: rng.choice((0, 0xFFFFFF, rng.randrange(0x1000000)))
    count, lines, segments = i(0x8C), i(0x98), i(0xA0)
    if rng.random() < 0.6:
        put(0xA8, rng.choice((1, 1, 2, 3, 4, 6)))
        put(0xAC, colour())
        put(0xB0, rng.choice((0, 1, 2, 3, 4)))
        put(0xB4, colour())
        put(0xB8, colour())
        put(0xBC, rng.randint(-6, 6))
        put(0xC0, rng.randint(-6, 6))
    for k in range(lines):
        at = segments + 0x14 * k + 0x10
        flags = i(at)
        if rng.random() < 0.5:
            flags = (flags & ~0x341C) | rng.choice((0, 0, 8, 0x10, 0x18)) | rng.choice((0, 0, 0x400, 0x1000)) \
                | rng.choice((0, 0, 0x2000))
        put(at, flags)
    for k in range(count):
        e = i(0xC4 + 4 * k)
        if e <= 0 or e + ENTRY_SIZE > len(block) or rng.random() < 0.3:
            continue
        put(e + 0x70, rng.choice((1, 1, 2, 3, 5)))
        put(e + 0x74, rng.choice((0, 1, 2, 3)))
        put(e + 0x78, rng.choice((0, 0, 1, 2)))
        put(e + 0x94, rng.choice((1, 1, 2, 3)))
        put(e + 0xB0, colour())
        put(e + 0xB4, rng.choice((colour(), 0xFFFFFF, 0xFF000000 | 0xFFFFFF)))
        put(e + 0x120, rng.choice((0, 0, 1, 2)))
        struct.pack_into("<d", block, e + 0x124, rng.choice((0.05, 0.1, 0.2, 0.3, 0.4, 0.5)))
        put(e + 0x130, rng.choice((0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9)))
        put(e + 0x134, colour())
        put(e + 0x138, colour())
        put(e + 0x13C, rng.randint(-8, 8))
        put(e + 0x140, rng.randint(-8, 8))


class PaintedRecorder:
    """A probe (orgharness.app.OrgChart.open) that changes the groups' drawing as the print's first walk starts."""

    def __init__(self, seed: int):
        self.seed = seed
        self.painting = False
        self.anchor: Optional[list] = None
        self.painted: Optional[dict] = None
        self.duplicates = False
        self.today: Optional[str] = None

    def start(self, emu) -> None:
        if not getattr(emu, "painted_hook", False):
            emu.painted_hook = True
            emu.watch(WALK, lambda e: e.painted_recorder and e.painted_recorder._walk(e))
        emu.painted_recorder = self

    def phase(self, name: str) -> None:
        self.painting = name == "metafile"

    def stop(self, emu) -> None:
        import datetime

        from windowsharness.winapi import now_filetime

        self.today = (datetime.datetime(1601, 1, 1) + datetime.timedelta(microseconds=now_filetime(emu) // 10)).date().isoformat()
        emu.painted_recorder = None

    def _walk(self, emu) -> None:
        if not self.painting or self.anchor is not None:
            return
        from windowsharness import winapi

        esp = emu.reg("esp")
        x, y, px, py = (struct.unpack("<i", emu.uc.read_bytes(esp + 4 + 4 * k, 4))[0] for k in (4, 5, 6, 7))
        if px or py:
            return
        self.anchor = [x, y]
        blocks = {}
        for _, (ptr, size, _, _) in winapi._live_handles(emu):
            if not ptr or size < 0xC8:
                continue
            ident, kind = struct.unpack("<HH", emu.uc.read_bytes(ptr, 4))
            if kind != GROUP_CLASS:
                continue
            if ident in blocks:
                self.duplicates = True
                continue
            block = bytearray(emu.uc.read_bytes(ptr, size))
            _change(block, random.Random(self.seed * 100003 + ident))
            emu.uc.mem_write(ptr, bytes(block))
            blocks[ident] = base64.b64encode(bytes(block)).decode()
        self.painted = blocks


def _record(job) -> Optional[dict]:
    from .app import WHOLE_CHART, OrgChart
    from .goldens import picture

    path, seed, embed = job
    app = _record.app = getattr(_record, "app", None) or OrgChart()
    recorder = PaintedRecorder(seed)
    with open(path, "rb") as f:
        data = f.read()
    try:
        verdict = app.open(data, probes=[recorder], metafile=True, area=WHOLE_CHART)
    except Exception as e:
        print(path, type(e).__name__, e, file=sys.stderr)
        return None
    if not verdict.accepted or recorder.painted is None or recorder.duplicates:
        return None
    case = {"chart": os.path.relpath(os.path.abspath(path), REPO_DIR), "seed": seed, "today": recorder.today,
            "anchor": recorder.anchor, "painted": recorder.painted, "picture": picture(verdict)}
    if embed:
        case["chart"] = "fuzz/" + os.path.basename(path)
        case["file"] = base64.b64encode(data).decode()
    return case


def main(argv=None) -> int:
    argv = sys.argv[1:] if argv is None else argv
    p = argparse.ArgumentParser(prog="python -m orgharness.painted")
    p.add_argument("out")
    p.add_argument("charts", nargs="+", help="charts, or @FILE for a file listing them")
    p.add_argument("--variants", type=int, default=1, help="how many changed copies of each chart to print")
    p.add_argument("--seed", type=int, default=1)
    p.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 2) - 1))
    p.add_argument("--embed", action="store_true", help="keep each chart in its case, for charts outside the repository")
    a = p.parse_args(argv)
    charts: List[str] = []
    for m in a.charts:
        if m.startswith("@"):
            with open(m[1:]) as f:
                charts += [line.strip() for line in f if line.strip()]
        else:
            charts.append(m)
    jobs = [(c, a.seed * 1000 + v, a.embed) for c in charts for v in range(a.variants)]
    cases, reported = [], 0
    with multiprocessing.get_context("spawn").Pool(a.jobs) as pool:
        for done, case in enumerate(pool.imap(_record, jobs, chunksize=4), 1):
            if case is not None:
                cases.append(case)
            if done * 20 // len(jobs) > reported:
                reported = done * 20 // len(jobs)
                print(f"{done}/{len(jobs)} charts ({100 * done // len(jobs)}%)", file=sys.stderr, flush=True)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    print(f"{len(cases)} of {len(jobs)} charts recorded")
    return 0


if __name__ == "__main__":
    sys.exit(main())
