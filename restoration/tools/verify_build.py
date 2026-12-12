"""Regression test: the shipped patch is exactly what the sources produce.

    python verify_build.py [--no-record]

1. Build patcher + local-server helper from source into staging (Release, Source Link off and
   --no-incremental, so the bytes equal the patcher and helper the launcher ships next to eeh-core).
2. eeh-core verify: patch the pristine Assembly-CSharp.dll.orig into staging (never the live file)
   with the staged patcher, then compare it byte for byte with the live one.
3. The staged helper must be byte-identical to the live helper (the helper build is deterministic
   once Source Link is off, so it is no longer decompiled and compared as text).
4. Every patch must report 'applied' (changed IL); IL validation must pass.
5. Phase 5: the patcher's declared runtime-switch site table must pass. The staged patcher runs once more
   with --helper into staging/flagcheck (eeh-core verify with a patcher override does not pass the helper),
   so its report's "flags" and "flagsCheck" (sites and helper members) are checked; every declared site
   must call its member: one static.flag_sites row per switchable patch id (the 9 patch names of
   data/patch_classes.json with toggle true; the two helper switches credit the core patch that
   hosts them through its "switch" field).
Results go to data/results.jsonl, failed rows included when eeh-core is missing or gives no answer
(--no-record: nothing is written to the ledger, e.g. a pre-deploy build check). Static checks only:
they prove the patch is reproducible and applies, NOT that the gameplay it targets works (that is the
job of gameplay tests). eeh-core also leaves a verify record in the launcher's data folder, which the
launcher's patch state reads. EEH_GAME_DIR / EEH_STAGING_DIR / EEH_RUNS_DIR / EEH_LEDGER (eeh/paths.py,
eeh/ledger.py) point a self-test at a scratch copy.
"""
import argparse
import json
import shutil
import subprocess
import sys
import time

from eeh import core, ledger, paths

STAGING = paths.STAGING
BUILD = ["-c", "Release", "-nologo", "-v", "q", "--no-incremental", "-p:IncludeSourceRevisionInInformationalVersion=false",
         "-p:EnableSourceLink=false", "-p:EnableSourceControlManagerQueries=false"]


def build(project, out_dir):
    r = subprocess.run(["dotnet", "build", str(paths.RESTORATION.parent / project), "-o", str(out_dir)] + BUILD, capture_output=True, text=True)
    return r.returncode == 0, r.stdout + r.stderr


def helper_checked_report():
    """The staged patcher run once more with --helper (into staging/flagcheck): eeh-core verify with a patcher override
    does not pass the helper, so its report says flagsCheck.helper "skipped". This run proves every EEHOffline member the
    patched IL calls exists in the staged helper. Reads the .orig only. {} when the run leaves no report."""
    out = STAGING / "flagcheck"
    out.mkdir(parents=True, exist_ok=True)
    (out / "patch_report.json").unlink(missing_ok=True)
    r = subprocess.run([str(STAGING / "patcher-bin/IlPatcher.exe"), str(paths.ORIG_DLL), str(out / "Assembly-CSharp.dll"),
                        "--report", str(out / "patch_report.json"), "--helper", str(STAGING / "helper-bin/EEHOffline.dll")],
                       capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=600)
    (out / "patcher.log").write_text(r.stdout + "\n----\n" + r.stderr, encoding="utf-8")
    report = out / "patch_report.json"
    return json.loads(report.read_text(encoding="utf-8-sig")) if r.returncode == 0 and report.exists() else {}


def flag_site_rows(report):
    """{patch id: (passed, note)} from the report's declared switch sites. A key that is a patch name (or the raid
    key, shared by the two raid entries) credits those patches; a helper switch credits the patches whose
    patch_classes.json entry names it in "switch"."""
    classes = json.loads((paths.DATA_DIR / "patch_classes.json").read_text(encoding="utf-8-sig"))
    check = report.get("flagsCheck") or {}
    whole = check.get("sites") == "passed" and check.get("helper") == "passed" and not check.get("errors")
    patch_names = {p.get("name") for p in report.get("patches") or []}     # only ids that are real patches
    rows = {}
    for entry in report.get("flags") or []:
        key, sites = entry.get("key"), entry.get("sites") or []
        ok = whole and bool(sites) and all((site.get("calls") or 0) >= 1 for site in sites)
        names = [name for name in classes if name in patch_names and (name == key or name.split("(")[0] == key
                                                                       or classes[name].get("switch") == key)]
        note = f"{key}: {len(sites)} site(s) " + ", ".join(f"{s.get('method')} -> {s.get('member')} x{s.get('calls')}" for s in sites)
        for name in names:
            passed, notes = rows.get(name, (True, []))
            rows[name] = (passed and ok, notes + [note[:240]])
    return {name: (passed, "; ".join(notes)[:480]) for name, (passed, notes) in rows.items()}


def record_rows(out, patches, failure, run_dir, report):
    for p in patches:
        ledger.record("static.patch_applies", p["status"] == "applied", [f"patch:{p['name']}"], run_dir,
                      notes=p["status"] if p["status"] != "applied" else "")
    ledger.record("static.patcher_reproducible", out["patched_matches_live"],
                  ["system:regression.patcher_reproducible"], run_dir, notes=failure)
    ledger.record("static.helper_reproducible", out["helper_matches_live"],
                  ["system:regression.helper_reproducible"], run_dir, notes=failure)
    ledger.record("static.il_validation", out["il_valid"], ["system:regression.il_valid"], run_dir, notes=failure)
    for name, (passed, note) in flag_site_rows(report).items():
        ledger.record("static.flag_sites", passed, [f"patch:{name}"], run_dir, notes=note)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--no-record", action="store_true", help="build and verify only; write nothing to the ledger")
    a = ap.parse_args()
    run_dir = paths.RUNS / f"{time.strftime('%Y%m%d_%H%M%S')}_verify_build"
    run_dir.mkdir(parents=True)
    STAGING.mkdir(parents=True, exist_ok=True)
    out = {}

    out["patcher_build"], log = build("patcher/IlPatcher/IlPatcher.csproj", STAGING / "patcher-bin")
    out["helper_build"], log2 = build("OfflineHelper/EEHOffline.csproj", STAGING / "helper-bin")
    (run_dir / "build.log").write_text(log + "\n----\n" + log2)

    try:
        result = core.run("verify", {"path": str(paths.GAME), "patcher": str(STAGING / "patcher-bin/IlPatcher.exe"),
                                     "helper": str(STAGING / "helper-bin/EEHOffline.dll"), "outputFolder": str(STAGING)})
    except (core.CoreError, core.CoreMissing) as problem:
        # No answer from eeh-core: the run still ends in failed static rows and a result.json, so the ledger shows it.
        print(problem, file=sys.stderr)
        result = {"ok": False, "error": {"code": getattr(problem, "code", "CORE_MISSING"), "message": str(problem)}}
    verify = result["data"].get("verify", {}) if result["ok"] else {}
    failure = "" if result["ok"] else f"eeh-core: {result['error'].get('code', 'UNKNOWN')}"
    for name in ("patcher.log", "patch_report.json"):
        shutil.copy2(STAGING / name, run_dir / name) if (STAGING / name).exists() else None
    if not result["ok"]:
        (run_dir / "eeh-core.log").write_text(json.dumps(result["error"], indent=2))
    out["patcher_ran"] = bool(verify.get("patcherRan"))
    out["il_valid"] = bool(verify.get("ilValid"))
    out["patched_matches_live"] = bool(verify.get("patchedMatchesLive"))
    out["helper_matches_live"] = bool(verify.get("helperMatchesLive"))
    report = helper_checked_report() if result["ok"] and out["patcher_build"] and out["helper_build"] else {}
    if report:
        shutil.copy2(STAGING / "flagcheck" / "patch_report.json", run_dir / "flagcheck_report.json")
    sites = flag_site_rows(report)
    out["flag_sites"] = bool(sites) and all(passed for passed, _ in sites.values())

    patches = verify.get("patches", [])
    if not a.no_record:
        record_rows(out, patches, failure, run_dir, report)
    out["patches"] = {s: sum(1 for p in patches if p["status"] == s) for s in ("applied", "no-op", "failed")}
    out["flag_site_patches"] = sorted(sites)
    out["ledger"] = "not recorded (--no-record)" if a.no_record else "recorded"   # a string: the launcher reads every top-level bool as a check
    (run_dir / "result.json").write_text(json.dumps(out, indent=2))
    print(json.dumps(out, indent=2))
    return 0 if all(v for v in out.values() if isinstance(v, bool)) else 1


if __name__ == "__main__":
    sys.exit(main())
