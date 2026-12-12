"""Append-only test results ledger: restoration/data/results.jsonl.

Each line: {time, test, passed, covers:[inventory ids], run, platform, notes}.
Inventory status and benchmark scores are derived ONLY from this file.
EEH_LEDGER (environment) points a self-test at a scratch ledger file instead.
"""
import json
import os
import time
from pathlib import Path

from . import paths

LEDGER = Path(os.environ.get("EEH_LEDGER", paths.DATA_DIR / "results.jsonl"))


def record(test, passed, covers, run_dir: Path = None, notes="", platform="windows"):
    LEDGER.parent.mkdir(parents=True, exist_ok=True)
    row = {"time": time.strftime("%Y-%m-%dT%H:%M:%S"), "test": test, "passed": bool(passed),
           "covers": list(covers), "run": run_dir.name if run_dir else None,
           "platform": platform, "notes": notes}
    with LEDGER.open("a", encoding="utf-8") as f:
        f.write(json.dumps(row) + "\n")
    return row


# Tests whose old rows must no longer count, with the reason (kept visible, never deleted).
RETIRED = {
    "smoke.boot.no_steam_photon": "did not check whether Steam was running or whether the game opened sockets; "
                                  "replaced by smoke.offline.no_steam / smoke.offline.no_network",
    **{f"save.kill.persist_{g}": "kill-test group rows credited the restart items (system:save.persist_*), so a kill "
                                 "failure would have marked normal restarts broken; now save.kill_group.* (evidence "
                                 "only) + save.kill (system:save.kill_resilience)" for g in ("currency", "inventory", "progress")},
}


def load():
    if not LEDGER.exists():
        return []
    rows = [json.loads(l) for l in LEDGER.read_text(encoding="utf-8").splitlines() if l.strip()]
    return [r for r in rows if r["test"] not in RETIRED]


def latest_by_item(platform="windows"):
    """inventory id -> verdict row.

    Keeps the latest result of EACH test touching an item; the item fails if any of those
    latest results failed (a later passing smoke run must not hide a failing gameplay test).
    Returned row is the failing one if any, else the most recent passing one.
    """
    per = {}
    for row in load():
        if row.get("platform", "windows") != platform:
            continue
        for item in row["covers"]:
            per.setdefault(item, {})[row["test"]] = row
    out = {}
    for item, by_test in per.items():
        rows = sorted(by_test.values(), key=lambda r: r["time"])
        failing = [r for r in rows if not r["passed"]]
        out[item] = failing[-1] if failing else rows[-1]
    return out
