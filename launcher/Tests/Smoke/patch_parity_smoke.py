# FILE: launcher/Tests/Smoke/patch_parity_smoke.py
# WHAT: The Phase 2 handover parity test (BUILD_PROMPT 8, step 2): runs the old and the new restoration/tools deploy.py and verify_build.py side by side in scratch copies, compares deployed DLL hashes, printed lines, backup contents and layout, verify verdicts, patch counts and ledger rows, proves the real install and restoration folder did not change, then records one row in the test ledger.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/inspection_smoke.py, restoration/tools/deploy.py, restoration/tools/verify_build.py, restoration/tools/eeh/core.py, restoration/tools/eeh/ledger.py
# EDIT HERE: the mapping checks in second_deploy_problems and rollback_problems are the logged differences of the handover (launcher/DECISIONS.md); TEST_ID names the ledger row.
#   Run:  python -B launcher/Tests/Smoke/patch_parity_smoke.py --old-tools <folder> --new-tools <folder> --work <empty scratch folder> [--no-record]
#   Each side gets its own copy of the tools, of restoration/staging and (for deploy) of the game files, so deploy.py writes only scratch folders. verify_build.py runs with
#   EEH_GAME_DIR = the real install: it reads the .orig, the live DLL and helper, builds the repository's patcher/ and OfflineHelper/ (their bin/obj) into the side's staging,
#   and writes the side's runs and ledger. The new side uses EEH_CORE = the Release eeh-core and EEH_DATA_FOLDER = the side's data folder. Needs ilspycmd for the old side.

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import importlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
from pathlib import Path

sys.dont_write_bytecode = True
import inspection_smoke as inspection

REPOSITORY = Path(__file__).resolve().parents[3]
TEST_ID = "launcher.phase2.parity_patch_lifecycle"
START_BACKUP = REPOSITORY / "restoration" / "backups" / "live_20261205_185330"
DEFAULT_CLI = REPOSITORY / "launcher" / "Cli" / "bin" / "Release" / "net10.0" / "eeh-core.exe"
MANAGED = Path("epic_Data") / "Managed"
PATCH_NAMES = ["Assembly-CSharp.dll", "EEHOffline.dll"]
SIDES = ("old", "new")
OWN_VARIABLES = ("EEH_GAME_DIR", "EEH_DATA_FOLDER", "EEH_CORE")
DEPLOY_FOLDER = re.compile(r"^live_\d{8}_\d{6}$")
TOOL_TIMEOUT_SECONDS = 900


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- scratch sides: tools, staging, game files and environment per side -----
def hash_or_none(path):
    return inspection.hash_file(path) if path.is_file() else None


def short(value):
    return value[:16].lower() if value else "absent"


def folder_files(folder):
    return {name: hash_or_none(Path(folder) / name) for name in PATCH_NAMES}


def managed_hashes(game):
    return folder_files(game / MANAGED)


def copy_tools(source, target):
    shutil.copytree(source, target, ignore=shutil.ignore_patterns("__pycache__", "re-agent.yaml"))


def make_game(install, game, start_backup):
    (game / MANAGED).mkdir(parents=True)
    shutil.copy2(install / "epic.exe", game / "epic.exe")
    shutil.copy2(install / "epic_Data" / "mainData", game / "epic_Data" / "mainData")
    for path in (install / MANAGED).iterdir():
        if path.is_file():
            shutil.copy2(path, game / MANAGED / path.name)
    for name in PATCH_NAMES:
        shutil.copy2(start_backup / name, game / MANAGED / name)


def environment_for(side, game, data, cli):
    environment = {key: value for key, value in os.environ.items() if key not in OWN_VARIABLES}
    environment.update(EEH_GAME_DIR=str(game), EEH_DATA_FOLDER=str(data), PYTHONDONTWRITEBYTECODE="1")
    if side == "new":
        environment["EEH_CORE"] = str(cli)
    return environment


def prepare_side(side, tools, options):
    root = options.work / side
    game, verify_restoration, data = root / "deploy" / "game", root / "verify" / "restoration", root / "data"
    make_game(options.install, game, options.start_backup)
    for restoration in (game / "restoration", verify_restoration):
        copy_tools(tools, restoration / "tools")
        shutil.copytree(options.install / "restoration" / "staging", restoration / "staging")
    data.mkdir()
    return {"game": game, "deploy_tools": game / "restoration" / "tools", "verify_tools": verify_restoration / "tools", "data": data,
            "deploy_env": environment_for(side, game, data, options.cli), "verify_env": environment_for(side, options.install, data, options.cli)}


# ----- running a tool and proving where it writes -----
def run_tool(tools, script, arguments, environment):
    started = time.monotonic()
    finished = subprocess.run([sys.executable, "-B", str(tools / script)] + arguments, cwd=tools, env=environment,
                              capture_output=True, text=True, encoding="utf-8", timeout=TOOL_TIMEOUT_SECONDS)
    lines = [text.strip() for text in finished.stdout.splitlines() if text.strip()]
    return {"script": script, "lines": lines, "stderr": finished.stderr.strip(), "exit": finished.returncode, "seconds": round(time.monotonic() - started, 1)}


def is_inside(path, folder):
    return Path(path).resolve().is_relative_to(Path(folder).resolve())


def paths_problems(tools, environment, work, game_in_work):
    probe = "from eeh import paths; print(paths.GAME); print(paths.BACKUPS); print(paths.STAGING); print(paths.RUNS); print(paths.DATA_DIR)"
    finished = subprocess.run([sys.executable, "-B", "-c", probe], cwd=tools, env=environment, capture_output=True, text=True)
    found = finished.stdout.split("\n")[:5]
    writable = found if game_in_work else found[1:]
    if finished.returncode != 0 or len(found) < 5:
        return [f"{tools}: cannot read eeh.paths: {finished.stderr.strip()[:200]}"]
    return [f"{tools}: {path} is outside the scratch folder" for path in writable if not is_inside(path, work)]


def exit_problems(label, runs):
    return [f"{label} ({side}): exit {run['exit']}, stderr {run['stderr'][:200]!r}, lines {run['lines']}" for side, run in runs.items() if run["exit"] != 0]


def name_lines(run):
    return [text for text in run["lines"] if not text.startswith("backup:")]


def backup_folder(run):
    found = [text[len("backup:"):].strip() for text in run["lines"] if text.startswith("backup:")]
    return Path(found[-1]) if found and Path(found[-1]).is_dir() else None


# ----- deploy.py: old copy-staging body against new eeh-core repair / rollback -----
def deploy_round(sides, arguments):
    return {side: run_tool(paths["deploy_tools"], "deploy.py", arguments(side), paths["deploy_env"]) for side, paths in sides.items()}


def layout_problems(sides, runs):
    old, new = backup_folder(runs["old"]), backup_folder(runs["new"])
    problems = []
    if old is None or old.parent != sides["old"]["game"] / "restoration" / "backups" or not DEPLOY_FOLDER.match(old.name):
        problems.append(f"deploy (old): backup {old} is not restoration/backups/live_<stamp>")
    elif sorted(path.name for path in old.iterdir()) != sorted(PATCH_NAMES):
        problems.append(f"deploy (old): backup {old} holds {sorted(path.name for path in old.iterdir())}")
    if new is None or not is_inside(new, sides["new"]["data"] / "backups" / "game"):
        problems.append(f"deploy (new): backup {new} is not in the data folder's backups\\game")
    elif sorted(path.name for path in new.iterdir()) != sorted(PATCH_NAMES + ["backup.json"]):
        problems.append(f"deploy (new): backup {new} holds {sorted(path.name for path in new.iterdir())}")
    return problems


def first_deploy_problems(runs, sides, start, staged):
    problems = exit_problems("deploy", runs)
    if name_lines(runs["old"]) != name_lines(runs["new"]):
        problems.append(f"deploy: printed lines differ: old {name_lines(runs['old'])}, new {name_lines(runs['new'])}")
    for side, run in runs.items():
        if managed_hashes(sides[side]["game"]) != staged:
            problems.append(f"deploy ({side}): Managed is {managed_hashes(sides[side]['game'])}, expected the staged build {staged}")
        folder = backup_folder(run)
        if folder is None or folder_files(folder) != start:
            problems.append(f"deploy ({side}): backup {folder} does not hold the start files")
    return problems + layout_problems(sides, runs)


def second_deploy_problems(runs, staged):
    problems = exit_problems("deploy again", runs)
    expected = [f"{name}: unchanged ({short(staged[name])})" for name in PATCH_NAMES]
    for side, run in runs.items():
        if name_lines(run) != expected:
            problems.append(f"deploy again ({side}): printed {name_lines(run)}, expected {expected}")
    old = backup_folder(runs["old"])
    if old is None or folder_files(old) != staged:
        problems.append(f"deploy again (old): expected a live_<stamp> backup of the unchanged files, got {old}")
    if runs["new"]["lines"][-1:] != ["backup: none (nothing changed)"]:
        problems.append(f"deploy again (new): expected 'backup: none (nothing changed)', got {runs['new']['lines'][-1:]}")
    return problems


def rollback_problems(runs, sides, start, staged):
    problems = exit_problems("rollback", runs)
    expected = [f"restored {name} {short(start[name])}" for name in PATCH_NAMES]
    for side, run in runs.items():
        restored = [text for text in run["lines"] if text.startswith("restored")]
        if restored != expected or managed_hashes(sides[side]["game"]) != start:
            problems.append(f"rollback ({side}): printed {restored}, Managed {managed_hashes(sides[side]['game'])}, expected {expected}")
    own = backup_folder(runs["new"])
    if own is None or folder_files(own) != staged:
        problems.append(f"rollback (new): expected its own backup of the replaced files, got {own}")
    return problems


def old_layout_problems(sides, old_live, start, staged):
    new = sides["new"]
    redeploy = run_tool(new["deploy_tools"], "deploy.py", [], new["deploy_env"])
    problems = exit_problems("deploy before the old-layout rollback", {"new": redeploy})
    if managed_hashes(new["game"]) != staged:
        problems.append(f"deploy before the old-layout rollback (new): Managed is {managed_hashes(new['game'])}")
    target = new["game"] / "restoration" / "backups" / old_live.name
    shutil.copytree(old_live, target)
    kept = folder_files(target)
    back = run_tool(new["deploy_tools"], "deploy.py", ["--rollback", str(target)], new["deploy_env"])
    problems += exit_problems("rollback to an old live_* folder", {"new": back})
    if managed_hashes(new["game"]) != start or folder_files(target) != kept:
        problems.append(f"rollback to {target.name} (new): Managed {managed_hashes(new['game'])}, folder now {folder_files(target)}")
    return problems


def deploy_parity(sides, start, staged):
    first = deploy_round(sides, lambda side: [])
    problems = inspection.say("deploy: same lines, both at the staged build, same backup contents", first_deploy_problems(first, sides, start, staged))
    time.sleep(1.2)
    again = deploy_round(sides, lambda side: [])
    problems += inspection.say("deploy again: both unchanged; old backs up anyway, new takes no backup (mapping)", second_deploy_problems(again, staged))
    old_live = backup_folder(first["old"])
    back = deploy_round(sides, lambda side: ["--rollback", str(backup_folder(first[side]))])
    problems += inspection.say("--rollback: same restored lines, both at the start files; new backs up first (mapping)", rollback_problems(back, sides, start, staged))
    if old_live is not None:
        problems += inspection.say("new --rollback of an old restoration/backups/live_* folder", old_layout_problems(sides, old_live, start, staged))
    return problems, {side: [run["seconds"] for run in (first[side], again[side], back[side])] for side in SIDES}


# ----- verify_build.py: old build + ilspycmd body against new eeh-core verify -----
def ledger_rows(restoration):
    ledger = restoration / "data" / "results.jsonl"
    rows = [json.loads(text) for text in ledger.read_text(encoding="utf-8").splitlines() if text.strip()] if ledger.is_file() else []
    return [(row["test"], row["passed"], row["covers"], row["notes"]) for row in rows]


def verify_evidence(paths, run):
    restoration = paths["verify_tools"].parent
    folders = sorted((restoration / "runs").glob("*_verify_build"))
    result = json.loads((folders[-1] / "result.json").read_text()) if folders else None
    staging = restoration / "staging"
    report = staging / "patch_report.json"
    return {"exit": run["exit"], "result": result, "rows": ledger_rows(restoration), "staged": hash_or_none(staging / "Assembly-CSharp.dll"),
            "helper": hash_or_none(staging / "helper-bin" / "EEHOffline.dll"), "patcher": hash_or_none(staging / "patcher-bin" / "IlPatcher.dll"),
            "patches": json.loads(report.read_text(encoding="utf-8-sig"))["patches"] if report.is_file() else None, "seconds": run["seconds"],
            "record": (paths["data"] / "patch" / "verified.json").is_file()}


def verify_problems(found, live):
    old, new = found["old"], found["new"]
    expected = {"applied": 81, "no-op": 1, "failed": 0}
    problems = [f"verify_build ({side}): exit {found[side]['exit']}" for side in SIDES if found[side]["exit"] != 0]
    if old["result"] != new["result"] or not old["result"] or not all(v for v in old["result"].values() if isinstance(v, bool)) or old["result"]["patches"] != expected:
        problems.append(f"verify_build: result.json old {old['result']} new {new['result']}, expected all true and {expected}")
    if old["rows"] != new["rows"] or len(old["rows"]) != 85:
        problems.append(f"verify_build: ledger rows differ or are not 85: old {len(old['rows'])}, new {len(new['rows'])}")
    if not (old["staged"] == new["staged"] == live["Assembly-CSharp.dll"]):
        problems.append(f"verify_build: staged DLL old {short(old['staged'])}, new {short(new['staged'])}, live {short(live['Assembly-CSharp.dll'])}")
    if old["patches"] != new["patches"] or not old["patches"]:
        problems.append("verify_build: the patch reports' patches lists differ")
    if new["helper"] != live["EEHOffline.dll"] or not new["record"]:
        problems.append(f"verify_build (new): staged helper {short(new['helper'])} is not the live helper, or no verify record was written")
    return problems


def verify_parity(sides, live):
    runs = {side: run_tool(paths["verify_tools"], "verify_build.py", [], paths["verify_env"]) for side, paths in sides.items()}
    found = {side: verify_evidence(sides[side], runs[side]) for side in SIDES}
    return inspection.say("verify_build: same result.json, ledger rows, staged DLL and patch list", verify_problems(found, live)), found


# ----- the verdict, the ledger row and the proof that the real install did not change -----
def summary_notes(start, staged, found, deploy_seconds):
    old, new = found["old"], found["new"]
    return (f"Old vs new restoration/tools in scratch copies (new = eeh-core). deploy.py on two game copies starting at AC {short(start['Assembly-CSharp.dll'])} / helper "
            f"{short(start['EEHOffline.dll'])}: same printed lines, both end at {short(staged['Assembly-CSharp.dll'])} / {short(staged['EEHOffline.dll'])}, backups hold the same two files "
            f"(new adds backup.json and lives in the data folder, not restoration/backups); deploy again: both unchanged, new takes no backup (mapping); --rollback: same restored "
            f"lines, both back at the start files, new backs up the replaced files first (mapping); new --rollback of an old live_* folder works. verify_build.py with EEH_GAME_DIR = "
            f"the real install: same result.json ({old['result'] and old['result']['patches']}), {len(new['rows'])} equal ledger rows, staged DLL {short(new['staged'])} on both, equal "
            f"patch lists; staged helper old {short(old['helper'])} (Source Link on, compared by decompiled text) vs new {short(new['helper'])} = live (byte compare; mapping); "
            f"staged IlPatcher.dll old {short(old['patcher'])} vs new {short(new['patcher'])}. Seconds deploy {deploy_seconds}, verify_build old {old['seconds']} new {new['seconds']}. "
            f"The real game folder and restoration folder unchanged.")


def record_result(passed, notes):
    sys.path.insert(0, str(inspection.TOOLS_FOLDER))
    return importlib.import_module("eeh.ledger").record(TEST_ID, passed, [], None, notes)


def preflight(options):
    if inspection.game_is_running():
        raise SystemExit("epic.exe is running: stop it first.")
    if shutil.which("ilspycmd") is None:
        raise SystemExit("ilspycmd is not on PATH: the old verify_build.py needs it.")
    if not options.cli.is_file():
        raise SystemExit(f"{options.cli} is not built: run dotnet build launcher/Launcher.slnx -c Release")
    if (options.work.exists() and any(options.work.iterdir())) or is_inside(options.work, options.install):
        raise SystemExit(f"--work {options.work} must be a new or empty folder outside the install.")


def guard_sides(sides, work):
    problems = []
    for paths in sides.values():
        problems += paths_problems(paths["deploy_tools"], paths["deploy_env"], work, True)
        problems += paths_problems(paths["verify_tools"], paths["verify_env"], work, False)
    if problems:
        raise SystemExit("refusing to run: " + "; ".join(problems))


def run_everything(options):
    tools = {"old": options.old_tools, "new": options.new_tools}
    sides = {side: prepare_side(side, tools[side], options) for side in SIDES}
    guard_sides(sides, options.work)
    staging = options.install / "restoration" / "staging"
    start = folder_files(options.start_backup)
    staged = {"Assembly-CSharp.dll": hash_or_none(staging / "Assembly-CSharp.dll"), "EEHOffline.dll": hash_or_none(staging / "helper-bin" / "EEHOffline.dll")}
    deploy, deploy_seconds = deploy_parity(sides, start, staged)
    verify, found = verify_parity(sides, managed_hashes(options.install))
    return deploy + verify, summary_notes(start, staged, found, deploy_seconds)


def finish(options, before, problems, notes):
    problems += inspection.say("the real game folder and restoration folder did not change", inspection.differences(before, inspection.take_snapshot(options.install, [])))
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    if options.no_record:
        print("--no-record: the ledger was not written")
        return 0 if passed else 1
    print("ledger row: " + json.dumps(record_result(passed, notes if passed else notes + " FAILED: " + " | ".join(problems)[:1500])))
    later = inspection.differences(before, inspection.take_snapshot(options.install, []))
    later = inspection.say("after recording: the ledger file is the only path that changed", [] if [t.split(":")[0] for t in later] == [inspection.LEDGER_ROW_PATH] else later)
    return 0 if passed and not later else 1


def main():
    parser = argparse.ArgumentParser(description="Phase 2 parity: old and new restoration/tools deploy.py and verify_build.py.")
    for name in ("--old-tools", "--new-tools", "--work"):
        parser.add_argument(name, type=Path, required=True)
    parser.add_argument("--install", type=Path, default=REPOSITORY)
    parser.add_argument("--start-backup", type=Path, default=START_BACKUP)
    parser.add_argument("--cli", type=Path, default=DEFAULT_CLI)
    parser.add_argument("--no-record", action="store_true")
    options = parser.parse_args()
    options.install, options.work = options.install.resolve(), options.work.resolve()
    preflight(options)
    before = inspection.take_snapshot(options.install, [])
    print(f"snapshot before: {len(before['files'])} files under epic_Data and restoration")
    problems, notes = run_everything(options)
    return finish(options, before, problems, notes)


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())
