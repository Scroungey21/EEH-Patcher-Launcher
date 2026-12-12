"""Save/load integrity tests: does what the game saved come back after a restart?

    python saveload.py restart | kill | reset | all | premium

restart  run scenarios/save_progress.txt (purchase + first mission finish, graceful quit), then
         boot a second game from exactly the save that run left behind (its save_after) and
         compare the state the second boot reads with the state the first run ended with.
kill     the same, but the first run is hard-killed (no quit, no flush) after its last step.
reset    eeh.saveguard.reset_save on a returning profile: backup made, save gone, the game boots
         like a first launch, and restoring the backup gives back the exact same save.
premium  (Phase 5, not part of "all") the premium earn route across a restart, with "All heroes
         available" off: scenarios/premium_earn.txt earns the Monk and gives it exp, then
         scenarios/premium_probe.txt boots run 1's save_after with the same flags: the Monk must
         be back at its fixed id 4 with run 1's exp; the Duelist and the Engineer (not earned)
         must still be absent. Two game launches.

Each compared group must have CHANGED during the first run (otherwise the restart proves
nothing and the group fails as inconclusive). Every run is under SaveGuard: the user's own
save is put back afterwards. Results go to the ledger (data/results.jsonl).
Phase 5: every run writes <game>/eeh_flags.json for its duration (eeh/flags.py; scenario runs take
their # flags: header, default custom = every switch on, as before Phase 5) and puts it back.
"""
import argparse
import json
import sys
import time
from pathlib import Path

import scenario
from eeh import flags, game, ledger, logscan, paths, saveguard
from eeh.saveguard import SaveGuard

# inventory item -> what of the snapshot it is about
GROUPS = {
    "system:save.persist_currency": ("gold", "crystal", "teeth"),
    "system:save.persist_inventory": ("common_ids", "hero.equipped_ids"),
    "system:save.persist_progress": ("finished_level", "hero.exp", "hero.level"),
}


# ========================================================================== compare ==
def pick(state: dict, fields) -> dict:
    out = {}
    for f in fields:
        if f.startswith("hero."):
            key = f[5:]
            out.update({f"hero{h['id']}.{key}": h.get(key) for h in state.get("heroes", [])})
        else:
            out[f] = state.get(f)
    return out


def unreadable(values: dict):
    return [k for k, v in values.items() if v is None or (isinstance(v, str) and v.startswith("error:"))]


def compare(start: dict, end: dict, reloaded: dict) -> dict:
    """Per group: changed during the first run, and reloaded identically after the restart."""
    groups = {}
    for item, fields in GROUPS.items():
        a, b, c = pick(start, fields), pick(end, fields), pick(reloaded, fields)
        bad = unreadable(b) + unreadable(c)
        diff = {k: {"saved": b[k], "reloaded": c.get(k)} for k in b if b[k] != c.get(k)}
        changed = sorted(k for k in b if a.get(k) != b[k])
        groups[item] = {"passed": not bad and not diff and bool(changed),
                        "changed_during_run": changed, "mismatch": diff, "unreadable": bad}
    return groups


# ====================================================================== the tests ==
def chain(first_scenario: str, test_prefix: str, credit_groups: bool):
    """(passed, evidence run dir). One ledger row per group: <test_prefix>.<group>. With
    credit_groups the row covers that group's inventory item; otherwise it is evidence only."""
    first = scenario.run(scenario.find(first_scenario))
    print(json.dumps(scenario.summary(first), indent=2))
    if not first["passed"]:
        for item in GROUPS:
            ledger.record(f"{test_prefix}.{item.split('.')[-1]}", False, [item] if credit_groups else [], Path(first["run_dir"]),
                          notes=f"first run {first['run']} failed; nothing to reload")
        return False, Path(first["run_dir"])
    probe = scenario.run(scenario.find("save_probe"), profile=str(Path(first["run_dir"]) / "save_after"))
    print(json.dumps(scenario.summary(probe), indent=2))
    groups = compare(first["states"]["before"], first["states"]["final"], probe["states"].get("boot", {}))
    report = {"first_run": first["run"], "reload_run": probe["run"], "probe_passed": probe["passed"],
              "groups": groups}
    run_dir = Path(probe["run_dir"])
    (run_dir / "saveload.json").write_text(json.dumps(report, indent=2))
    print(json.dumps(report, indent=2))
    ok = probe["passed"]
    for item, g in groups.items():
        ledger.record(f"{test_prefix}.{item.split('.')[-1]}", probe["passed"] and g["passed"],
                      [item] if credit_groups else [], run_dir,
                      notes=f"after {first['run']}: changed {len(g['changed_during_run'])}, "
                            f"mismatch {list(g['mismatch'])[:6]}, unreadable {g['unreadable'][:6]}")
        ok = ok and g["passed"]
    return ok, run_dir


def restart() -> bool:
    return chain("save_progress", "save.restart", credit_groups=True)[0]


def kill() -> bool:
    # per-group rows are evidence only (persist_* items are about a normal restart); the one
    # kill-resilience verdict says every group survived the kill
    ok, run_dir = chain("save_progress_kill", "save.kill_group", credit_groups=False)
    ledger.record("save.kill", ok, ["system:save.kill_resilience"], run_dir,
                  notes="hard kill (TerminateProcess) after purchase + mission finish; "
                        "kill timing inside a write is not controlled")
    return ok


# ===================================================================== premium (Phase 5) ==
PREMIUM_TYPES = ("Pandaren", "Duelist", "Engineer")
PREMIUM_COVERS = ["system:hero.unlock_premium", "hero:Pandaren"]   # Duelist/Engineer: EarnedNow unit tests only


def hero_of(state: dict, hero_type: str):
    found = [h for h in state.get("heroes", []) if isinstance(h, dict) and h.get("type") == hero_type]
    return found[0] if len(found) == 1 else None


def premium_compare(first_states: dict, reloaded: dict) -> dict:
    """Run 1 (before, grant_exp, end) against run 2's boot: the Monk was absent before and present at id 4 at the end
    (changed during run 1), its exp changed in run 1, and the reload shows the same id and exp; the Duelist and the
    Engineer are absent after the reload. The level is reported, not gated (HeroData may compute it lazily)."""
    before, end, grant = first_states.get("before", {}), first_states.get("end", {}), first_states.get("grant_exp", {})
    saved, back = hero_of(end, "Pandaren"), hero_of(reloaded, "Pandaren")
    checks = {
        "absent_before_run_1": hero_of(before, "Pandaren") is None,
        "present_at_id_4_after_run_1": bool(saved) and saved.get("id") == 4,
        "exp_changed_during_run_1": isinstance(grant.get("after"), int) and grant.get("after") != grant.get("before"),
        "reloaded_same_id_and_exp": bool(saved and back) and (back.get("id"), back.get("exp")) == (saved.get("id"), saved.get("exp")),
        "duelist_engineer_absent_after_reload": all(hero_of(reloaded, t) is None for t in PREMIUM_TYPES[1:])
                                                and not [h for h in reloaded.get("heroes", []) if h.get("type") in PREMIUM_TYPES[1:]],
        "earned_record_reloaded": reloaded.get("earned") == [5],
    }
    return {"passed": all(checks.values()), "checks": checks, "saved": saved, "reloaded": back,
            "level_matches": bool(saved and back) and saved.get("level") == back.get("level")}


def premium() -> bool:
    first = scenario.run(scenario.find("premium_earn"))
    print(json.dumps(scenario.summary(first), indent=2))
    if not first["passed"]:
        ledger.record("save.premium_earn", False, PREMIUM_COVERS, Path(first["run_dir"]),
                      notes=f"run 1 {first['run']} failed ({scenario.flags_note(first)}); nothing to reload")
        return False
    probe = scenario.run(scenario.find("premium_probe"), profile=str(Path(first["run_dir"]) / "save_after"),
                         flags_spec=first["flags"]["spec"])
    print(json.dumps(scenario.summary(probe), indent=2))
    report = premium_compare(first["states"], probe["states"].get("boot", {}))
    report.update({"first_run": first["run"], "reload_run": probe["run"], "probe_passed": probe["passed"],
                   "flags": first["flags"]["spec"], "hero_notice": first["states"].get("end", {}).get("hero_notice")})
    run_dir = Path(probe["run_dir"])
    (run_dir / "premium.json").write_text(json.dumps(report, indent=2))
    print(json.dumps(report, indent=2))
    ok = probe["passed"] and report["passed"]
    ledger.record("save.premium_earn", ok, PREMIUM_COVERS, run_dir,
                  notes=f"after {first['run']} ({scenario.flags_note(first)}): "
                        + ", ".join(k for k, v in report["checks"].items() if not v)
                        + f"; level matches {report['level_matches']}; notice {str(report['hero_notice'])[:80]}")
    return ok


def _reg_lines(folder: Path):
    reg = folder / "save_registry.reg"
    return sorted(l for l in reg.read_text(encoding="utf-16", errors="replace").splitlines()[1:] if l.strip()) \
        if reg.exists() else []


def _db_bytes(folder: Path):
    db = folder / "persistent" / "eeh_local.db"
    return db.read_bytes() if db.exists() else None


def reset() -> bool:
    run_dir = paths.RUNS / f"{time.strftime('%Y%m%d_%H%M%S')}_saveload_reset"
    wanted = flags.content(flags.DEFAULT)
    with SaveGuard(run_dir, str(paths.FIXTURES / "returning_l14")), flags.written(wanted):
        saveguard.export_save(run_dir / "before_reset")
        saveguard.reset_save(run_dir / "reset_backup")
        gone = {"registry_key_removed": not saveguard.key_exists(),
                "local_db_removed": not (paths.PERSISTENT / "eeh_local.db").exists()}
        had_reshade = game.RESHADE.exists()
        try:
            game.set_reshade(False)                   # same conditions as the scenario runs
            proc = game.run(run_dir, seconds=75, shots=(30, 70))
        finally:
            game.set_reshade(had_reshade)
        log_text = (run_dir / "output_log.txt").read_text(errors="replace")
        boot = logscan.scan_text(log_text)
        saveguard.import_save(run_dir / "reset_backup")
        saveguard.export_save(run_dir / "after_restore")
    checks = {**gone,
              # positive: alive at the end, a scene load ran, the item database synced (what the
              # clean-profile smoke shows; Unity 4 logs do not name the scene) ...
              "alive_after_boot": not proc["exited_early"],
              "scene_loaded": boot["scene_loads"] > 0,
              "item_database_synced": "LogInvDatabaseSync: synced" in log_text,
              # ... and none of the returning-player signature (local server, Home scene)
              "not_a_returning_boot": not boot["reached_home"] and not boot["local_server_installed"],
              "backup_has_save": bool(_reg_lines(run_dir / "reset_backup")),
              "restore_registry_identical": _reg_lines(run_dir / "after_restore") == _reg_lines(run_dir / "before_reset"),
              "restore_db_identical": _db_bytes(run_dir / "after_restore") == _db_bytes(run_dir / "before_reset")}
    ok = all(checks.values())
    (run_dir / "result.json").write_text(json.dumps({"test": "save.reset", "passed": ok, "checks": checks,
                                                     "process": proc}, indent=2))
    ledger.record("save.reset", ok, ["system:save.reset"], run_dir,
                  notes=", ".join(k for k, v in checks.items() if not v))
    print(json.dumps({"run": run_dir.name, "passed": ok, "checks": checks}, indent=2))
    return ok


# ============================================================================= main ==
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("test", choices=("restart", "kill", "reset", "all", "premium"))
    a = ap.parse_args()
    tests = {"restart": restart, "kill": kill, "reset": reset, "premium": premium}
    names = ["restart", "kill", "reset"] if a.test == "all" else [a.test]
    results = {n: tests[n]() for n in names}
    print(json.dumps(results))
    return 0 if all(results.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
