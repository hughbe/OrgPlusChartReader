"""Calls of the program's text control, for the C# text control's tests.

    python -m orgharness.textcontrol OUT.json.gz CHART.opx ... [--more CHART.opx ... | @LIST] [--names] [--jobs N]

The box measure (0x440DAD, docs/rendering/box-size.md) has a text control (window class TENClass, procedure
TENProc at 0x4F230D, docs/rendering/text-control.md) lay out each field's text: it hands the control a text object
(message 0x470, 0x4E59F0), which copies the object's lines, runs and text into its state, fetches each run's fonts and
wraps the text into lines (0x4E7BE0), and reads it back as an object (0x471, 0x4E61FA). The name formatter (0x444E40)
edits the text between the two with more messages. Each case is one such sequence: the control's state block as it
was ("state") with the text, runs and lines it held ("text", "runs", "lines"), the document's font list it takes faces from ("fonts", "faces"), each message sent to the control
("messages": the message, its two parameters, and for 0x470 the object handed over, for 0x47B the run it was given),
and the object read back ("object"). A sequence the name formatter sends also has the format it was called with
("format").

With --names, the program also opens a chart for each name format, 0 to 29, of a box for each of NAMES, some with
runs of their own (NAME_RUNS), and the formatter's sequences are kept from them.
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

from . import mutate, trees
from .rows import _b64, _parallel_with, _signed

PROC, PROC_RET = 0x4F230D, 0x4F2B9A
GET, GET_RET = 0x4E61FA, 0x4E6260
CODE = (0x4DE239, 0x4F3600)  # the control's routines, for the branches a sequence takes
STATE_SIZE = 0x230
FORMAT = 0x444E40  # the name formatter (hwnd, format)

# Names for the formatter: the particles of each kind, backslash groups, suffixes, commas, spaces, initials that aren't
# capitals or letters, and a name longer than the formatter's copy of it (0x105 characters).
NAMES = [
    "John Quincy Public, Jr.", "Ludwig van Beethoven", "Mary \\Ann Lee\\", "Mary\\Ann Lee", "Mary\\Ann\\ Lee",
    "\\Mary Ann\\ Lee", "\\Mary Ann Lee", "Mary \\van Dyke\\ Jones", "Maria de la Cruz", "Hans von der Heide",
    "Patrick O'Brien", "Mary Ann McCarthy", "John Paul Jones III", "Smith, John Robert", "Ron St. John", "Cher",
    "Van Gogh", "Vincent Van Gogh", "De Niro", "Ann juan Dios Gomez", "Ann Juan Dios Gomez",
    "  Leading  Spaces  Here  ", "   ", "\xd8yvind \xd8lstad", "\xe9lodie Durand", "Jean-Luc Picard IV",
    "Smith, Alexander Bartholomew Christopher Davidson Eugene", "Jos\xe9 Mar\xeda de los Santos",
    "Juan Carlos Del Rio", "Del Rio", "Ana Dela Cruz", "Jo Mac Donald", "Mac Donald", "Rosa Santa Ana",
    "Santa Ana", "Ann Saint Clair", "Jose San Martin", "Peter D'Arcy", "D'Arcy Smith", "Mary O'Hara Smith, PhD",
    "A, B, C", "Lee,Kim", "John Smith, Jr., III", "Pope John XXIII", "Elizabeth II", "Henry V", "Louis XIV",
    "1st 2nd 3rd", "x", "Ann  Lee", "van der Berg, Hans", "Hans van der Berg", "Willem van den Berg",
    "Hans von de Heide", "Ana Da Silva", "Paulo Dal Monte", "Maria Delos Reyes", "Marie Des Jardins", "Jan Den Uyl",
    "Ana Di Maria", "Jean Du Pont", "Marie La Fontaine", "Jean Le Blanc", "Ana Los Angeles", "Mia Mc Kay",
    "Rob St Clair", "Rob St. Clair Jr", "Lee", "lee kim park", "Kim  ,  Lee", ", Lee", "Lee ,", "\\", "Ann \\",
    "\xc9mile Zola", "Ann Lee " + "x" * 30, "M\xfcller, J\xfcrgen", "Ann Lee V I", "Ann Lee vi",
    " ".join(f"W{i:03}" for i in range(60)) + ", Jr.",
    "III", "II, Jr.", "  V", "Lee, " + "Abcdefghijklmnopqrstuvwxyz" * 2 + " Kim", "Ann St.John Smith", "Ann Vander Berg",
    "Ann Vonden Berg", "Ann D/ Lee", "John\rSmith", "A, B, 1", "Ann \\Lee\\ \\Kim\\",
]
# Runs (position, property, value) for some of NAMES by index: bold, italic, other sizes, a run starting mid-word
NAME_RUNS = {
    0: [(5, 1, 1), (12, 1, 0), (12, 9, 18), (18, 9, 14)],
    1: [(7, 1, 2), (11, 1, 0)],
    11: [(9, 1, 1), (11, 1, 0)],
    8: [(0, 1, 1), (1, 1, 0), (6, 9, 10)],
    13: [(5, 1, 2), (7, 1, 0)],
    22: [(1, 1, 1)],
    70: [(0, 9, 18), (1, 9, 14)],
    71: [(3, 1, 1)],
}


# Names whose middle has a negative length (a Roman numeral after spaces alone, a first word of more than 40
# characters after the comma): the formats that copy the middle whole (1, 8, 15, 22) crash the program on them, as
# it copies the selection backwards (bad memory at 0x522272), so their charts leave them out.
CRASHES = {"  V", "Lee, " + "Abcdefghijklmnopqrstuvwxyz" * 2 + " Kim"}
WHOLE_MIDDLE = {1, 8, 15, 22}


def names_chart(fmt: int) -> bytes:
    """A chart of a box for each of NAMES under a top box, with name format `fmt`, before the program opens it."""
    from .generate import _run_edits  # the generator's recipes use this module's recorder

    kept = [i for i, name in enumerate(NAMES) if fmt not in WHOLE_MIDDLE or name not in CRASHES]
    tree = [[] for _ in kept]
    texts = {k + 2: [NAMES[i]] for k, i in enumerate(kept)}
    runs = {(k + 2, 0): NAME_RUNS[i] for k, i in enumerate(kept) if i in NAME_RUNS}
    data = trees.build(tree, texts=texts)
    return mutate.edit(data, _run_edits(tree, texts, runs) + [f"set=0x0061#1:2:u32={fmt}"])


def _global(emu, handle: int) -> bytes:
    if not handle:
        return b""
    size = HANDLERS["GlobalSize"][0](emu, handle)
    return bytes(emu.read(HANDLERS["GlobalLock"][0](emu, handle), size)) if size else b""


class TextControlRecorder:
    """A probe (orgharness.app.OrgChart.open) that records each sequence of messages to the text control."""

    def __init__(self):
        self.cases: List[dict] = []
        self.sequence: Optional[dict] = None
        self.gets: List[int] = []

    def start(self, emu) -> None:
        if not getattr(emu, "ten_hooks", False):
            emu.ten_hooks = True
            for address, name in ((PROC, "_message"), (GET, "_get"), (GET_RET, "_got"), (FORMAT, "_format")):
                emu.watch(address, lambda e, n=name: e.ten_recorder and getattr(e.ten_recorder, n)(e))
            from unicorn import UC_HOOK_BLOCK

            def block(uc, address, size, _, e=emu):
                if e.ten_recorder:
                    e.ten_recorder._block(address)

            emu.uc.hook_add(UC_HOOK_BLOCK, block, begin=CODE[0], end=CODE[1])
        emu.ten_recorder = self

    def stop(self, emu) -> None:
        emu.ten_recorder = None

    def _state(self, emu, hwnd: int) -> int:
        handle = HANDLERS["GetWindowLongA"][0](emu, hwnd, 0)
        return HANDLERS["GlobalLock"][0](emu, handle) if handle else 0

    def _message(self, emu) -> None:
        esp = emu.reg("esp")
        hwnd, msg, wparam, lparam = (emu.u32(esp + 4 + 4 * i) for i in range(4))
        if not 0x400 <= msg < 0x500:
            return
        if self.sequence is None:
            self._begin(emu, hwnd)
        sequence = self.sequence
        if sequence is None:
            return
        message = {"message": msg, "wparam": _signed(wparam), "lparam": _signed(lparam)}
        if msg == 0x470 and lparam:
            message["object"] = _b64(bytes(emu.read(lparam, emu.u32(lparam + 12))))
        elif msg == 0x47B and lparam:
            message["data"] = _b64(bytes(emu.read(lparam, 0x50)))
        sequence["messages"].append(message)

    def _begin(self, emu, hwnd: int) -> None:
        """A sequence starts at the first message after the last object read back, or as the name formatter starts:
        the control's state, and the text (+0xF8), runs (+0xFC) and lines (+0x100) it holds."""
        state = self._state(emu, hwnd)
        if not state:
            return
        block = bytes(emu.read(state, STATE_SIZE))
        text, runs, lines = struct.unpack_from("<3I", block, 0xF8)
        fonts, = struct.unpack_from("<I", block, 0x1E4)
        faces, = struct.unpack_from("<I", block, 0x1E0)
        self.sequence = {"state": _b64(block), "text": _b64(_global(emu, text)), "runs": _b64(_global(emu, runs)),
                         "lines": _b64(_global(emu, lines)), "fonts": _b64(_global(emu, fonts)),
                         "faces": _b64(_global(emu, faces)), "messages": [], "_edges": set(), "_previous": 0}

    def _format(self, emu) -> None:
        # Before the formatter changes the text: it puts the last name in capitals in place, without a message.
        esp = emu.reg("esp")
        if self.sequence is None:
            self._begin(emu, emu.u32(esp + 4))
        if self.sequence is not None:
            self.sequence["format"] = _signed(emu.u32(esp + 8))

    def _block(self, address: int) -> None:
        sequence = self.sequence
        if sequence is not None:
            sequence["_edges"].add(sequence["_previous"] << 32 | address)
            sequence["_previous"] = address

    def _get(self, emu) -> None:
        self.gets.append(emu.u32(emu.reg("esp") + 8))

    def _got(self, emu) -> None:
        flags = self.gets.pop() if self.gets else 0
        sequence = self.sequence
        if sequence is None or not flags & 0x400:
            return
        handle = emu.reg("eax")
        data = _global(emu, handle)
        sequence["object"] = _b64(data[:struct.unpack_from("<i", data, 12)[0]]) if len(data) >= 16 else None
        sequence.pop("_previous")
        self.cases.append(sequence)
        self.sequence = None


def main(argv=None) -> int:
    p = argparse.ArgumentParser(prog="python -m orgharness.textcontrol")
    p.add_argument("out")
    p.add_argument("charts", nargs="+", help="charts whose every sequence is kept")
    p.add_argument("--more", nargs="*", default=[], help="charts whose sequences are kept only for a new branch, or "
                   "@FILE for a file listing them")
    p.add_argument("--names", action="store_true", help="also the formatter's sequences on NAMES in every format")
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

    for case in _parallel_with(TextControlRecorder, a.charts, None, a.jobs):
        keep(case, False)
    kept = len(cases)
    if more:
        for case in _parallel_with(TextControlRecorder, more, edges, a.jobs):
            keep(case, True)
    if a.names:
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            charts = []
            for fmt in range(30):
                charts.append(os.path.join(folder, f"names{fmt}.opx"))
                with open(charts[-1], "wb") as f:
                    f.write(names_chart(fmt))
            for case in _parallel_with(TextControlRecorder, charts, None, a.jobs):
                if "format" in case:
                    keep(case, False)
    with gzip.open(a.out, "wt") as f:
        json.dump(cases, f, separators=(",", ":"))
    print(f"{len(cases)} cases ({kept} from the charts, {len(cases) - kept} more for new branches), "
          f"{len(edges)} branches")
    return 0


if __name__ == "__main__":
    sys.exit(main())
