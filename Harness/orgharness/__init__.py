"""Org Chart's side of the harness: the driver for Microsoft Organization Chart 2.0's ORGCHART.EXE (`app`), the sample
generator, the layout probes and Org Plus for Windows 3.0 (`orgplus3`, `opw`).

The emulator itself, and the Windows it runs on, is the WindowsHarness library (`windowsharness`), in the repository next
to this one. Install it into the venv with `pip install -e ../../WindowsHarness`; until then it is found there, or
wherever WINDOWSHARNESS points.
"""

import os
import sys

HARNESS_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO_DIR = os.path.dirname(HARNESS_DIR)
CACHE_DIR = os.path.join(HARNESS_DIR, ".cache")  # this repository's own: the corpora and the Org Plus 3.0 disc



def _library_dir() -> str:
    """WINDOWSHARNESS, or the first WindowsHarness folder beside this repository or beside a folder above it (a git
    worktree of this repository lives inside it)."""
    if "WINDOWSHARNESS" in os.environ:
        return os.environ["WINDOWSHARNESS"]
    folder = REPO_DIR
    while os.path.dirname(folder) != folder:
        folder = os.path.dirname(folder)
        if os.path.isdir(os.path.join(folder, "WindowsHarness", "windowsharness")):
            return os.path.join(folder, "WindowsHarness")
    return os.path.join(os.path.dirname(REPO_DIR), "WindowsHarness")


try:
    import windowsharness  # noqa: F401
except ImportError:
    sys.path.insert(0, _library_dir())
    import windowsharness  # noqa: F401
