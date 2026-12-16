"""The program's compiled box templates, for the C# template compiler's tests.

    python -m orgharness.templates OUT.json.gz CHART.opx|@LIST ... [--more CHART.opx ... | @LIST] [--jobs N]
    python -m orgharness.templates fuzz DIR [--count N] [--seed S]   # charts of random templates to record

When the program opens a chart it compiles each box template (record 0x0023) in section 0x400A (0x48D15F) with
0x49424E, into a document object of class 0x67 (docs/format/records/0x0023-box-template.md). When the template places
a picture field, 0x42B674 also makes a copy of class 0x68 without the picture fields, through 0x42AA07. Each case is
one template: its length and record, with the bytes the record buffer holds after it ("length", "record"), each
field's internal type in the document's field definitions (object 100, 0x67; -1 for none: "kinds"), and the compiled
block of class 0x67 ("compiled") and of 0x68 ("picture", or null). When the template places a field numbered 31 or
more, past the definitions' slots, the definitions' block too ("definitions"): the program reads on into it to decide
whether such a field is a picture.

`fuzz` writes charts to record: Samples/Lots.opx with its templates' programs and insets replaced by random ones,
three more random templates, and some of its fields made pictures (record 0x0012, kind 4).
"""

from __future__ import annotations

import argparse
import gzip
import json
import os
import random
import struct
import sys
from typing import List, Optional, Set

from . import REPO_DIR, mutate, opx
from .rows import _b64, _block, _parallel_with

COMPILE_CALL = 0x48D1C3    # the call of the compiler (0x49424E) for one record: (document, length)
RECORD = 0x531874          # the record's payload, which the compiler reads
COMPILED = 0x494A73        # the compiler's call of 0x42B674: (document handle, template, field definitions, id)
PICTURE_DONE = 0x42B714    # where 0x42B674's call of 0x42AA07 returns: (document handle, 0x68, the copy)
# The compiler and the routines it calls, whose branches choose the cases.
RANGES = ((0x49424E, 0x494A9F), (0x42A3A3, 0x42B30B), (0x42B30C, 0x42B673))


def _kinds(block: Optional[bytes]) -> List[int]:
    """Each field's internal type in a collection of field objects (its slot offsets at +0x30, -1 for none, from
    +0xAC)."""
    if block is None:
        return []
    kinds = []
    for i in range(31):
        offset = struct.unpack_from("<i", block, 0x30 + 4 * i)[0]
        kinds.append(-1 if offset < 0 else struct.unpack_from("<i", block, 0xAC + offset)[0])
    return kinds


class TemplateRecorder:
    """A probe (orgharness.app.OrgChart.open) that records each template the program compiles."""

    def __init__(self):
        self.cases: List[dict] = []
        self.frame: Optional[dict] = None

    def start(self, emu) -> None:
        if not getattr(emu, "template_hooks", False):
            emu.template_hooks = True
            for address, name in ((COMPILE_CALL, "_compile"), (COMPILED, "_compiled"), (PICTURE_DONE, "_picture")):
                emu.watch(address, lambda e, n=name: e.template_recorder and getattr(e.template_recorder, n)(e))
            from unicorn import UC_HOOK_BLOCK

            def block(uc, address, size, _, e=emu):
                if e.template_recorder:
                    e.template_recorder._block(address)

            for begin, end in RANGES:
                emu.uc.hook_add(UC_HOOK_BLOCK, block, begin=begin, end=end)
        emu.template_recorder = self

    def stop(self, emu) -> None:
        self._finish()
        emu.template_recorder = None

    def _finish(self) -> None:
        if self.frame and "compiled" in self.frame["case"]:
            self.frame["case"]["_edges"] = self.frame["edges"]
            self.cases.append(self.frame["case"])
        self.frame = None

    def _compile(self, emu) -> None:
        self._finish()
        esp = emu.reg("esp")
        length = emu.u32(esp + 4)
        data = emu.u32(RECORD)
        self.frame = {"case": {"length": length, "record": _b64(bytes(emu.read(data, 11 + length)))},
                      "edges": set(), "previous": 0}

    def _block(self, address: int) -> None:
        frame = self.frame
        if frame:
            frame["edges"].add(frame["previous"] << 32 | address)
            frame["previous"] = address

    def _compiled(self, emu) -> None:
        if not self.frame:
            return
        esp = emu.reg("esp")
        case = self.frame["case"]
        compiled = _block(emu, emu.u32(esp + 4))
        definitions = _block(emu, emu.u32(esp + 8))
        case["compiled"] = _b64(compiled)
        case["kinds"] = _kinds(definitions)
        case["picture"] = None
        count, at = struct.unpack_from("<i", compiled, 0x2C)[0], struct.unpack_from("<i", compiled, 0x34)[0]
        texts = [struct.unpack_from("<i", compiled, at + 0x14 * k + 12)[0] for k in range(count)]
        if definitions and any(t >= 31 for t in texts):
            case["definitions"] = _b64(definitions)

    def _picture(self, emu) -> None:
        if self.frame and "compiled" in self.frame["case"]:
            self.frame["case"]["picture"] = _b64(_block(emu, emu.u32(emu.reg("esp") + 8)))


def _program(rng: random.Random) -> bytes:
    """A random template program: mostly fields and line ends, with lines, markers, hidden fields, ignored and
    unknown opcodes, odd operands, sometimes more than 30 fields or lines, and sometimes no end."""
    out = bytearray()
    size = rng.choice((0, 1, 2, 4, 8, 12, 20, 30, 45, 70))
    for _ in range(size):
        roll = rng.random()
        if roll < 0.38:
            out += bytes((1, rng.choice((0, 1, 2, 3, 0, 1, 4, 5, 0xFF, 0xFF, rng.randrange(256)))))
        elif roll < 0.6:
            out.append(6)
        elif roll < 0.68:
            out += bytes((2, rng.choice((0, 1, 0, 1, 2, 0xFF))))
        elif roll < 0.76:
            out += bytes((3, rng.choice((0, 1, 0, 1, 2, 0xFF))))
        elif roll < 0.81:
            out.append(4)
        elif roll < 0.86:
            out.append(5)
        elif roll < 0.93:
            out.append(9)
        elif roll < 0.97:
            out.append(rng.choice((7, 8)))
        else:
            out.append(rng.choice((0, 0x0A, 0x20, 0xFF)))
    if rng.random() < 0.9:
        out.append(0)
    return bytes(out)


def _insets(rng: random.Random) -> bytes:
    if rng.random() < 0.7:
        return struct.pack("<4h", 8, 8, 8, 8)
    return struct.pack("<4h", *(rng.choice((0, 4, 8, 20, -3, 300)) for _ in range(4)))


def fuzz(out_dir: str, count: int, seed: int) -> None:
    """Writes `count` charts of random templates (see the module's docstring)."""
    with open(os.path.join(REPO_DIR, "Samples", "Lots.opx"), "rb") as f:
        base = f.read()
    rng = random.Random(seed)
    os.makedirs(out_dir, exist_ok=True)
    for n in range(count):
        tree = opx.parse(base)
        section = tree.find(0x400A)[0]
        for item in section.children:
            if item.id == 0x23:
                item.payload = bytearray(item.payload[:2] + _insets(rng) + _program(rng))
        for _ in range(3):
            ident = rng.choice((0x2, 0x3, 0x5, 0x7, 0x10, 0xFFFF))
            section.children.append(opx.Item(id=0x23, offset=0,
                                             payload=bytearray(struct.pack("<H", ident) + _insets(rng) + _program(rng))))
        for item in tree.find(0x0012):
            if rng.random() < 0.3:
                item.payload[0:2] = struct.pack("<H", 4)
        with open(os.path.join(out_dir, f"template_{seed}_{n:05}.opx"), "wb") as f:
            f.write(opx.fix_footer(opx.serialize(tree)))


def _listed(names: List[str]) -> List[str]:
    """The charts named, with each @FILE replaced by the charts it lists, one a line."""
    charts: List[str] = []
    for name in names:
        if name.startswith("@"):
            with open(name[1:]) as f:
                charts += [line.strip() for line in f if line.strip()]
        else:
            charts.append(name)
    return charts


def main(argv=None) -> int:
    argv = sys.argv[1:] if argv is None else argv
    if argv[:1] == ["fuzz"]:
        f = argparse.ArgumentParser(prog="python -m orgharness.templates fuzz")
        f.add_argument("dir")
        f.add_argument("--count", type=int, default=2000)
        f.add_argument("--seed", type=int, default=1)
        a = f.parse_args(argv[1:])
        fuzz(a.dir, a.count, a.seed)
        return 0
    p = argparse.ArgumentParser(prog="python -m orgharness.templates")
    p.add_argument("out")
    p.add_argument("charts", nargs="+", help="charts whose every template is kept, or @FILE for a file listing them")
    p.add_argument("--more", nargs="*", default=[], help="charts whose templates are kept only for a new branch, "
                   "or @FILE for a file listing them")
    p.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 2) - 1))
    a = p.parse_args(argv)
    charts, more = _listed(a.charts), _listed(a.more)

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

    for case in _parallel_with(TemplateRecorder, charts, None, a.jobs):
        keep(case, False)
    kept = len(cases)
    if more:
        for case in _parallel_with(TemplateRecorder, more, edges, a.jobs):
            keep(case, True)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    pictures = sum(c["picture"] is not None for c in cases)
    print(f"{len(cases)} templates ({kept} from the charts, {len(cases) - kept} more for new branches), {pictures} "
          f"with a copy without pictures, {len(edges)} branches")
    return 0


if __name__ == "__main__":
    sys.exit(main())
