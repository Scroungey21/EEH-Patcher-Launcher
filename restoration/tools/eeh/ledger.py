"""Append-only test results ledger: restoration/data/results.jsonl.

Each line: {time, test, passed, covers:[inventory ids], run, platform, notes}.
Inventory status and benchmark scores are derived ONLY from this file.
"""
import json
import time
from pathlib import Path

from . import paths

LEDGER = paths.DATA_DIR / "results.jsonl"


def record(test, passed, covers, run_dir: Path = None, notes="", platform="windows"):
    LEDGER.parent.mkdir(parents=True, exist_ok=True)
    row = {"time": time.strftime("%Y-%m-%dT%H:%M:%S"), "test": test, "passed": bool(passed),
           "covers": list(covers), "run": run_dir.name if run_dir else None,
           "platform": platform, "notes": notes}
    with LEDGER.open("a", encoding="utf-8") as f:
        f.write(json.dumps(row) + "\n")
    return row


def load():
    if not LEDGER.exists():
        return []
    return [json.loads(l) for l in LEDGER.read_text(encoding="utf-8").splitlines() if l.strip()]


def latest_by_item(platform="windows"):
    """inventory id -> latest result row touching it (later rows win)."""
    out = {}
    for row in load():
        if row.get("platform", "windows") != platform:
            continue
        for item in row["covers"]:
            out[item] = row
    return out
