"""Regression test: the shipped patch is exactly what the sources produce.

    python verify_build.py

1. Build patcher + local-server helper from source.
2. Patch the pristine Assembly-CSharp.dll.orig into staging (never the live file).
3. Patched assembly must be byte-identical to the live one; helper must decompile identically.
4. Every patch must report 'applied' (changed IL); IL validation must pass.
Results go to data/results.jsonl. Static checks only: they prove the patch is reproducible
and applies, NOT that the gameplay it targets works (that is the job of gameplay tests).
"""
import hashlib
import json
import shutil
import subprocess
import sys
import time

from eeh import ledger, paths

STAGING = paths.STAGING


def sh(cmd, **kw):
    r = subprocess.run(cmd, capture_output=True, text=True, **kw)
    return r.returncode, r.stdout + r.stderr


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    run_dir = paths.RUNS / f"{time.strftime('%Y%m%d_%H%M%S')}_verify_build"
    run_dir.mkdir(parents=True)
    STAGING.mkdir(exist_ok=True)
    out = {}

    rc, log = sh(["dotnet", "build", str(paths.GAME / "patcher/IlPatcher/IlPatcher.csproj"), "-c", "Release",
                  "-o", str(STAGING / "patcher-bin"), "-nologo", "-v", "q"])
    out["patcher_build"] = rc == 0
    rc2, log2 = sh(["dotnet", "build", str(paths.GAME / "OfflineHelper/EEHOffline.csproj"), "-c", "Release",
                    "-o", str(STAGING / "helper-bin"), "-nologo", "-v", "q"])
    out["helper_build"] = rc2 == 0
    (run_dir / "build.log").write_text(log + "\n----\n" + log2)

    staged = STAGING / "Assembly-CSharp.dll"
    report = STAGING / "patch_report.json"
    rc3, plog = sh([str(STAGING / "patcher-bin/IlPatcher.exe"), str(paths.ORIG_DLL), str(staged),
                    "--report", str(report)])
    (run_dir / "patcher.log").write_text(plog)
    shutil.copy2(report, run_dir / "patch_report.json") if report.exists() else None
    out["patcher_ran"] = rc3 == 0
    out["il_valid"] = "[validate] all branch/switch/handler targets present" in plog
    out["patched_matches_live"] = staged.exists() and sha(staged) == sha(paths.LIVE_DLL)

    # helper: compare decompiled text (build path is embedded in the binary, so bytes differ)
    d = STAGING / "ildiff"
    shutil.rmtree(d, ignore_errors=True)
    sh(["ilspycmd", str(STAGING / "helper-bin/EEHOffline.dll"), "-o", str(d / "built")])
    sh(["ilspycmd", str(paths.LIVE_HELPER), "-o", str(d / "live")])
    strip = lambda p: "\n".join(l for l in p.read_text().splitlines() if "AssemblyInformationalVersion" not in l)
    try:
        out["helper_matches_live"] = strip(d / "built/EEHOffline.decompiled.cs") == strip(d / "live/EEHOffline.decompiled.cs")
    except FileNotFoundError:
        out["helper_matches_live"] = False

    patches = json.loads(report.read_text())["patches"] if report.exists() else []
    for p in patches:
        ledger.record("static.patch_applies", p["status"] == "applied", [f"patch:{p['name']}"], run_dir,
                      notes=p["status"] if p["status"] != "applied" else "")
    ledger.record("static.patcher_reproducible", out["patched_matches_live"],
                  ["system:regression.patcher_reproducible"], run_dir)
    ledger.record("static.helper_reproducible", out["helper_matches_live"],
                  ["system:regression.helper_reproducible"], run_dir)
    ledger.record("static.il_validation", out["il_valid"], ["system:regression.il_valid"], run_dir)

    out["patches"] = {s: sum(1 for p in patches if p["status"] == s) for s in ("applied", "no-op", "failed")}
    (run_dir / "result.json").write_text(json.dumps(out, indent=2))
    print(json.dumps(out, indent=2))
    return 0 if all(v for k, v in out.items() if isinstance(v, bool)) else 1


if __name__ == "__main__":
    sys.exit(main())
