# FILE: launcher/Tests/Smoke/flags_smoke_steps.py
# WHAT: The deploy half of the Phase 5 flags smoke (the real deploy of Phase 5): the read-only fingerprint of the real install, staging, backups, runs, docs, ledger and save, the scratch copy of the game for the dry mode (with the newest real verify run copied in as the same patch-state evidence), the restoration tools run as child processes (verify_build.py, manifest.py, scenario_check.py, scenario.py, saveload.py) with the run folders they make, the deploy steps through eeh-core (patch-state, repair with its rollback point, launch-options, flags-write against the custom preset), the abort check of a game run (no driver, the switches not as written, a failed JIT self-test, a fatal type or IL exception) and the way back (rollback to the repair backup, the staging snapshot, the ledger rows and PATCH_MANIFEST.md this smoke's verify_build.py and manifest.py wrote taken out again, eeh_flags.json as found, this smoke's verify run folders moved into --work, patch-state as at the start).
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/inspection_smoke.py, launcher/Tests/Smoke/saves_smoke.py, launcher/Cli/Program.cs, launcher/Tests/FakeGame/FakeGameProgram.cs, restoration/tools/verify_build.py, restoration/tools/manifest.py, restoration/tools/scenario_check.py, restoration/tools/scenario.py, restoration/tools/saveload.py, restoration/data/patch_classes.json
# EDIT HERE: FATAL (the exception types that stop a real run), REAL_RUNS and LAUNCH_CAP (the real launches, in order), TOOL_SECONDS. Imported by launcher/Tests/Smoke/flags_smoke.py; it starts nothing on its own.

# ===== 1. SETUP: imports, settings, connections, tools =====
import json
import shutil
import subprocess
import sys
import time
from pathlib import Path

import inspection_smoke as inspection
import saves_smoke as saves

REPOSITORY = Path(__file__).resolve().parents[3]
TOOLS = REPOSITORY / "restoration" / "tools"
CLASSES = REPOSITORY / "restoration" / "data" / "patch_classes.json"
MANAGED = Path("epic_Data") / "Managed"
FLAGS_NAME, MARKER_NAME = "eeh_flags.json", "skip_tutorial.flag"
RESHADE_NAMES = ("d3d9.dll", "d3d9.dll.eeh-disabled")
FAKE_TEMPLATE = REPOSITORY / "launcher" / "Tests" / "FakeGame" / "bin" / "{0}" / "net10.0"
FAKE_FILES = ["eeh-fake-game.exe", "eeh-fake-game.dll", "eeh-fake-game.deps.json", "eeh-fake-game.runtimeconfig.json"]
STAND_IN = b"EEH flags smoke: a stand-in for ReShade's d3d9.dll proxy (scratch install only)\n"
VERIFIED = "patched_verified"
FATAL = ("InvalidProgramException", "TypeInitializationException", "MissingMethodException", "MissingFieldException", "TypeLoadException")
REAL_RUNS = [("scenario.py", "faithful_flags", 1), ("scenario.py", "custom_all_on", 1), ("saveload.py", "premium", 2),
             ("scenario.py", "mission_forest1_win", 1), ("scenario.py", "qol_off_flags", 1)]
LAUNCH_CAP = 6
TOOL_SECONDS = {"verify_build.py": 900, "manifest.py": 120, "scenario_check.py": 120, "scenario.py": 1200, "saveload.py": 2400}


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- read-only fingerprints -----
def tree_hashes(folder):
    folder = Path(folder)
    if not folder.is_dir():
        return {}
    return {path.relative_to(folder).as_posix(): inspection.hash_file(path) for path in sorted(folder.rglob("*")) if path.is_file()}


def root_files(install):
    return {name: (inspection.hash_file(install / name) if (install / name).is_file() else None) for name in (FLAGS_NAME, MARKER_NAME, *RESHADE_NAMES)}


def real_save(work, label):
    file = Path(work) / f"real_save_{label}.reg"
    exported = saves.reg("export", saves.REAL_KEY, str(file), "/y").returncode == 0
    database = saves.REAL_FOLDER / saves.DATABASE
    return {"key": exported, "lines": saves.lines_sha(file.read_text(encoding="utf-16", errors="replace")) if exported else None,
            "db": inspection.hash_file(database) if database.is_file() else None}


def real_fingerprint(work, label):
    # Read only: the real game files, the real staging and backups, the real save (its own reg.exe export into the work folder).
    restoration = REPOSITORY / "restoration"
    ledger = restoration / "data" / "results.jsonl"
    return {"managed": tree_hashes(REPOSITORY / MANAGED), "root": root_files(REPOSITORY), "staging": tree_hashes(restoration / "staging"),
            "backups": {path.name: "" for path in (restoration / "backups").iterdir()}, "runs": {path.name: "" for path in (restoration / "runs").iterdir()},
            "docs": tree_hashes(restoration / "docs"), "ledger": {"results.jsonl": inspection.hash_file(ledger) if ledger.is_file() else None},
            "save": real_save(work, label)}


def fingerprint_problems(before, after, parts):
    problems = []
    for part in parts:
        if before[part] != after[part]:
            changed = [name for name in set(before[part]) | set(after[part]) if before[part].get(name) != after[part].get(name)] if isinstance(before[part], dict) else after[part]
            problems.append(f"real {part} changed: {sorted(changed)[:6]}")
    return problems


# ----- the scratch game (dry mode) -----
def build_scratch_game(context, configuration):
    install, build = context["install"], Path(str(FAKE_TEMPLATE).format(configuration))
    (install / MANAGED).mkdir(parents=True)
    for name in FAKE_FILES:
        shutil.copy2(build / name, install / name)
    shutil.copy2(build / FAKE_FILES[0], install / "epic.exe")
    shutil.copy2(REPOSITORY / "epic_Data" / "mainData", install / "epic_Data" / "mainData")
    for file in (REPOSITORY / MANAGED).iterdir():
        if file.is_file():
            shutil.copy2(file, install / MANAGED / file.name)
    (install / RESHADE_NAMES[0]).write_bytes(STAND_IN)
    shutil.copytree(REPOSITORY / "restoration" / "staging", context["staging"])
    context["runs"].mkdir(parents=True, exist_ok=True)
    proofs = sorted(path for path in (REPOSITORY / "restoration" / "runs").glob("*_verify_build") if path.is_dir())
    if proofs:   # the same patch-state evidence as the real install: its newest verify run, copied read only
        shutil.copytree(proofs[-1], context["runs"] / proofs[-1].name)
    context["docs"].mkdir(parents=True, exist_ok=True)
    say = f"scratch game in {install}: the fake game as epic.exe, the real mainData, Managed and restoration\\staging copied (read only), a stand-in d3d9.dll"
    real = {name: value for name, value in tree_hashes(REPOSITORY / MANAGED).items() if "/" not in name}   # top-level files (not the decompiled folders)
    return inspection.say(say, [] if tree_hashes(install / MANAGED) == real else ["the Managed copy does not hash like the real one"])


# ----- the restoration tools as child processes -----
def tool(context, script, arguments):
    command = [sys.executable, "-B", str(TOOLS / script), *arguments]
    started = time.monotonic()
    finished = subprocess.run(command, cwd=str(TOOLS), env=context["environment"], capture_output=True, text=True, encoding="utf-8",
                              errors="replace", timeout=TOOL_SECONDS[script])
    logs = context["work"] / "logs"
    logs.mkdir(exist_ok=True)
    (logs / f"{len(context['tools']):02d}_{Path(script).stem}.log").write_text(
        f"{command}\nexit {finished.returncode}\n--- stdout\n{finished.stdout}\n--- stderr\n{finished.stderr}", encoding="utf-8")
    context["tools"].append(f"{script} {' '.join(arguments)}: exit {finished.returncode}, {round(time.monotonic() - started)} s")
    return finished


def runs_now(context):
    return {path.name for path in context["runs"].iterdir() if path.is_dir()} if context["runs"].is_dir() else set()


def new_runs(context, before):
    return sorted(runs_now(context) - before)


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig")) if Path(path).is_file() else None


def ledger_path(context):
    return Path(context["environment"].get("EEH_LEDGER") or REPOSITORY / "restoration" / "data" / "results.jsonl")


def ledger_rows(context):
    path = ledger_path(context)
    return [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines() if line.strip()] if path.is_file() else []


# ----- eeh-core -----
def core(context, command, arguments, expect_ok=True):
    run = inspection.run_core(context["cli"], command, arguments, context["environment"])
    context["commands"].append(command)
    return inspection.data_of(run), inspection.protocol_problems(run, expect_ok)


def patch_state(context):
    data, problems = core(context, "patch-state", {"path": str(context["install"])})
    patch = data.get("patch") or {}
    return patch.get("state"), patch.get("reason"), problems


def flag_file(context, arguments):
    data, problems = core(context, "flag-file", arguments)
    return (data.get("flagFile") or {}).get("content"), problems


def flags_now(context):
    path = context["install"] / FLAGS_NAME
    return path.read_bytes() if path.is_file() else None


# ----- the deploy steps -----
def verify_build_step(context, record):
    before, rows = runs_now(context), len(ledger_rows(context))
    finished = tool(context, "verify_build.py", [] if record else ["--no-record"])
    made = [name for name in new_runs(context, before) if name.endswith("_verify_build")]
    context.setdefault("own_runs", []).extend(made)
    result = read_json(context["runs"] / made[-1] / "result.json") if made else None
    if result is None:
        return inspection.say("verify_build.py", [f"no verify_build result.json (exit {finished.returncode}): {finished.stderr[-300:]}"])
    needed = ["patcher_build", "helper_build", "patcher_ran", "il_valid", "flag_sites"] + (["patched_matches_live", "helper_matches_live"] if record else [])
    problems = [f"verify_build.py: {key} is {result.get(key)}" for key in needed if result.get(key) is not True]
    problems += [] if (result.get("ledger") == "recorded") is record else [f"verify_build.py: ledger is {result.get('ledger')!r}, expected recorded {record}"]
    added = ledger_rows(context)[rows:]
    problems += flag_site_problems(context, added) if record else ([f"--no-record wrote {len(added)} ledger rows"] if added else [])
    context["verify"][("recorded" if record else "before_deploy")] = {key: result.get(key) for key in ("patched_matches_live", "helper_matches_live", "flag_sites", "patches")}
    label = "after the deploy, recorded" if record else "before the deploy, --no-record (fresh patch vs the old live DLL, for the record only)"
    return inspection.say(f"verify_build.py {label}: matches live {result.get('patched_matches_live')}, flag sites {result.get('flag_sites')}, {result.get('patches')}", problems)


def flag_site_problems(context, added):
    classes = json.loads(CLASSES.read_text(encoding="utf-8-sig"))
    report = read_json(context["staging"] / "patch_report.json") or {}
    names = {patch.get("name") for patch in report.get("patches") or []}
    wanted = {f"patch:{name}" for name, entry in classes.items() if name in names and entry.get("toggle") is True}
    found = {item: row["passed"] for row in added if row["test"] == "static.flag_sites" for item in row["covers"]}
    problems = [f"static.flag_sites: no passing row for {item}" for item in sorted(wanted) if found.get(item) is not True]
    context["flag_site_items"] = len(found)
    return problems + ([] if len(wanted) == 9 else [f"{len(wanted)} switchable patch ids in the report, expected 9"])


def repair_step(context):
    data, problems = core(context, "repair", {"path": str(context["install"])})
    operation = data.get("operation") or {}
    context["rollback"] = (operation.get("backup") or {}).get("id") if operation.get("changed") else None
    if (data.get("patch") or {}).get("state") != VERIFIED or (operation.get("changed") and not context["rollback"]):
        problems.append(f"repair: state {(data.get('patch') or {}).get('state')}, changed {operation.get('changed')}, backup {context['rollback']}")
    helper = context["install"] / MANAGED / "EEHOffline.dll"
    shipped = context["cli"].parent / "Patcher" / "Helper" / "EEHOffline.dll"
    if not helper.is_file() or inspection.hash_file(helper) != inspection.hash_file(shipped):
        problems.append("repair: the live helper is not the shipped helper")
    return inspection.say(f"repair (the deploy): {VERIFIED}, the shipped helper {inspection.hash_file(shipped)[:16]} live, rollback point {context['rollback']}", problems)


def options_step(context):
    data, problems = core(context, "launch-options", {"path": str(context["install"])})
    options = data.get("options") or {}
    if not options.get("flagsSupported"):
        problems.append(f"launch-options: flagsSupported {options.get('flagsSupported')} ({options.get('flagsReason')})")
    return inspection.say(f"launch-options: switches usable, mode {options.get('mode')}", problems)


def flags_write_step(context):
    custom, problems = flag_file(context, {"preset": "custom"})
    data, more = core(context, "flags-write", {"path": str(context["install"])})
    written = flags_now(context)
    if not custom or written is None or written.decode("utf-8") != custom:
        problems.append(f"flags-write: {FLAGS_NAME} is {written[:80] if written else None!r}, not the custom preset (Main, every switch on)")
    context["deployed_flags"] = written
    return inspection.say(f"flags-write: {FLAGS_NAME} = Main's map, every switch on ({len(custom or '')} bytes)", problems + more)


def tool_step(context, script, label, check=None):
    finished = tool(context, script, [])
    problems = [] if finished.returncode == 0 else [f"{script}: exit {finished.returncode}: {(finished.stdout + finished.stderr)[-400:]}"]
    return inspection.say(label, problems + (check() if check and not problems else []))


def manifest_check(context):
    text = (context["docs"] / "PATCH_MANIFEST.md").read_text(encoding="utf-8") if (context["docs"] / "PATCH_MANIFEST.md").is_file() else ""
    wanted = ["## Helper switches (not patches)", "| GrantAreaClearPotions |", "| SwapResourcesForPackage |", "hosts switch"]
    return [f"PATCH_MANIFEST.md lacks {piece!r}" for piece in wanted if piece not in text]


# ----- a game run: the abort check -----
def run_problems(run_dir):
    result = read_json(run_dir / "result.json")
    if result is None:
        return [f"{run_dir.name}: no result.json"]
    log = (run_dir / "output_log.txt").read_text(errors="replace") if (run_dir / "output_log.txt").is_file() else ""
    checks, states = result.get("checks") or {}, result.get("states") or {}
    problems = [] if checks.get("driver_started") else [f"{run_dir.name}: the test driver never started"]
    problems += [] if checks.get("flags_as_written") else [f"{run_dir.name}: switches not as written: {(result.get('flags') or {}).get('evidence_check')}"]
    jit = states.get("jit_selftest")
    problems += [] if jit is None or (isinstance(jit, dict) and jit.get("ok") is True) else [f"{run_dir.name}: JIT self-test {jit}"]
    return problems + [f"{run_dir.name}: {name} in the log" for name in FATAL if name in log]


def real_run_step(context, script, name, launches):
    if context["launches"] + launches > LAUNCH_CAP:
        return [f"{name}: {launches} more launches would pass the cap of {LAUNCH_CAP}"], []
    before = runs_now(context)
    finished = tool(context, script, [name, "--reshade", "keep"] if script == "scenario.py" else [name])
    made = [run for run in new_runs(context, before) if "_scn_" in run]
    context["launches"] += len(made)
    aborts = [problem for run in made for problem in run_problems(context["runs"] / run)] + ([] if made else [f"{name}: no game run was made"])
    failed = [] if finished.returncode == 0 else [f"{name}: exit {finished.returncode} (runs {', '.join(made)})"]
    context["results"].append(f"{name}: exit {finished.returncode}, {len(made)} launch(es) {made}")
    inspection.say(f"{script} {name}: {len(made)} launch(es), abort check", aborts + failed)
    return aborts, failed


# ----- the way back -----
def snapshot_staging(context):
    # Before the deploy: the staging tree, and the ledger and PATCH_MANIFEST.md that verify_build.py and manifest.py will write to.
    shutil.copytree(context["staging"], context["work"] / "staging_before")
    context["staging_before"] = tree_hashes(context["staging"])
    context["records_found"] = {path: (path.read_bytes() if path.is_file() else None) for path in (ledger_path(context), context["docs"] / "PATCH_MANIFEST.md")}


def restore_records(context):
    # The ledger rows and the manifest written for a build the way back rolls away are taken out again (their text kept in --work as
    # rolled_back_<name>); a ledger that no longer starts with the rows found at the start is left as it is and reported.
    problems = []
    for path, found in context.get("records_found", {}).items():
        now = path.read_bytes() if path.is_file() else None
        if now == found:
            continue
        (context["work"] / ("rolled_back_" + path.name)).write_bytes(now or b"")
        if found is not None and path.suffix == ".jsonl" and not (now or b"").startswith(found):
            problems.append(f"{path.name} no longer starts with the rows found at the start; left as it is")
        elif found is None:
            path.unlink()
        else:
            path.write_bytes(found)
    return problems


def restore_staging(context):
    if tree_hashes(context["staging"]) == context["staging_before"]:
        return []
    shutil.rmtree(context["staging"])
    shutil.copytree(context["work"] / "staging_before", context["staging"])
    return [] if tree_hashes(context["staging"]) == context["staging_before"] else ["the staging snapshot could not be put back"]


def put_flags_back(context):
    path, found = context["install"] / FLAGS_NAME, context["flags_found"]
    if found is None:
        path.unlink(missing_ok=True)
    else:
        path.write_bytes(found)
    return [] if flags_now(context) == found else [f"{FLAGS_NAME} could not be put back as found"]


def move_own_runs(context):
    # This smoke's verify_build run folders are patch-state evidence for the deployed DLL; on the way back they move into --work (kept, not deleted).
    moved = context["work"] / "runs_moved"
    for name in context.get("own_runs", []):
        if (context["runs"] / name).is_dir():
            moved.mkdir(exist_ok=True)
            shutil.move(str(context["runs"] / name), str(moved / name))
    return [f"{name} is still in {context['runs']}" for name in context.get("own_runs", []) if (context["runs"] / name).exists()]


def way_back(context):
    # The abort path (and the dry mode's rehearsal of it): the files before the deploy, the staging before verify_build, the switch file as found.
    problems = []
    if context.get("rollback"):
        data, problems = core(context, "rollback", {"path": str(context["install"]), "backup": context["rollback"]})
    problems += restore_staging(context) + restore_records(context) + put_flags_back(context) + move_own_runs(context)
    state, reason, more = patch_state(context)
    problems += more + ([] if state == context["preflight_state"] else [f"patch-state is {state} ({reason}), at the start {context['preflight_state']}"])
    return inspection.say(f"way back: rollback to {context.get('rollback')}, the staging snapshot, the ledger and PATCH_MANIFEST.md as found, "
                          f"{FLAGS_NAME} as found, patch-state {state} as at the start", problems)


# ===== 3. RUN: what executes when this file is used =====
# (none: imported by launcher/Tests/Smoke/flags_smoke.py)
