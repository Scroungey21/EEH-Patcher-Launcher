"""Regression test: the shipped patch is exactly what the sources produce.

    python verify_build.py

1. Build patcher + local-server helper from source into staging (Release, Source Link off and
   --no-incremental, so the bytes equal the patcher and helper the launcher ships next to eeh-core).
2. eeh-core verify: patch the pristine Assembly-CSharp.dll.orig into staging (never the live file)
   with the staged patcher, then compare it byte for byte with the live one.
3. The staged helper must be byte-identical to the live helper (the helper build is deterministic
   once Source Link is off, so it is no longer decompiled and compared as text).
4. Every patch must report 'applied' (changed IL); IL validation must pass.
Results go to data/results.jsonl, failed rows included when eeh-core is missing or gives no answer. Static checks only: they prove the patch is reproducible
and applies, NOT that the gameplay it targets works (that is the job of gameplay tests).
eeh-core also leaves a verify record in the launcher's data folder, which the launcher's patch state reads.
"""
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
    r = subprocess.run(["dotnet", "build", str(paths.GAME / project), "-o", str(out_dir)] + BUILD, capture_output=True, text=True)
    return r.returncode == 0, r.stdout + r.stderr


def main():
    run_dir = paths.RUNS / f"{time.strftime('%Y%m%d_%H%M%S')}_verify_build"
    run_dir.mkdir(parents=True)
    STAGING.mkdir(exist_ok=True)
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

    patches = verify.get("patches", [])
    for p in patches:
        ledger.record("static.patch_applies", p["status"] == "applied", [f"patch:{p['name']}"], run_dir,
                      notes=p["status"] if p["status"] != "applied" else "")
    ledger.record("static.patcher_reproducible", out["patched_matches_live"],
                  ["system:regression.patcher_reproducible"], run_dir, notes=failure)
    ledger.record("static.helper_reproducible", out["helper_matches_live"],
                  ["system:regression.helper_reproducible"], run_dir, notes=failure)
    ledger.record("static.il_validation", out["il_valid"], ["system:regression.il_valid"], run_dir, notes=failure)

    out["patches"] = {s: sum(1 for p in patches if p["status"] == s) for s in ("applied", "no-op", "failed")}
    (run_dir / "result.json").write_text(json.dumps(out, indent=2))
    print(json.dumps(out, indent=2))
    return 0 if all(v for k, v in out.items() if isinstance(v, bool)) else 1


if __name__ == "__main__":
    sys.exit(main())
