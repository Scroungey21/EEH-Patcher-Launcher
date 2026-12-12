"""Smoke test: boot the installed (patched) game with a test profile and check it reaches home.

    python smoke.py [--profile clean|current|<fixture dir>] [--seconds 60] [--flags <spec>]

Writes restoration/runs/<timestamp>_smoke_<profile>/result.json plus the log, screenshots,
and the save the run produced. The user's real save is restored afterwards (SaveGuard).
Phase 5: <game>/eeh_flags.json holds --flags (default custom: every switch on, as before Phase 5)
while the game runs and is put back afterwards (eeh/flags.py); the helper's [EEHFlags] line is kept.
"""
import argparse
import json
import time
from pathlib import Path

from eeh import flags, game, ledger, logscan, paths
from eeh.saveguard import SaveGuard


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--profile", default="clean")
    ap.add_argument("--seconds", type=int, default=60)
    ap.add_argument("--reshade", choices=("on", "off"), default="off")
    ap.add_argument("--flags", default=flags.DEFAULT, help="eeh_flags.json for the run (see eeh/flags.py)")
    a = ap.parse_args()
    wanted = flags.content(a.flags)

    profile = a.profile
    if profile not in ("clean", "current") and not Path(profile).exists():
        profile = str(paths.FIXTURES / profile)          # named fixture, e.g. returning_l14
    tag = a.profile if a.profile in ("clean", "current") else Path(profile).name
    run_dir = paths.RUNS / f"{time.strftime('%Y%m%d_%H%M%S')}_smoke_{tag}"
    had_reshade = game.RESHADE.exists()
    try:
        with SaveGuard(run_dir, profile), flags.written(wanted) as used:
            game.set_reshade(a.reshade == "on")      # faithful baseline by default
            proc = game.run(run_dir, seconds=a.seconds, shots=(15, 30, a.seconds - 3))
            proc["reshade"] = game.RESHADE.exists()
    finally:
        game.set_reshade(had_reshade)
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
              "checks": checks, "process": proc, "environment": result_extra, "log": scan,
              "flags": dict(used, evidence_check=flags.matches(used, scan.get("flags", []))[1])}
    (run_dir / "result.json").write_text(json.dumps(result, indent=2))
    # Ledger: what this run proves. Boot-level evidence only.
    boot_item = "system:boot.first_launch" if a.profile == "clean" else "system:boot.returning"
    ledger.record("smoke.boot", result["passed"], [boot_item], run_dir)
    # Offline claims need positive evidence, not just "it booted".
    if not proc["steam_running"]:
        ledger.record("smoke.offline.no_steam", result["passed"], ["system:boot.no_steam"], run_dir,
                      notes="steam.exe not running during the run")
    ledger.record("smoke.offline.no_network", result["passed"] and not proc["remote_connections"],
                  ["system:photon.offline_mode"], run_dir,
                  notes="remote connections: " + (", ".join(proc["remote_connections"]) or "none"))
    if a.profile != "clean":
        ledger.record("smoke.local_server", checks["local_server_installed"],
                      ["system:local_server.install"], run_dir)
        ledger.record("smoke.home_scene", checks["reached_home_scene"], ["scene:HomeScene"], run_dir)
    print(json.dumps({"run": run_dir.name, "passed": result["passed"], "checks": checks,
                      "exceptions": [e["what"] for e in scan.get("exceptions", [])][:10]}, indent=2))


if __name__ == "__main__":
    main()

