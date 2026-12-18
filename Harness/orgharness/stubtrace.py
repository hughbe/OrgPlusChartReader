"""Which bytes of a saved chart come from values the harness's Windows makes up.

The harness answers the program's questions about its surroundings (the screen's
resolution and colours, text measurement, the time, the printer, profile
strings) with values of its own. Where such a value reaches the saved file,
what the harness answers decides part of the format, and the stub has to be
faithful for the sample to be.

StubTrace is a ReadTrace (orgharness.probes) whose marks are stub results
instead of file offsets. Each call of a stub in SOURCES marks what it returns in
EAX and every byte it writes for its caller (a TEXTMETRIC, a RECT, a profile
string), with a mark for the stub and the function that called it. The marks
follow the program's moves and arithmetic as ReadTrace's do, and the saved file
records which saved byte each mark reached.

Only data flow counts. A branch on a stub's value (`if (!GetDC(...))`) is
recorded as a use, but doesn't mark the writes that follow it, since nearly
every drawing routine tests a handle.

    python -m orgharness.stubtrace Picture/PasteBitmap8 Fonts/Arial12 --boot
"""

from __future__ import annotations

import argparse
import sys
from collections import defaultdict
from dataclasses import dataclass, field
from typing import Dict, FrozenSet, List, Optional, Set, Tuple

from windowsharness.emu import STUB_BASE, STUB_SIZE, Emulator

from . import opx
from .probes import ReadTrace

STUB_MARK = 1 << 40  # marks from here up are stub results; below are file offsets

# The stubs whose results stand for the machine the program runs on. Left out: memory, files, strings and other
# calls whose result is a function of the program's own data; messages, dialogs and menus, which carry what the
# driver chose (orgharness.ui); and calls that create or find objects, whose handles the program only passes back.
SOURCES: Set[str] = {
    # GDI: text measurement, the device, colours, coordinates, pictures
    "GetCharWidthA", "GetTextExtentPointA", "GetTextMetricsA", "EnumFontFamiliesExA", "EnumFontsA",
    "GetDeviceCaps", "Escape", "GetObjectA", "GetNearestColor", "GetPaletteEntries", "GetDIBits",
    "GetMetaFileBitsEx", "GetMapMode", "GetROP2", "GetViewportOrgEx", "GetWindowOrgEx", "DPtoLP", "LPtoDP",
    # USER: windows, the screen, the mouse, the system's colours and sizes
    "BeginPaint", "GetClientRect", "GetWindowRect", "GetUpdateRect", "GetWindowPlacement", "ScreenToClient",
    "ClientToScreen", "GetSystemMetrics", "GetSysColor", "GetCursorPos", "GetMessagePos", "GetMessageTime",
    "GetDoubleClickTime", "GetCaretBlinkTime", "GetMenuCheckMarkDimensions", "GetScrollInfo", "GetScrollPos",
    "GetScrollRange", "GetKeyState", "CharToOemA", "OemToCharA", "IsCharUpperA",
    # the system: time, locale, version, folders, profile strings, the registry
    "GetLocalTime", "GetTickCount", "GetTimeZoneInformation", "GetVersion", "GetVersionExA", "GetACP",
    "GetOEMCP", "GetCPInfo", "CompareStringA", "MultiByteToWideChar", "WideCharToMultiByte",
    "GetCurrentDirectoryA", "GetWindowsDirectoryA", "GetTempPathA", "GetTempFileNameA", "GetModuleFileNameA",
    "GetDriveTypeA", "GetProfileIntA", "GetProfileStringA", "GetPrivateProfileIntA",
    "GetPrivateProfileStringA", "RegQueryValueA", "OleBuildVersion",
    # common dialogs: what the harness fills in beyond the driver's choice (a DEVMODE, a LOGFONT's height)
    "PrintDlgA", "ChooseFontA",
}
# Of those, the ones whose return value is a pointer, a handle or only success: their output buffers count.
NO_RETURN = {"BeginPaint", "GetClientRect", "GetWindowRect", "GetUpdateRect", "GetWindowPlacement",
             "ScreenToClient", "ClientToScreen", "GetCursorPos", "GetViewportOrgEx", "GetWindowOrgEx", "DPtoLP",
             "LPtoDP", "GetLocalTime", "GetVersionExA", "GetCPInfo", "GetCurrentDirectoryA",
             "GetWindowsDirectoryA", "GetTempPathA", "GetModuleFileNameA", "GetScrollRange", "PrintDlgA",
             "ChooseFontA", "EnumFontFamiliesExA", "EnumFontsA", "RegQueryValueA"}


@dataclass(frozen=True)
class Source:
    stub: str
    caller: int  # the program function that called it
    part: str  # "return" or "output"

    def __str__(self) -> str:
        return f"{self.stub} {self.part} (from 0x{self.caller:X})"


class StubTrace(ReadTrace):
    """Marks stub results and follows them to the saved file. `saved_by` maps each Source to the saved offsets it
    reached; `used_by` to the functions whose branches, addresses or calls it decided."""

    def __init__(self, sources: Set[str] = SOURCES, save_path: str = "C:\\SAVED.OPX"):
        super().__init__(path="C:\\NO FILE", save_path=save_path)  # file bytes aren't marked
        self.sources = set(sources)
        self._ids: Dict[Source, int] = {}
        self.by_id: Dict[int, Source] = {}
        self._pending: Optional[FrozenSet[int]] = None

    def mark(self, source: Source) -> FrozenSet[int]:
        mark = self._ids.get(source)
        if mark is None:
            mark = self._ids[source] = STUB_MARK + len(self._ids)
            self.by_id[mark] = source
        return frozenset((mark,))

    def start(self, emu) -> None:
        super().start(emu)
        self._wrapped = {}
        for name in self.sources:
            handler = emu.handlers.get(name)
            if handler is None or name in NO_RETURN:
                continue
            self._wrapped[name] = handler
            emu.handlers[name] = (self._wrap(name, handler[0]), handler[1])

    def stop(self, emu) -> None:
        emu.handlers.update(self._wrapped)
        self._wrapped = {}
        super().stop(emu)

    def _wrap(self, name, fn):
        def traced(e, *args):
            caller = e.in_stub[1]
            ret = fn(e, *args)
            if isinstance(ret, int) or ret is None:
                self._pending = self.mark(Source(name, self._function(caller), "return"))
            return ret
        return traced

    def _on_code(self, uc, address, size, _user) -> None:
        if self._pending is not None and not (STUB_BASE <= address < STUB_BASE + STUB_SIZE):
            self._finish()
            self._set_reg(("a", 0, 4), [self._pending] * 4)
            self._pending = None
        super()._on_code(uc, address, size, _user)

    def _on_call(self, name, args, caller, esp) -> None:
        self._pending = None  # a stub called from inside another's callback
        super()._on_call(name, args, caller, esp)

    def _on_stub_write(self, stub, address, size) -> None:
        if stub[0] in self.sources and not self._quiet:
            marks = self.mark(Source(stub[0], self._function(stub[1]), "output"))
            for a in range(address, address + size):
                self._mem[a] = marks
            return
        super()._on_stub_write(stub, address, size)

    def _open_region(self, eip, info, marks) -> None:
        super()._open_region(eip, info, frozenset(m for m in marks if m < STUB_MARK))

    # ----- results -------------------------------------------------------

    @property
    def saved_by(self) -> Dict[Source, Set[int]]:
        return {self.by_id[m]: set(offs) for m, offs in self.saved.items() if m >= STUB_MARK and offs}

    @property
    def used_by(self) -> Dict[Source, Set[int]]:
        return {self.by_id[m]: set(f) for m, f in self.reads.items() if m >= STUB_MARK and f}


@dataclass
class Reach:
    """Where one stub's values landed in a saved file: record id -> payload offsets, per caller."""
    stub: str
    fields: Dict[Tuple[int, str], Set[int]] = field(default_factory=lambda: defaultdict(set))  # (id, path) -> offsets
    callers: Set[int] = field(default_factory=set)

    def describe(self) -> str:
        parts = []
        for (rid, path), offs in sorted(self.fields.items()):
            name = "a record header or the footer, at file offsets" if rid < 0 else f"0x{rid:04X}"
            parts.append(f"{name} {_ranges(sorted(offs))}" + (f" in {path}" if path else ""))
        return "; ".join(parts)


def _ranges(offsets: List[int]) -> str:
    out, start = [], None
    for i, o in enumerate(offsets):
        if start is None:
            start = o
        if i + 1 == len(offsets) or offsets[i + 1] != o + 1:
            out.append(f"{start}" if start == o else f"{start}-{o}")
            start = None
    if len(out) > 8:
        return ",".join(out[:4]) + f",… ({len(offsets)} bytes in {len(out)} runs, up to {offsets[-1]})"
    return ",".join(out)


def reach(trace: StubTrace, saved: bytes) -> Dict[str, Reach]:
    """For each stub, the saved records and payload offsets its values reached."""
    from .probes import _records_with_paths

    spans = [(item.payload_offset, item.payload_offset + len(item.payload), item.id, path)
             for item, path in _records_with_paths(opx.parse(saved))]
    out: Dict[str, Reach] = {}
    for source, offsets in trace.saved_by.items():
        r = out.setdefault(source.stub, Reach(source.stub))
        r.callers.add(source.caller)
        for off in offsets:
            for begin, end, rid, path in spans:
                if begin <= off < end:
                    r.fields[(rid, path)].add(off - begin)
                    break
            else:
                r.fields[(-1, "")].add(off)  # outside any payload: a header or the footer
    return out


def run(recipe_name: str, boot: bool = False):
    """Make a recipe's sample under a StubTrace. With boot, the trace starts before the program does, so values it
    asks for at start-up (the screen, the system colours, the fonts) are marked too. Returns (trace, result)."""
    from . import generate
    from .app import OrgChart

    recipe = next((r for r in generate.RECIPES if r.name == recipe_name), None)
    if recipe is None:
        raise SystemExit(f"no recipe named {recipe_name}")
    trace = StubTrace()
    if boot:
        emu = Emulator()
        trace.start(emu)
        chart = OrgChart(emu)
    else:
        chart = OrgChart()
        trace.start(chart.emu)
    try:
        result = generate.make(chart, recipe)
    finally:
        trace.stop(chart.emu)
    return trace, result


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("recipes", nargs="+", help="recipe names from orgharness.generate")
    parser.add_argument("--boot", action="store_true", help="trace from start-up, not from the open")
    args = parser.parse_args(argv)
    for name in args.recipes:
        trace, result = run(name, boot=args.boot)
        print(f"== {name}" + (f": {result['error']}" if result.get("error") else ""))
        if not result.get("saved"):
            continue
        for stub, r in sorted(reach(trace, result["saved"]).items()):
            callers = ", ".join(f"0x{c:X}" for c in sorted(r.callers))
            print(f"  {stub} (from {callers}): {r.describe()}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
