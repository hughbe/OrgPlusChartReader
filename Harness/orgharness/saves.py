"""Record what the program writes when it opens a chart and saves it, as test data for the C# save.

    python -m orgharness.saves OUT.json.gz [--corpus LIST] [--missing] [--jobs N]

For every sample chart (Samples/**/*.opx and *.ops) the program opens the chart and saves it, and the SHA-256 of the
saved file is recorded, or null when the program refuses the chart. With --corpus, the charts listed in LIST (one
path relative to the corpus folder, Harness/.cache/corpus, on each line) are recorded too, under "corpus/" and their
path. With --missing, only the charts OUT doesn't have yet are recorded, and the rest of OUT is kept. The C#
ProgramSaveTests apply ProgramSave.Apply to each chart and compare the hash of what it writes
(docs/writing.md#what-the-program-changes).
"""

from __future__ import annotations

import argparse
import gzip
import hashlib
import json
import os
import sys
from typing import Dict, List, Optional, Sequence, Tuple

from .app import OrgChart
from .goldens import SAMPLES, sample_paths

CORPUS = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), ".cache", "corpus")

_chart: Optional[OrgChart] = None


def saved(data: bytes, chart: OrgChart) -> Optional[str]:
    """The SHA-256 of the file the program saves after opening `data`, or None when it refuses the chart."""
    verdict = chart.open(data, save=True)
    return None if verdict.saved is None else hashlib.sha256(verdict.saved).hexdigest()


def _work(item: Tuple[str, str]) -> Tuple[str, Optional[str]]:
    global _chart
    if _chart is None:
        _chart = OrgChart()
    key, path = item
    with open(path, "rb") as f:
        return key, saved(f.read(), _chart)


def main(argv: Sequence[str] = None) -> int:
    ap = argparse.ArgumentParser(prog="orgharness.saves", description=__doc__,
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("out")
    ap.add_argument("--corpus", help="a file listing corpus charts, relative to Harness/.cache/corpus")
    ap.add_argument("--missing", action="store_true")
    ap.add_argument("--jobs", type=int, default=1)
    args = ap.parse_args(argv)

    items: List[Tuple[str, str]] = [(os.path.relpath(p, SAMPLES).replace(os.sep, "/"), p) for p in sample_paths()]
    if args.corpus:
        with open(args.corpus) as f:
            items += [("corpus/" + line.strip(), os.path.join(CORPUS, line.strip())) for line in f if line.strip()]

    result: Dict[str, Optional[str]] = {}
    if args.missing:
        with gzip.open(args.out, "rt") as f:
            result = json.load(f)
        items = [item for item in items if item[0] not in result]
    step = max(1, len(items) // 20)
    if args.jobs > 1:
        from concurrent.futures import ProcessPoolExecutor

        with ProcessPoolExecutor(args.jobs) as pool:
            for n, (key, digest) in enumerate(pool.map(_work, items, chunksize=4), 1):
                result[key] = digest
                if n % step == 0:
                    print(f"{n}/{len(items)}", flush=True)
    else:
        for n, item in enumerate(items, 1):
            key, digest = _work(item)
            result[key] = digest
            if n % step == 0:
                print(f"{n}/{len(items)}", flush=True)

    with gzip.open(args.out, "wt") as f:
        json.dump(dict(sorted(result.items())), f, indent=0)
    print(f"{len(result)} charts written to {args.out}, {sum(v is None for v in result.values())} refused")
    return 0


if __name__ == "__main__":
    sys.exit(main())
