"""Smoke test: boot the installed (patched) game with a test profile and check it reaches home.

    python smoke.py [--profile clean|current|<fixture dir>] [--seconds 60]

Writes restoration/runs/<timestamp>_smoke_<profile>/result.json plus the log, screenshots,
and the save the run produced. The user's real save is restored afterwards (SaveGuard).
"""
import argparse
import json
import time
from pathlib import Path

from eeh import game, ledger, logscan, paths
from eeh.saveguard import SaveGuard


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--profile", default="clean")
    ap.add_argument("--seconds", type=int, default=60)
    a = ap.parse_args()

    tag = a.profile if a.profile in ("clean", "current") else Path(a.profile).name
    run_dir = paths.RUNS / f"{time.strftime('%Y%m%d_%H%M%S')}_smoke_{tag}"
    with SaveGuard(run_dir, a.profile):
        proc = game.run(run_dir, seconds=a.seconds, shots=(15, 30, a.seconds - 3))
    log = run_dir / "output_log.txt"
    scan = logscan.scan_file(log) if log.exists() else {}

    text = log.read_text(errors="replace") if log.exists() else ""
    checks = {
        "process_stayed_alive": not proc["exited_early"],
        "log_captured": log.exists(),
        "scene_loaded": scan.get("scene_loads", 0) > 0,
        "item_database_synced": "LogInvDatabaseSync: synced" in text,
        "no_managed_exceptions": not scan.get("exceptions"),
        "no_invalid_il": not any("InvalidProgram" in e["what"] for e in scan.get("exceptions", [])),
    }
    # A first launch goes straight into the intro mission; the local server and the home
    # village are only reached by a returning profile.
    if a.profile != "clean":
        checks["local_server_installed"] = scan.get("local_server_installed", False)
        checks["reached_home_scene"] = scan.get("reached_home", False)
    result_extra = {"reshade_injected": "ReShade" in text or (paths.GAME / "d3d9.dll").exists()}
    result = {"test": "smoke.boot_to_home", "profile": a.profile, "passed": all(checks.values()),
              "checks": checks, "process": proc, "environment": result_extra, "log": scan}
    (run_dir / "result.json").write_text(json.dumps(result, indent=2))
    # Ledger: what this run proves. Boot-level evidence only.
    boot_item = "system:boot.first_launch" if a.profile == "clean" else "system:boot.returning"
    ledger.record("smoke.boot", result["passed"], [boot_item], run_dir)
    ledger.record("smoke.boot.no_steam_photon", result["passed"] and checks["scene_loaded"],
                  ["system:boot.no_steam", "system:photon.offline_mode"], run_dir,
                  notes="game booted and loaded scenes with no Steam login and dead Photon servers")
    if a.profile != "clean":
        ledger.record("smoke.local_server", checks["local_server_installed"],
                      ["system:local_server.install"], run_dir)
        ledger.record("smoke.home_scene", checks["reached_home_scene"], ["scene:HomeScene"], run_dir)
    print(json.dumps({"run": run_dir.name, "passed": result["passed"], "checks": checks,
                      "exceptions": [e["what"] for e in scan.get("exceptions", [])][:10]}, indent=2))


if __name__ == "__main__":
    main()

