# FILE: launcher/concept/fill_snapshot.py
# WHAT: Writes the dated data snapshot (benchmark + latest save/load results) into launcher-concept.html.
# ROLE: concept
# TALKS TO: restoration/data/benchmark_latest.json, restoration/data/results.jsonl (read only)

# ===== 1. SETUP: imports, paths, which ledger rows to show =====
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / "restoration" / "data"
PAGE = Path(__file__).with_name("launcher-concept.html")
SHOWN = {   # ledger test -> plain label on the Play and Saves screens
    "save.restart.persist_progress": "Restart keeps mission progress",
    "save.restart.persist_inventory": "Restart keeps bought items",
    "save.restart.persist_currency": "Restart keeps gold",
    "save.kill": "Save survives a forced kill",
    "save.reset": "Reset and restore round trip",
}


# ===== 2. FUNCTIONS: build the snapshot =====
def snapshot() -> dict:
    bench = json.loads((DATA / "benchmark_latest.json").read_text(encoding="utf-8-sig"))
    rows = [json.loads(l) for l in (DATA / "results.jsonl").read_text(encoding="utf-8").splitlines() if l.strip()]
    latest = {r["test"]: r for r in rows if r["test"] in SHOWN}
    return {
        "benchmark": {"overall": bench["overall"], "coverage": bench["weighted_coverage"], "failures": bench["failures"],
                      "categories": [{"title": c["title"], "weight": c["weight"], "score": c["score"]}
                                     for c in bench["categories"].values()]},
        "ledger": [{"test": t, "label": SHOWN[t], "passed": r["passed"], "run": r["run"]}
                   for t, r in sorted(latest.items(), key=lambda kv: kv[1]["time"], reverse=True)],
    }


# ===== 3. RUN: replace the block between the SNAPSHOT-DATA markers =====
if __name__ == "__main__":
    html = PAGE.read_text(encoding="utf-8")
    block = f"<script>window.EEH_SNAPSHOT_DATA = {json.dumps(snapshot())};</script>"
    html, n = re.subn(r"(<!-- SNAPSHOT-DATA[^>]*-->\n).*?(\n<!-- /SNAPSHOT-DATA -->)", lambda m: m[1] + block + m[2], html, flags=re.S)
    if n != 1:
        raise SystemExit("SNAPSHOT-DATA markers not found exactly once in launcher-concept.html")
    PAGE.write_text(html, encoding="utf-8")
    print("snapshot written:", PAGE.name)
