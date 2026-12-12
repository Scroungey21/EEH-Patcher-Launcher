"""Generate docs/PATCH_MANIFEST.md + docs/ISSUES.md from data (never hand-edit the outputs).

    python manifest.py     (also run by benchmark.py)
"""
import json
from collections import Counter

from eeh import ledger, paths


def patch_manifest():
    report = json.loads((paths.STAGING / "patch_report.json").read_text(encoding="utf-8-sig"))
    classes = json.loads((paths.DATA_DIR / "patch_classes.json").read_text(encoding="utf-8-sig"))
    latest = ledger.latest_by_item()
    rows, counts = [], Counter()
    for p in report["patches"]:
        c = classes.get(p["name"], {"class": "UNCLASSIFIED", "why": ""})
        counts[c["class"]] += 1
        methods = ", ".join(m.split(" ")[-1].split("(")[0] for m in p["changedMethods"][:4])
        if len(p["changedMethods"]) > 4:
            methods += f" (+{len(p['changedMethods']) - 4})"
        toggle = {True: "optional (flag)", False: "always on"}.get(c.get("toggle"), "core")
        if c.get("switch"):
            toggle += f" (hosts switch {c['switch']})"
        rows.append(f"| {p['name']} | {c['class']}{' (review)' if c.get('review') else ''} | {p['status']} | "
                    f"{toggle} | `{methods}` | {c['why']} |")
    reported = {p["name"] for p in report["patches"]}
    switches = [f"| {name} | {c['class']} | {'optional (flag)' if c.get('toggle') else 'always on'} | {c['why']} |"
                for name, c in classes.items() if name != "_comment" and name not in reported]
    L = ["# Patch manifest (generated)", "",
         f"Source assembly SHA-256 `{report['sourceSha256']}` (Steam build, `Assembly-CSharp.dll.orig`).",
         "Generated from the patcher's own report (`IlPatcher ... --report`) and `data/patch_classes.json`.",
         "'applied' is a static check (the patch changed IL). Whether the gameplay it targets works is "
         "tracked per feature in INVENTORY.md / BENCHMARK.md.", "",
         "Classes: " + ", ".join(f"{k} {v}" for k, v in counts.most_common()), "",
         "| Patch | Class | Static | Toggle | Methods changed | Why |", "|---|---|---|---|---|---|", *rows]
    if switches:   # Phase 5: runtime switches that are not patch names (the user's decision of 2026-12-07), checked inside the helper
        L += ["", "## Helper switches (not patches)", "",
              "Runtime switches of `eeh_flags.json` that live inside EEHOffline, not in a patch of their own; "
              "the core patch that hosts each one says so in its Toggle column.", "",
              "| Switch | Class | Toggle | Why |", "|---|---|---|---|", *switches]
    (paths.DOCS / "PATCH_MANIFEST.md").write_text("\n".join(L) + "\n", encoding="utf-8")


def issues():
    data = json.loads((paths.DATA_DIR / "issues.json").read_text(encoding="utf-8-sig"))
    order = {"critical": 0, "high": 1, "medium": 2, "low": 3}
    its = sorted(data["issues"], key=lambda i: (i["state"] != "open", order.get(i["severity"], 9), i["id"]))
    L = ["# Issue tracker (generated from data/issues.json)", "",
         "| ID | Sev | State | Area | Title |", "|---|---|---|---|---|"]
    L += [f"| {i['id']} | {i['severity']} | {i['state']} | {i['area']} | {i['title']} |" for i in its]
    for i in its:
        L += ["", f"## {i['id']} — {i['title']}", "",
              f"- Severity: {i['severity']} · State: {i['state']} · Area: {i['area']}",
              f"- Evidence: {i['evidence']}"]
        if i.get("plan"):
            L.append(f"- Plan: {i['plan']}")
        if i.get("resolution"):
            L.append(f"- Resolution: {i['resolution']}")
    (paths.DOCS / "ISSUES.md").write_text("\n".join(L) + "\n", encoding="utf-8")


if __name__ == "__main__":
    paths.DOCS.mkdir(parents=True, exist_ok=True)   # EEH_DOCS_DIR may name a new scratch folder
    patch_manifest()
    issues()
    print("wrote PATCH_MANIFEST.md, ISSUES.md")
