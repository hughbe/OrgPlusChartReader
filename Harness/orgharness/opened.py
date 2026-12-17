"""The group blocks as the program's open builds them, for the C# group builder's tests.

    python -m orgharness.opened OUT.json.gz CHART.opx ... [--jobs N]

When the program opens a chart, the groups reader (0x48DE5F) and the open's later steps build a block for each group
(class 0x65) and the table of levels (class 100, id 0x68), and the open then sizes the boxes (0x43F494) and
lays the chart out (0x4375BE). Each case is one chart: its path relative to the repository, every group block as it
was when the first sizing started ("groups", base64 keyed by group id), the table of levels then ("levels"), each
box's text objects (class 0x66, "texts", keyed by box id, as the box text reader 0x48F171 left them), the
document's fields (object 100, 0x67, "fields", from 0x493749) and the title's texts (object 100, 0x66, "title"). The blocks are read from the emulator's table of moveable blocks, so
every group is there whether or not the sizing reads it.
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
from typing import List, Optional

from . import REPO_DIR
from .measures import TEXTS_KIND
from .sizing import LOOKUP, LOOKUP_RET, SIZE

GROUP_CLASS, LEVELS_CLASS, LEVELS_ID, FIELDS_ID, TITLE_ID = 0x65, 100, 0x68, 0x67, 0x66


class OpenedRecorder:
    """A probe (orgharness.app.OrgChart.open) that keeps every group block and the table of levels as they are when
    the first sizing starts."""

    def __init__(self):
        self.groups: Optional[dict] = None
        self.levels: Optional[str] = None
        self.texts: Optional[dict] = None
        self.fields: Optional[str] = None
        self.title: Optional[str] = None
        self.duplicates = False
        self.lookups: list = []
        self.current: dict = {}

    def start(self, emu) -> None:
        if not getattr(emu, "opened_hook", False):
            emu.opened_hook = True
            emu.watch(SIZE, lambda e: e.opened_recorder and e.opened_recorder._grab(e))
            emu.watch(LOOKUP, lambda e: e.opened_recorder and e.opened_recorder._lookup(e))
            emu.watch(LOOKUP_RET, lambda e: e.opened_recorder and e.opened_recorder._looked_up(e))
        emu.opened_recorder = self

    def _lookup(self, emu) -> None:
        esp = emu.reg("esp")
        self.lookups.append((emu.u32(esp + 8), emu.u32(esp + 12), emu.u32(esp + 16)))

    def _looked_up(self, emu) -> None:
        """Keeps the handle the store last gave for each group: where the store keeps a copy of a block it is changing
        (0x47557C), that is the group's own block."""
        if not self.lookups:
            return
        kind, ident, out = self.lookups.pop()
        if emu.reg("eax") == 0 and kind in (GROUP_CLASS, TEXTS_KIND) and self.groups is None:
            self.current[kind, ident & 0xFFFF] = emu.u32(out)

    def stop(self, emu) -> None:
        emu.opened_recorder = None

    def _grab(self, emu) -> None:
        if self.groups is not None:
            return
        from windowsharness import winapi

        found = {GROUP_CLASS: {}, TEXTS_KIND: {}}
        handles = {}
        for handle, (ptr, size, _, _) in winapi._live_handles(emu):
            if not ptr or size < 0x10:
                continue
            ident, kind = struct.unpack("<HH", emu.uc.read_bytes(ptr, 4))
            data = base64.b64encode(bytes(emu.uc.read_bytes(ptr, size))).decode()
            if kind == LEVELS_CLASS and ident == FIELDS_ID:
                self.fields = data
            elif kind == LEVELS_CLASS and ident == TITLE_ID:
                self.title = data
            elif (kind == GROUP_CLASS and size >= 0xC8) or (kind == TEXTS_KIND and size >= 0xAC):
                blocks = found[kind]
                if ident in blocks:
                    # The store keeps a copy of a block it is changing (0x47557C): the block is the one the store
                    # last gave for its id.
                    if self.current.get((kind, ident)) == handle:
                        blocks[ident] = data
                    elif self.current.get((kind, ident)) != handles[kind, ident]:
                        self.duplicates = True
                    continue
                handles[kind, ident] = handle
                blocks[ident] = data
            elif kind == LEVELS_CLASS and ident == LEVELS_ID:
                self.levels = data
        self.groups, self.texts = found[GROUP_CLASS], found[TEXTS_KIND]


def _record(path: str) -> Optional[dict]:
    from .app import OrgChart

    app = _record.app = getattr(_record, "app", None) or OrgChart()
    recorder = OpenedRecorder()
    with open(path, "rb") as f:
        data = f.read()
    try:
        verdict = app.open(data, probes=[recorder])
    except Exception as e:
        print(path, type(e).__name__, e, file=sys.stderr)
        return None
    if recorder.groups is None or recorder.duplicates:
        return None
    return {"chart": os.path.relpath(os.path.abspath(path), REPO_DIR), "accepted": bool(verdict.accepted),
            "groups": recorder.groups, "levels": recorder.levels, "texts": recorder.texts, "fields": recorder.fields,
            "title": recorder.title}


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.opened")
    p.add_argument("out")
    p.add_argument("charts", nargs="+", help="charts, or @FILE for a file listing them")
    p.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 2) - 1))
    a = p.parse_args(argv)
    charts: List[str] = []
    for m in a.charts:
        if m.startswith("@"):
            with open(m[1:]) as f:
                charts += [line.strip() for line in f if line.strip()]
        else:
            charts.append(m)
    cases, reported = [], 0
    with multiprocessing.get_context("spawn").Pool(a.jobs) as pool:
        for done, case in enumerate(pool.imap(_record, charts, chunksize=4), 1):
            if case is not None:
                cases.append(case)
            if done * 20 // len(charts) > reported:
                reported = done * 20 // len(charts)
                print(f"{done}/{len(charts)} charts ({100 * done // len(charts)}%)", file=sys.stderr, flush=True)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    print(f"{len(cases)} charts, {sum(len(c['groups']) for c in cases)} groups")
    return 0


if __name__ == "__main__":
    sys.exit(main())
