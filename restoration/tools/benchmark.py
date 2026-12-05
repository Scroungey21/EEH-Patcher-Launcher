"""Restoration benchmark: evidence-based scores per category, weighted total, history.

    python benchmark.py [--platform windows]

Score of a category = % of its REQUIRED inventory items whose latest test passed.
Nothing scores from implementation alone; 'untested' counts as 0. Items documented as
'unavailable' (data/status_notes.json) are listed separately and still count against the
score unless the note marks them "required": false with a reason - no hidden exclusions.
Appends to data/benchmark_history.jsonl and writes docs/BENCHMARK.md.
"""
import argparse
import json
import time
from collections import Counter

import inventory
from eeh import paths

CATEGORIES = [  # key, title, weight
    ("core", "Core gameplay and stability", 20),
    ("quests", "Quests, progression and story completeness", 20),
    ("content", "Dungeons, encounters and gameplay content", 15),
    ("economy", "Economy, purchases, collectibles and unlocks", 15),
    ("offline", "Offline functionality and dependency removal", 10),
    ("save", "Save/load integrity and persistence", 10),
    ("compat", "Compatibility and regression testing", 5),
    ("modding", "Modding, extraction and launcher functionality", 5),
]


def compute(items):
    notes_file = paths.DATA_DIR / "status_notes.json"
    notes = json.loads(notes_file.read_text(encoding="utf-8-sig")) if notes_file.exists() else {}
    cats = {}
    for key, title, weight in CATEGORIES:
        its = [i for i in items if i["category"] == key]
        required = [i for i in its if notes.get(i["id"], {}).get("required", True)]
        st = Counter(i["status"] for i in required)
        passed = st.get("working", 0)
        tested = sum(v for k, v in st.items() if k != "untested")
        n = len(required) or 1
        cats[key] = {
            "title": title, "weight": weight, "items": len(its), "required": len(required),
            "score": round(100 * passed / n, 1), "coverage": round(100 * tested / n, 1),
            "passing": passed, "failing": st.get("broken", 0), "untested": st.get("untested", 0),
            "statuses": dict(st),
            "excluded": [{"id": i["id"], "reason": notes[i["id"]]["reason"]} for i in its if i not in required],
        }
    total = round(sum(c["score"] * c["weight"] for c in cats.values()) / 100, 2)
    coverage = round(sum(c["coverage"] * c["weight"] for c in cats.values()) / 100, 2)
    patches = [i for i in items if i["kind"] == "patch"]
    return {"time": time.strftime("%Y-%m-%dT%H:%M:%S"), "overall": total, "weighted_coverage": coverage,
            "failures": sum(c["failing"] for c in cats.values()), "categories": cats,
            "patch_integrity": {"total": len(patches), "applied": sum(i["status"] == "working" for i in patches),
                                "not_applied": [i["id"] for i in patches if i["status"] != "working"]}}


def write_md(b, history):
    L = ["# Restoration benchmark (generated)", "",
         f"Run `python restoration/tools/benchmark.py`. Last computed {b['time']}.", "",
         f"**Overall weighted score: {b['overall']} / 100** - weighted test coverage {b['weighted_coverage']}% - "
         f"known failures {b['failures']}", "",
         "Scores count only items whose latest automated test passed. Untested = 0.", "",
         f"Patch integrity (static, not scored): {b['patch_integrity']['applied']}/{b['patch_integrity']['total']} "
         "patches apply and change IL. Applying is not evidence that the targeted gameplay works.", "",
         "| Category | Weight | Score | Coverage | Pass | Fail | Untested | Required/Total |",
         "|---|---|---|---|---|---|---|---|"]
    for c in b["categories"].values():
        L.append(f"| {c['title']} | {c['weight']}% | {c['score']} | {c['coverage']}% | {c['passing']} | "
                 f"{c['failing']} | {c['untested']} | {c['required']}/{c['items']} |")
    ex = [e for c in b["categories"].values() for e in c["excluded"]]
    L += ["", "## Documented exclusions", ""] + ([f"- `{e['id']}`: {e['reason']}" for e in ex] or ["None."])
    L += ["", "## History", "", "| Time | Overall | Coverage | Failures |", "|---|---|---|---|"]
    for h in history[-30:]:
        L.append(f"| {h['time']} | {h['overall']} | {h['weighted_coverage']}% | {h['failures']} |")
    (paths.DOCS / "BENCHMARK.md").write_text("\n".join(L) + "\n", encoding="utf-8")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--platform", default="windows")
    ap.parse_args()
    items = inventory.build()
    inventory.write(items)
    b = compute(items)
    hist_file = paths.DATA_DIR / "benchmark_history.jsonl"
    with hist_file.open("a") as f:
        f.write(json.dumps({k: b[k] for k in ("time", "overall", "weighted_coverage", "failures")} |
                           {"scores": {k: v["score"] for k, v in b["categories"].items()}}) + "\n")
    history = [json.loads(l) for l in hist_file.read_text().splitlines() if l.strip()]
    (paths.DATA_DIR / "benchmark_latest.json").write_text(json.dumps(b, indent=1))
    write_md(b, history)
    import manifest; manifest.patch_manifest(); manifest.issues()
    print(f"overall {b['overall']}  coverage {b['weighted_coverage']}%  failures {b['failures']}")
    for k, c in b["categories"].items():
        print(f"  {k:8} score {c['score']:5}  cov {c['coverage']:5}%  pass {c['passing']:3} fail {c['failing']:2} untested {c['untested']:3}")


if __name__ == "__main__":
    main()

