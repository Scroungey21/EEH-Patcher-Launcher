# FILE: launcher/Tests/Smoke/flags_smoke.py
# WHAT: The Phase 5 flags smoke (the real deploy and runs of Phase 5, the same discipline as play_smoke.py). --real: the preflight (no epic.exe, the active profile is Main with every switch on, the save exported into --before-copy with its hashes printed, restoration\staging snapshotted, patch-state recorded), verify_build.py --no-record, eeh-core repair as the deploy (its backup is the rollback point), flags-write of Main's all-on eeh_flags.json, verify_build.py recorded, manifest.py, ReShade set aside through graphics-set, then the game runs in order (faithful_flags, custom_all_on, the two-launch premium chain, mission_forest1_win, qol_off_flags; at most six launches), each followed by the abort check (on abort: rollback, the staging snapshot, the ledger rows and PATCH_MANIFEST.md written for the rolled-back build taken out again, the switch file as found); it ends by putting ReShade and the save back and records one ledger row. Dry mode (no --real): the same deploy on a scratch copy of the game folder (the fake game as epic.exe, the patch applied by the shipped patcher into the copy), no game launch, the harness's own checks (scenario_check.py, the flags.written mechanics, the abort check on four made-up run folders) and a rehearsal of the way back (this smoke's verify run folders moved into --work); the real install and save are only read, and must end identical.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/flags_smoke_steps.py, launcher/Tests/Smoke/inspection_smoke.py, launcher/Tests/Smoke/saves_smoke.py, launcher/Cli/Program.cs, restoration/tools/eeh/flags.py, restoration/tools/eeh/ledger.py
# EDIT HERE: TEST_ID and COVERS; the dry steps are dry_steps, the real ones deploy_steps and real_sequence (the runs are REAL_RUNS in flags_smoke_steps.py).
#   Run:  python -B launcher/Tests/Smoke/flags_smoke.py --work <new empty folder> [--configuration Release|Debug]
#         (dry: EEH_SAVE_KEY under HKCU\Software\EEHRestorationTest\ and EEH_SAVE_FOLDER set; the smoke points EEH_GAME_DIR, EEH_STAGING_DIR, EEH_RUNS_DIR,
#         EEH_DOCS_DIR, EEH_LEDGER, EEH_DATA_FOLDER and EEH_CORE into --work itself; nothing is recorded)
#         python -B launcher/Tests/Smoke/flags_smoke.py --real --work <new empty folder> --before-copy <new folder>   (DEPLOYS to the real install and starts the REAL
#         epic.exe up to six times: only in the plan's Integrate stage; no EEH_* override set, the launcher's own data folder)

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import importlib
import json
import os
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import flags_smoke_steps as steps
import inspection_smoke as inspection
import saves_smoke as saves

TEST_ID = "launcher.phase5.flags_deploy"
COVERS = ["system:modding.launcher"]
OVERRIDES = ("EEH_GAME_DIR", "EEH_STAGING_DIR", "EEH_RUNS_DIR", "EEH_DOCS_DIR", "EEH_LEDGER", "EEH_DATA_FOLDER", "EEH_CORE")
CLI_TEMPLATE = steps.REPOSITORY / "launcher" / "Cli" / "bin" / "{0}" / "net10.0" / "eeh-core.exe"


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- guards and the context -----
def guard(options):
    found = [name for name in OVERRIDES if os.environ.get(name)]
    key, folder = os.environ.get("EEH_SAVE_KEY"), os.environ.get("EEH_SAVE_FOLDER")
    if found:
        saves.refuse(f"{', '.join(found)} set: the smoke sets its own (dry) or uses the real folders (--real).")
    if options.real and (key or folder or not options.before_copy):
        saves.refuse("--real uses the real save: unset EEH_SAVE_KEY and EEH_SAVE_FOLDER and give --before-copy.")
    if not options.real and (not key or not folder or not saves.short_key(key).startswith(saves.SCRATCH_ROOT)):
        saves.refuse(f"dry mode: EEH_SAVE_KEY must lie under {saves.SCRATCH_ROOT} and EEH_SAVE_FOLDER must be set.")
    if options.work.exists() and any(options.work.iterdir()):
        saves.refuse(f"--work {options.work} is not new or empty.")
    if inspection.game_is_running():
        saves.refuse("epic.exe is running: close the game first.")
    if not options.cli.is_file() or not (options.real or Path(str(steps.FAKE_TEMPLATE).format(options.configuration)).is_dir()):
        saves.refuse(f"{options.cli} or the fake game is not built: run dotnet build launcher/Launcher.slnx -c {options.configuration}")


def make_context(options):
    work = options.work
    install = steps.REPOSITORY if options.real else work / "game"
    restoration = install / "restoration"
    folders = {"EEH_GAME_DIR": install, "EEH_STAGING_DIR": restoration / "staging", "EEH_RUNS_DIR": restoration / "runs",
               "EEH_DOCS_DIR": (restoration / "docs") if options.real else work / "docs", "EEH_LEDGER": work / "results.jsonl",
               "EEH_DATA_FOLDER": work / "data", "EEH_CORE": options.cli}
    environment = dict(os.environ) if options.real else dict(os.environ, **{name: str(value) for name, value in folders.items()})
    return {"real": options.real, "work": work, "install": install, "staging": folders["EEH_STAGING_DIR"], "runs": folders["EEH_RUNS_DIR"],
            "docs": folders["EEH_DOCS_DIR"], "cli": options.cli, "environment": environment, "tools": [], "commands": [], "results": [],
            "verify": {}, "launches": 0, "rollback": None, "key": saves.REAL_KEY, "folder": saves.REAL_FOLDER, "before_copy": options.before_copy}


def preflight(context):
    # Before any write: the switch file and the Managed files as found, patch-state, and Main (the active profile) is every switch on.
    context["flags_found"] = steps.flags_now(context)
    context["managed_start"] = steps.tree_hashes(context["install"] / steps.MANAGED)
    context["preflight_state"], reason, problems = steps.patch_state(context)
    active, more = steps.flag_file(context, {})
    custom, more2 = steps.flag_file(context, {"preset": "custom"})
    problems += more + more2 + ([] if active and active == custom else ["the active profile is not Main with every switch on (its flag-file is not the custom preset)"])
    if problems:
        saves.refuse(f"preflight: {problems}: nothing was written.")
    print(f"preflight: patch-state {context['preflight_state']} ({reason}); {steps.FLAGS_NAME} {'absent' if context['flags_found'] is None else 'present'}; "
          f"{len(context['managed_start'])} Managed files; the active profile is Main, every switch on")


# ----- the harness's own checks (dry mode) -----
def harness_flags(context):
    # eeh/flags.py imported in this process with the scratch folders (eeh/paths.py reads them once at import), refused if it would name the real game.
    for name in OVERRIDES:
        os.environ[name] = context["environment"][name]
    sys.path.insert(0, str(steps.TOOLS))
    module = importlib.import_module("eeh.flags")
    if Path(module.paths.GAME).resolve() != context["install"].resolve() or Path(module.paths.RUNS).resolve() != context["runs"].resolve():
        saves.refuse(f"eeh.flags points at {module.paths.GAME}, not the scratch game: nothing was written.")
    return module


def mechanics_step(context):
    flags = harness_flags(context)
    deployed, problems = flags.read_now(), []
    wanted = flags.content("faithful-gameplay")
    with flags.written(wanted) as used:
        inside = flags.read_now() == wanted["bytes"] and flags.SIDECAR.is_file()
    problems += [] if inside and used["restored"] and flags.read_now() == deployed and not flags.SIDECAR.exists() else [f"written(faithful-gameplay): inside {inside}, after {used}"]
    with flags.written(flags.content("none")) as used:
        absent = flags.read_now() is None
    problems += [] if absent and flags.read_now() == deployed else [f"written(none): absent inside {absent}, after {used}"]
    flags.SIDECAR.write_text(json.dumps({"existed": True, "hex": deployed.hex()}), encoding="utf-8")
    flags.put(b"{\"interrupted\": true}\n")
    recovered = flags.recover()
    problems += [] if recovered and flags.read_now() == deployed and not flags.SIDECAR.exists() else ["recover() did not put the deployed bytes back after an interrupted run"]
    return inspection.say("eeh/flags.py on the scratch game: written() puts the preset in and the deployed file back (also for none), recover() after an interrupted run", problems)


def abort_check_step(context):
    # steps.run_problems on made-up run folders in --work (no launch): a clean run passes; no [EEHFlags] line, a failed JIT self-test, a fatal IL exception abort.
    clean = {"checks": {"driver_started": True, "flags_as_written": True}, "states": {"jit_selftest": {"ok": True}}, "flags": {"evidence_check": "state loaded"}}
    cases = {"clean": (clean, "[EEHTest] driver started", False),
             "no_flags_line": (dict(clean, checks={"driver_started": True, "flags_as_written": False}, flags={"evidence_check": "0 [EEHFlags] lines"}), "", True),
             "jit_failed": (dict(clean, states={"jit_selftest": {"ok": False, "error": "made up"}}), "", True),
             "invalid_program": (clean, "System.InvalidProgramException: Invalid IL code in AccountState:AddExp", True)}
    problems = []
    for name, (result, log, aborts) in cases.items():
        folder = context["work"] / "abort_check" / name
        folder.mkdir(parents=True)
        (folder / "result.json").write_text(json.dumps(result), encoding="utf-8")
        (folder / "output_log.txt").write_text(log, encoding="utf-8")
        found = steps.run_problems(folder)
        problems += [] if bool(found) is aborts else [f"abort check on {name}: {found or 'no abort'}, expected {'an abort' if aborts else 'none'}"]
    return inspection.say("abort check on four made-up runs: clean passes; no switch line, a failed JIT self-test, InvalidProgramException abort", problems)


def rehearsal_step(context):
    problems = steps.way_back(context)
    now = steps.tree_hashes(context["install"] / steps.MANAGED)
    problems += [] if now == context["managed_start"] else [f"Managed after the way back differs: {sorted(k for k in now if now[k] != context['managed_start'].get(k))}"]
    return inspection.say("abort rehearsal: the scratch game is back to the files found at the start", problems)


def dry_steps(context, configuration):
    return [lambda: steps.build_scratch_game(context, configuration),
            lambda: preflight(context) or [],
            lambda: steps.snapshot_staging(context) or [],
            *deploy_steps(context),
            lambda: steps.tool_step(context, "scenario_check.py", "scenario_check.py: lint, the flag-map model and the premium chain (offline)"),
            lambda: mechanics_step(context),
            lambda: abort_check_step(context),
            lambda: rehearsal_step(context)]


# ----- the deploy and the real runs -----
def deploy_steps(context):
    return [lambda: steps.verify_build_step(context, False),
            lambda: steps.repair_step(context),
            lambda: steps.options_step(context),
            lambda: steps.flags_write_step(context),
            lambda: steps.verify_build_step(context, True),
            lambda: steps.tool_step(context, "manifest.py", "manifest.py: PATCH_MANIFEST.md with the helper switches", lambda: steps.manifest_check(context))]


def run_list(step_list):
    for step in step_list:
        problems = step()
        if problems:
            return problems
    return []


def reshade(context, on):
    data, problems = steps.core(context, "graphics-set", {"path": str(context["install"]), "reshade": on})
    return inspection.say(f"graphics-set: ReShade {'on' if on else 'set aside'}", problems)


def real_sequence(context):
    problems = run_list(deploy_steps(context))
    if problems:
        context["aborted"] = True
        return ["ABORT (deploy): " + "; ".join(problems)] + steps.way_back(context)
    context["reshade_on"] = (context["install"] / steps.RESHADE_NAMES[0]).is_file()
    failures = reshade(context, False) if context["reshade_on"] else []
    for script, name, launches in steps.REAL_RUNS:
        aborts, failed = steps.real_run_step(context, script, name, launches)
        if aborts:
            context["aborted"] = True
            return failures + ["ABORT (" + name + "): " + "; ".join(aborts)] + steps.way_back(context)
        failures += failed
    return failures


def real_end(context):
    problems = reshade(context, True) if context.get("reshade_on") else []
    problems += saves.put_back(context)
    found = steps.flags_now(context)
    if not context.get("aborted") and context.get("deployed_flags") and found != context["deployed_flags"]:
        problems.append(f"{steps.FLAGS_NAME} did not end as Main's deployed file")
    return inspection.say("end: ReShade as found, the save identical to the before copy, Main's eeh_flags.json kept", problems)


def real_run(context):
    saves.take_before_copy(context, context["before_copy"])
    preflight(context)
    steps.snapshot_staging(context)
    problems = ["the run did not finish"]
    try:
        problems = real_sequence(context)
    except Exception as problem:
        context["aborted"] = True
        problems = [f"the run stopped: {problem!r}"] + steps.way_back(context)
    finally:
        problems += real_end(context)
    return problems


# ----- the verdict -----
def record_result(passed, notes):
    sys.path.insert(0, str(steps.TOOLS))
    return importlib.import_module("eeh.ledger").record(TEST_ID, passed, COVERS if passed else [], None, notes)


def finish(context, problems):
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    where = "the real install (deployed)" if context["real"] else "a scratch copy of the game (dry, no launch)"
    notes = (f"flags smoke on {where}: verify {context['verify']}, rollback point {context['rollback']}, {context['launches']} launches; "
             f"{'; '.join(context['results'] or context['tools'])}" + ("" if passed else " FAILED: " + " | ".join(problems)))[:2000]
    print(notes)
    if not context["real"]:
        print("dry mode: the ledger was not written")
        return 0 if passed else 1
    print("ledger row: " + json.dumps(record_result(passed, notes)))
    return 0 if passed else 1


def dry_run(context, configuration):
    before = steps.real_fingerprint(context["work"], "before")
    problems = ["the run did not finish"]
    try:
        problems = run_list(dry_steps(context, configuration))
    except Exception as problem:
        problems = [f"the run stopped: {problem!r}"]
    after = steps.real_fingerprint(context["work"], "after")
    end = steps.fingerprint_problems(before, after, ("managed", "root", "staging", "backups", "runs", "docs", "ledger", "save"))
    return problems + inspection.say("end: the real Managed files, root files, staging, backups, runs, docs, ledger and save read identical before and after", end)


def main():
    parser = argparse.ArgumentParser(description="Phase 5 flags smoke: dry (scratch copy, no launch) or --real (deploy and the Stage 5 game runs).")
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--before-copy", type=Path)
    parser.add_argument("--configuration", choices=("Release", "Debug"), default="Release")
    parser.add_argument("--real", action="store_true")
    options = parser.parse_args()
    options.work = options.work.resolve()
    options.cli = Path(str(CLI_TEMPLATE).format(options.configuration))
    guard(options)
    options.work.mkdir(parents=True, exist_ok=True)
    context = make_context(options)
    problems = real_run(context) if options.real else dry_run(context, options.configuration)
    return finish(context, problems)


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())
