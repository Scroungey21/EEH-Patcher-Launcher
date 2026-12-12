# FILE: launcher/Tests/Smoke/patch_lifecycle_smoke.py
# WHAT: The Phase 2 smoke script: drives the patch lifecycle through eeh-core on one install (remove-patch, repair, rollback to the original, rollback to the pre-run files, verify, list-backups and error paths, with patch-state between the steps), checks every JSON line and every hash itself, proves the run ends byte-identical to a before copy and patched_verified with nothing else in the game folder changed (Phase 5: the launcher-owned eeh_flags.json, which remove-patch deletes, is put back with the bytes found), puts the files back on any failure, then records one row in the test ledger.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/inspection_smoke.py, launcher/Cli/Program.cs, restoration/tools/eeh/ledger.py
# EDIT HERE: TEST_ID, COVERS and EXPECTED_COUNTS; the step list in lifecycle_steps.
#   Run:  python -B launcher/Tests/Smoke/patch_lifecycle_smoke.py --install <game folder> --before-copy <folder> [--data-folder <folder>] [--real] [--no-record] [--cli <eeh-core.exe>]
#   It WRITES the install's Assembly-CSharp.dll and EEHOffline.dll (only through eeh-core). A folder holding restoration\ (the development install) is refused unless --real is given,
#   and --real is refused for any other folder. Before any write: no epic.exe runs, the Release eeh-core exists, the two live DLLs are copied into --before-copy (a folder that already
#   holds other bytes is refused), patch-state is patched_verified (a read-only verify runs first when it is not), and every file under epic_Data and restoration plus the root files is
#   hashed. --data-folder sets EEH_DATA_FOLDER (backups and verify records); without it the launcher's own data folder is used, so the backups stay restorable from the app.

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import importlib
import json
import os
import shutil
import sys
import time
from pathlib import Path

sys.dont_write_bytecode = True
import inspection_smoke as inspection

REPOSITORY = Path(__file__).resolve().parents[3]
DEFAULT_CLI = REPOSITORY / "launcher" / "Cli" / "bin" / "Release" / "net10.0" / "eeh-core.exe"
TEST_ID = "launcher.phase2.patch_lifecycle"
COVERS = ["system:modding.patch_install", "system:modding.patch_uninstall"]
MANAGED = Path("epic_Data") / "Managed"
PATCH_NAMES = ["Assembly-CSharp.dll", "EEHOffline.dll"]
ORIGINAL_NAME = "Assembly-CSharp.dll.orig"
FLAGS_NAME = "eeh_flags.json"
EXPECTED_COUNTS = {"total": 82, "applied": 81, "noOp": 1, "failed": 0}
VERIFIED, ORIGINAL = "patched_verified", "original"
REFUSED_EXIT = 2


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- hashes of the two patch files -----
def hash_or_none(path):
    return inspection.hash_file(path) if path.is_file() else None


def folder_files(folder):
    return {name: hash_or_none(Path(folder) / name) for name in PATCH_NAMES}


def live_files(context):
    return folder_files(context["install"] / MANAGED)


def short(files):
    return ", ".join(f"{name} {value[:16] if value else 'absent'}" for name, value in files.items())


def refuse(text):
    print("REFUSED " + text, file=sys.stderr)
    sys.exit(REFUSED_EXIT)


# ----- eeh-core runs and what they answer -----
def core(context, command, arguments, expect_ok=True):
    run = inspection.run_core(context["cli"], command, arguments, context["environment"])
    context["seconds"].append(f"{command} {run['seconds']}")
    return run, inspection.protocol_problems(run, expect_ok)


def state_of(run):
    return inspection.data_of(run).get("patch", {}).get("state")


def backup_files(operation):
    backup = operation.get("backup") or {"files": []}
    return {entry["name"]: entry["sha256"] if entry["present"] else None for entry in backup["files"]}


def patch_state_step(context, expected):
    run, problems = core(context, "patch-state", {"path": str(context["install"])})
    if state_of(run) != expected:
        problems.append(f"patch-state is {state_of(run)}, expected {expected}: {inspection.data_of(run).get('patch', {}).get('reason')}")
    return inspection.say(f"patch-state: {expected}", problems)


def operation_step(context, label, command, arguments, expect):
    run, problems = core(context, command, dict(arguments, path=str(context["install"])))
    operation = inspection.data_of(run).get("operation") or {}
    context["backups"][expect["key"]] = (operation.get("backup") or {}).get("id")
    if state_of(run) != expect["state"]:
        problems.append(f"{command}: state {state_of(run)}, expected {expect['state']}")
    if live_files(context) != expect["live"]:
        problems.append(f"{command}: live files are {short(live_files(context))}, expected {short(expect['live'])}")
    if not operation.get("changed") or backup_files(operation) != expect["backup"]:
        problems.append(f"{command}: backup {context['backups'][expect['key']]} holds {short(backup_files(operation))}, expected {short(expect['backup'])}")
    return inspection.say(f"{label} (backup {expect['key']} = {context['backups'][expect['key']]})", problems)


def verify_step(context):
    run, problems = core(context, "verify", {"path": str(context["install"])})
    verify, live = inspection.data_of(run).get("verify") or {}, live_files(context)["Assembly-CSharp.dll"]
    staged = hash_or_none(context["install"] / "restoration" / "staging" / "Assembly-CSharp.dll")
    if verify.get("freshSha256") != live or (staged is not None and staged != live):
        problems.append(f"verify: fresh {verify.get('freshSha256')}, live {live}, restoration staging {staged}")
    if not (verify.get("patchedMatchesLive") and verify.get("helperMatchesLive") and verify.get("ilValid") and verify.get("patcherRan")):
        problems.append(f"verify: a check is false: { {key: verify.get(key) for key in ('patcherRan', 'ilValid', 'patchedMatchesLive', 'helperMatchesLive')} }")
    if verify.get("counts") != EXPECTED_COUNTS or state_of(run) != VERIFIED:
        problems.append(f"verify: counts {verify.get('counts')}, state {state_of(run)}; expected {EXPECTED_COUNTS} and {VERIFIED}")
    return inspection.say(f"verify: fresh patch = live = staging, counts 82/81/1/0, {VERIFIED}", problems)


def list_step(context):
    run, problems = core(context, "list-backups", {"path": str(context["install"])})
    entries = inspection.data_of(run).get("backups", [])
    newest = [entry["id"] for entry in entries[:4]]
    wanted = [context["backups"][key] for key in ("B4", "B3", "B2", "B1")]
    deploy_folders = len(list((context["install"] / "restoration" / "backups").glob("live_*")))
    if newest != wanted or any(entry["kind"] != "launcher" for entry in entries[:4]):
        problems.append(f"list-backups: newest four are {newest}, expected {wanted}")
    if sum(1 for entry in entries if entry["kind"] == "deploy") != deploy_folders:
        problems.append(f"list-backups: {sum(1 for entry in entries if entry['kind'] == 'deploy')} deploy entries, {deploy_folders} live_* folders on disk")
    return inspection.say(f"list-backups: B4, B3, B2, B1 newest first, {deploy_folders} deploy backups listed", problems)


def error_step(context):
    problems = []
    cases = [("rollback", {"path": str(context["install"]), "backup": "no_such"}, "BACKUP_NOT_FOUND"),
             ("rollback", {"path": str(context["install"]), "backup": "..\\x"}, "BACKUP_NOT_FOUND"),
             ("remove-patch", {"path": str(context["before_copy"] / "no-such-install")}, "INSTALL_NOT_FOUND")]
    for command, arguments, code in cases:
        run, found = core(context, command, arguments, expect_ok=False)
        code_found = (run["lines"][-1].get("error") or {}).get("code") if run["lines"] else None
        problems += found + ([] if code_found == code else [f"{command} {arguments}: error {code_found}, expected {code}"])
    return inspection.say("error paths: unknown and path-like backup ids, a folder that is not an install", problems)


# ----- the sequence, the end checks and putting the files back -----
def lifecycle_steps(context):
    before, original = context["before"], {"Assembly-CSharp.dll": context["original"], "EEHOffline.dll": None}
    backups = context["backups"]
    return [
        lambda: patch_state_step(context, VERIFIED),
        lambda: operation_step(context, "remove-patch: the .orig bytes, helper removed", "remove-patch", {}, {"state": ORIGINAL, "live": original, "backup": before, "key": "B1"}),
        lambda: patch_state_step(context, ORIGINAL),
        lambda: operation_step(context, "repair: re-applied, the pre-run bytes", "repair", {}, {"state": VERIFIED, "live": before, "backup": original, "key": "B2"}),
        lambda: patch_state_step(context, VERIFIED),
        lambda: operation_step(context, "rollback to B2: the original again", "rollback", {"backup": backups["B2"]}, {"state": ORIGINAL, "live": original, "backup": before, "key": "B3"}),
        lambda: patch_state_step(context, ORIGINAL),
        lambda: operation_step(context, "rollback to B1: the pre-run files", "rollback", {"backup": backups["B1"]}, {"state": VERIFIED, "live": before, "backup": original, "key": "B4"}),
        lambda: patch_state_step(context, VERIFIED),
        lambda: verify_step(context),
        lambda: list_step(context),
        lambda: error_step(context),
    ]


def lifecycle_problems(context):
    for step in lifecycle_steps(context):
        problems = step()
        if problems:
            return problems
    return []


def restore(context):
    if live_files(context) == context["before"]:
        return []
    notes = [f"the live files ended as {short(live_files(context))}, not the before copy"]
    listing, _ = core(context, "list-backups", {"path": str(context["install"])})
    match = [entry["id"] for entry in inspection.data_of(listing).get("backups", []) if entry["kind"] == "launcher" and backup_files({"backup": entry}) == context["before"]]
    if match:
        core(context, "rollback", {"path": str(context["install"]), "backup": match[0]})
        notes.append(f"eeh-core rollback to {match[0]}")
    if live_files(context) != context["before"]:
        for name in PATCH_NAMES:
            shutil.copy2(context["before_copy"] / name, context["install"] / MANAGED / name)
        print("!!!!! RESTORED BY HAND: both DLLs copied back from " + str(context["before_copy"]))
        notes.append("copied both DLLs back from the before copy by hand")
    notes.append(f"now {short(live_files(context))}")
    return inspection.say("put the files back after a failure", notes)


def put_flags_back(context):
    # Phase 5: remove-patch deletes the launcher-owned eeh_flags.json (its bytes kept in the data folder's backups\flags) and rollback leaves it,
    # so the run puts the bytes (and write time) it found back; the end check then compares the folder byte for byte as before.
    path, found = context["install"] / FLAGS_NAME, context.get("flags_before")
    if found is None or (path.is_file() and path.read_bytes() == found):
        return []
    path.write_bytes(found)
    os.utime(path, ns=context["flags_times"])
    return inspection.say(f"end: {FLAGS_NAME} put back as found (remove-patch deletes it)", [] if path.read_bytes() == found else [f"{FLAGS_NAME} could not be put back"])


def guarded_run(context):
    problems = ["the run did not finish"]
    try:
        problems = lifecycle_problems(context)
    except Exception as problem:
        problems = [f"the run stopped: {problem!r}"]
    finally:
        restored = restore(context) + put_flags_back(context)
    return problems + restored


def end_problems(context, before, after):
    problems = []
    for line in inspection.differences(before, after):
        name = line.split(":")[0]
        old, new = before["files"].get(name), after["files"].get(name)
        if not (name in [(MANAGED / patch).as_posix() for patch in PATCH_NAMES] and old and new and old[:2] == new[:2]):
            problems.append(line)
    if live_files(context) != context["before"] or folder_files(context["before_copy"]) != context["before"]:
        problems.append(f"live {short(live_files(context))}, before copy {short(folder_files(context['before_copy']))}")
    problems += [f"left behind: {path.name}" for path in (context["install"] / MANAGED).glob("*.eeh-writing")]
    return inspection.say("end: byte-identical to the before copy; only the two DLLs' write times changed; no .eeh-writing", problems) + patch_state_step(context, VERIFIED)


# ----- guards before any write -----
def check_install(options):
    holds_restoration = (options.install / "restoration").is_dir() or options.install == REPOSITORY
    if holds_restoration and not options.real:
        refuse(f"{options.install} is the development install (it holds restoration\\): pass --real to write it.")
    if options.real and options.install != REPOSITORY:
        refuse(f"--real names the install at {REPOSITORY}, not {options.install}.")
    if inspection.game_is_running():
        refuse("epic.exe is running: close the game first.")
    if not options.cli.is_file():
        refuse(f"{options.cli} is not built: run dotnet build launcher/Launcher.slnx -c Release")


def take_before_copy(options):
    live = folder_files(options.install / MANAGED)
    options.before_copy.mkdir(parents=True, exist_ok=True)
    held = folder_files(options.before_copy)
    if any(value is not None for value in held.values()) and held != live:
        refuse(f"{options.before_copy} already holds other bytes ({short(held)}); live is {short(live)}.")
    for name in PATCH_NAMES:
        if live[name] is None:
            refuse(f"{name} is missing from the install, so the start is not patched_verified.")
        shutil.copy2(options.install / MANAGED / name, options.before_copy / name)
    if folder_files(options.before_copy) != live:
        refuse("the before copy does not hash like the live files.")
    print(f"before copy in {options.before_copy}: {short(live)}")
    return live


def prove_start(context):
    run, problems = core(context, "patch-state", {"path": str(context["install"])})
    if not problems and state_of(run) != VERIFIED:
        print(f"patch-state is {state_of(run)} at the start: running a read-only verify to prove it")
        core(context, "verify", {"path": str(context["install"])})
        run, problems = core(context, "patch-state", {"path": str(context["install"])})
    if problems or state_of(run) != VERIFIED:
        refuse(f"the start is not patched_verified ({state_of(run)}; {problems}): nothing was written.")


def snapshot(install):
    rows = [{"path": path.name} for path in install.iterdir() if path.is_file()]
    return inspection.take_snapshot(install, rows)


def record_result(passed, real, notes):
    sys.path.insert(0, str(inspection.TOOLS_FOLDER))
    ledger = importlib.import_module("eeh.ledger")
    return ledger.record(TEST_ID, passed, COVERS if passed and real else [], None, notes)


def summary_notes(context, before, passed):
    where = "the real install" if context["real"] else "a scratch copy of the game"
    return (f"eeh-core on {where}: remove-patch (B1), repair (B2), rollback to B2 = the original (B3), rollback to B1 = the pre-run files (B4), verify (fresh = live, "
            f"82/81/1/0), list-backups, 3 error paths, patch-state between the steps. Ends byte-identical to the before copy ({short(context['before'])}) and {VERIFIED}; "
            f"{len(before['files'])} files hashed before and after, only the two DLLs' write times may differ. Backups {context['backups']}. "
            f"Seconds: {', '.join(context['seconds'])}." + ("" if passed else " FAILED."))


def make_context(options):
    environment = dict(os.environ)
    if options.data_folder:
        environment["EEH_DATA_FOLDER"] = str(options.data_folder)
    original = hash_or_none(options.install / MANAGED / ORIGINAL_NAME)
    return {"install": options.install, "cli": options.cli, "environment": environment, "before_copy": options.before_copy, "original": original,
            "real": options.real, "backups": {}, "seconds": [], "before": None}


def finish(options, context, before, problems):
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    if options.no_record:
        print("--no-record: the ledger was not written")
        return 0 if passed else 1
    notes = summary_notes(context, before, passed) + ("" if passed else " " + " | ".join(problems)[:1500])
    print("ledger row: " + json.dumps(record_result(passed, context["real"], notes)))
    return 0 if passed else 1


def main():
    parser = argparse.ArgumentParser(description="Phase 2 smoke: the patch lifecycle through eeh-core on one install (writes its two patch DLLs).")
    parser.add_argument("--install", type=Path, required=True)
    parser.add_argument("--before-copy", type=Path, required=True)
    parser.add_argument("--data-folder", type=Path)
    parser.add_argument("--cli", type=Path, default=DEFAULT_CLI)
    parser.add_argument("--real", action="store_true")
    parser.add_argument("--no-record", action="store_true")
    options = parser.parse_args()
    options.install, options.before_copy = options.install.resolve(), options.before_copy.resolve()
    check_install(options)
    context = make_context(options)
    prove_start(context)
    context["before"] = take_before_copy(options)
    before = snapshot(options.install)
    flags = options.install / FLAGS_NAME
    context["flags_before"] = flags.read_bytes() if flags.is_file() else None
    context["flags_times"] = (flags.stat().st_atime_ns, flags.stat().st_mtime_ns) if flags.is_file() else None
    print(f"snapshot before: {len(before['files'])} files, registry {before['registry']}; {FLAGS_NAME} {'present' if context['flags_before'] is not None else 'absent'}")
    problems = guarded_run(context)
    problems += end_problems(context, before, snapshot(options.install))
    return finish(options, context, before, problems)


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())
