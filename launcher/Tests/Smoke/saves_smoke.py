# FILE: launcher/Tests/Smoke/saves_smoke.py
# WHAT: The Phase 3 smoke script: drives saves and profiles through eeh-core on one save (save-state, save-reset with the key and eeh_local.db really gone, save-restore of the before_reset backup identical, save-backup, save-list, a profile round trip create / switch to it / switch back identical / delete with a final backup / restore-deleted / delete / purge, and the error paths), checks every JSON line and the save itself with its own reg.exe export and hashes, proves the save ends identical to a before copy, puts it back on any failure, then records one row in the test ledger.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/inspection_smoke.py, launcher/Cli/Program.cs, restoration/tools/eeh/ledger.py
# EDIT HERE: TEST_ID and COVERS; the step list is demo_steps; what the run leaves in the data folder is described by leftovers.
#   Run:  python -B launcher/Tests/Smoke/saves_smoke.py --before-copy <new folder> --data-folder <folder> [--no-record]     (a scratch save: EEH_SAVE_KEY under
#         HKCU\Software\EEHRestorationTest\ and EEH_SAVE_FOLDER set)
#         python -B launcher/Tests/Smoke/saves_smoke.py --real --before-copy <new folder> [--data-folder <folder>] [--no-record]   (the real save; neither variable set)
#   It WRITES the save (only through eeh-core). Before any write: no epic.exe runs, the Release eeh-core exists, the save is exported into --before-copy (a new or empty
#   folder: reg export of the key, a copy of the whole LocalLow folder, had_key.txt) and its sorted-lines and eeh_local.db hashes are printed.

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import hashlib
import importlib
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import inspection_smoke as inspection

REPOSITORY = Path(__file__).resolve().parents[3]
DEFAULT_CLI = REPOSITORY / "launcher" / "Cli" / "bin" / "Release" / "net10.0" / "eeh-core.exe"
TEST_ID = "launcher.phase3.save_lifecycle"
COVERS = ["system:save.reset"]
REAL_KEY = r"HKCU\Software\Zadzen Games\Elements: Epic Heroes"
REAL_FOLDER = Path(os.environ["USERPROFILE"]) / "AppData" / "LocalLow" / "Zadzen Games" / "Elements_ Epic Heroes"
SCRATCH_ROOT = "HKCU\\Software\\EEHRestorationTest\\"
DATABASE = "eeh_local.db"
REFUSED_EXIT = 2


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- the save as this script sees it: its own reg.exe export and hashes -----
def reg(*arguments):
    return subprocess.run(["reg", *arguments], capture_output=True, text=True)


def refuse(text):
    print("REFUSED " + text, file=sys.stderr)
    sys.exit(REFUSED_EXIT)


def short_key(key):
    return "HKCU\\" + key.strip()[len("HKEY_CURRENT_USER\\"):] if key.strip().upper().startswith("HKEY_CURRENT_USER\\") else key.strip().rstrip("\\")


def lines_sha(text):
    lines = sorted(line for line in text.splitlines()[1:] if line.strip())
    return hashlib.sha256("\n".join(lines).encode("utf-8")).hexdigest().upper()


def save_now(context, name):
    file = context["work"] / f"{name}.reg"
    exported = reg("export", context["key"], str(file), "/y").returncode == 0
    database = context["folder"] / DATABASE
    return {"key": exported and reg("query", context["key"]).returncode == 0,
            "lines": lines_sha(file.read_text(encoding="utf-16", errors="replace")) if exported else None,
            "db": inspection.hash_file(database) if database.is_file() else None}


def describe(save):
    return f"key {save['key']}, lines {str(save['lines'])[:16]}, db {str(save['db'])[:16]}"


# ----- eeh-core runs and the steps of the demo -----
def core(context, command, arguments, expect_ok=True):
    run = inspection.run_core(context["cli"], command, arguments, context["environment"])
    context["commands"].append(command)
    return inspection.data_of(run), inspection.protocol_problems(run, expect_ok), run


def operation_of(data):
    return data.get("operation") or {}


def state_step(context, expected, label):
    data, problems, _ = core(context, "save-state", {})
    live = data.get("live") or {}
    found = {"key": live.get("hadKey"), "lines": live.get("registryLinesSha256"), "db": live.get("databaseSha256")}
    context["active"] = (data.get("activeProfile") or {}).get("id")
    if found != expected or (data.get("recovery") or {}).get("pending"):
        problems.append(f"save-state: {describe(found)}, expected {describe(expected)}; recovery {data.get('recovery')}")
    return inspection.say(f"save-state: {label}", problems)


def reset_step(context):
    data, problems, _ = core(context, "save-reset", {})
    backup = operation_of(data).get("backup") or {}
    context["reset_backup"] = backup.get("id")
    if backup.get("reason") != "before_reset" or not backup.get("intact"):
        problems.append(f"save-reset: backup {backup}")
    if save_now(context, "after-reset") != context["first_launch"] or reg("query", context["key"]).returncode == 0 or (context["folder"] / DATABASE).exists():
        problems.append(f"save-reset: the key or {DATABASE} is still there: {describe(save_now(context, 'after-reset-2'))}")
    return inspection.say(f"save-reset: key and {DATABASE} gone, before_reset backup {context['reset_backup']} intact", problems)


def restore_step(context, label, arguments, expected):
    data, problems, _ = core(context, "save-restore", arguments)
    found = save_now(context, "after-restore")
    if found != expected:
        problems.append(f"save-restore {arguments}: the save is {describe(found)}, expected {describe(expected)}")
    return inspection.say(label, problems)


def backup_step(context):
    data, problems, _ = core(context, "save-backup", {})
    backup = operation_of(data).get("backup") or {}
    context["manual_backup"] = backup.get("id")
    if backup.get("reason") != "manual" or not backup.get("intact") or save_now(context, "after-backup") != context["before"]:
        problems.append(f"save-backup: backup {backup}, or the save changed")
    listed, more, _ = core(context, "save-list", {})
    ids = [entry["id"] for entry in listed.get("backups", [])]
    if not ids or ids[0] != context["manual_backup"] or context["reset_backup"] not in ids or ids != sorted(ids, reverse=True):
        problems.append(f"save-list: {ids[:6]} is not newest first with {context['manual_backup']} first and {context['reset_backup']} in it")
    return inspection.say(f"save-backup (manual {context['manual_backup']}) and save-list newest first", problems + more)


def create_step(context):
    data, problems, _ = core(context, "profile-create", {})
    profile = data.get("profile") or {}
    context["created"] = profile.get("id")
    if not context["created"] or profile.get("active"):
        problems.append(f"profile-create: {profile}")
    return inspection.say(f"profile-create: {context['created']} ({profile.get('name')}), not active", problems)


def switch_step(context, target, expected, label):
    data, problems, _ = core(context, "profile-switch", {"profile": target})
    found = save_now(context, f"after-switch-{target}")
    if found != expected or not (data.get("profile") or {}).get("active"):
        problems.append(f"profile-switch {target}: the save is {describe(found)}, expected {describe(expected)}; profile {data.get('profile')}")
    return inspection.say(label, problems)


def delete_step(context, key):
    data, problems, _ = core(context, "profile-delete", {"profile": context["created"]})
    deleted = data.get("deleted") or {}
    context[key] = deleted.get("backup")
    listing, more, _ = core(context, "profile-list", {})
    if not deleted.get("intact") or context[key] not in [entry["backup"] for entry in listing.get("deleted", [])]:
        problems.append(f"profile-delete: final backup {deleted} is not intact or not under deleted")
    if context["created"] in [entry["id"] for entry in listing.get("profiles", [])]:
        problems.append(f"profile-delete: {context['created']} is still listed")
    return inspection.say(f"profile-delete: final backup {context[key]} kept and listed", problems + more)


def restore_deleted_step(context):
    data, problems, _ = core(context, "profile-restore", {"backup": context["first_deleted"]})
    profile = data.get("profile") or {}
    context["created"] = profile.get("id") or context["created"]
    if not profile.get("id") or profile.get("active"):
        problems.append(f"profile-restore: {profile}")
    return inspection.say(f"profile-restore: {context['first_deleted']} back as {profile.get('id')} ({profile.get('name')}), not active", problems)


def purge_step(context):
    data, problems, _ = core(context, "profile-purge", {"backup": context["second_deleted"]})
    listing, more, _ = core(context, "profile-list", {})
    if data.get("purged") != context["second_deleted"] or context["second_deleted"] in [entry["backup"] for entry in listing.get("deleted", [])]:
        problems.append(f"profile-purge: {data}")
    return inspection.say(f"profile-purge: {context['second_deleted']} removed for good", problems + more)


def error_step(context):
    problems = []
    cases = [("save-restore", {"backup": "nope"}, "BACKUP_NOT_FOUND"), ("profile-delete", {"profile": context["active"]}, "PROFILE_ACTIVE"),
             ("profile-switch", {"profile": context["active"]}, "PROFILE_ACTIVE")]
    for command, arguments, code in cases:
        _, found, run = core(context, command, arguments, expect_ok=False)
        code_found = (run["lines"][-1].get("error") or {}).get("code") if run["lines"] else None
        problems += found + ([] if code_found == code else [f"{command} {arguments}: error {code_found}, expected {code}"])
    data, found, _ = core(context, "recover", {})
    problems += found + ([] if (data.get("recovery") or {}).get("pending") is False else [f"recover: {data}"])
    return inspection.say("error paths: unknown backup, the active profile deleted or switched to; recover reports nothing pending", problems)


def demo_steps(context):
    before, first = context["before"], context["first_launch"]
    return [
        lambda: state_step(context, before, "the save as copied, nothing pending"),
        lambda: reset_step(context),
        lambda: state_step(context, first, "a first launch"),
        lambda: restore_step(context, "save-restore of the before_reset backup: identical to the before copy", {"backup": context["reset_backup"]}, before),
        lambda: backup_step(context),
        lambda: create_step(context),
        lambda: switch_step(context, context["created"], first, "profile-switch to the new profile: a first launch"),
        lambda: switch_step(context, context["active"], before, "profile-switch back: identical to the before copy"),
        lambda: delete_step(context, "first_deleted"),
        lambda: restore_deleted_step(context),
        lambda: delete_step(context, "second_deleted"),
        lambda: purge_step(context),
        lambda: error_step(context),
    ]


# ----- the before copy, putting the save back, the end checks -----
def take_before_copy(context, folder):
    if folder.exists() and any(folder.iterdir()):
        refuse(f"--before-copy {folder} is not new or empty.")
    folder.mkdir(parents=True, exist_ok=True)
    had = reg("export", context["key"], str(folder / "save_registry.reg"), "/y").returncode == 0
    if context["folder"].is_dir():
        shutil.copytree(context["folder"], folder / "LocalLow")
    (folder / "had_key.txt").write_text("1" if had else "0")
    context["before"] = save_now(context, "before")
    if context["before"]["key"] != had or context["before"]["db"] != (inspection.hash_file(folder / "LocalLow" / DATABASE) if (folder / "LocalLow" / DATABASE).is_file() else None):
        refuse("the before copy does not match the save read again.")
    print(f"before copy in {folder}: {describe(context['before'])} (full lines SHA-256 {context['before']['lines']}, db SHA-256 {context['before']['db']})")


def put_back(context):
    if save_now(context, "end") == context["before"]:
        return []
    copy, notes = context["before_copy"], [f"the save ended as {describe(save_now(context, 'end-2'))}, not the before copy"]
    registry = copy / "save_registry.reg"
    if registry.is_file():
        first = next((line for line in registry.read_text(encoding="utf-16").splitlines() if line.startswith("[")), "")
        if first != "[HKEY_CURRENT_USER\\" + context["key"][len("HKCU\\"):] + "]":
            return inspection.say("put the save back", notes + [f"NOT PUT BACK: {registry} names {first}, not {context['key']}"])
    reg("delete", context["key"], "/f")
    imported = reg("import", str(registry)).returncode == 0 if registry.is_file() else True
    database, kept = context["folder"] / DATABASE, copy / "LocalLow" / DATABASE
    if kept.is_file():
        context["folder"].mkdir(parents=True, exist_ok=True)
        shutil.copy2(kept, database)
    elif database.exists():
        database.unlink()
    print("!!!!! SAVE PUT BACK BY HAND from " + str(copy))
    return inspection.say("put the save back", notes + [f"reg import {imported}; now {describe(save_now(context, 'end-3'))}"])


def guarded_run(context):
    problems = ["the run did not finish"]
    try:
        for step in demo_steps(context):
            problems = step()
            if problems:
                break
    except Exception as problem:
        problems = [f"the run stopped: {problem!r}"]
    finally:
        restored = put_back(context)
    return problems + restored


def leftovers(context):
    sentinel = (context["data_folder"] / "session.sentinel").exists()
    listing, problems, _ = core(context, "profile-list", {})
    profiles, deleted = [entry["id"] for entry in listing.get("profiles", [])], [entry["backup"] for entry in listing.get("deleted", [])]
    if sentinel or profiles != context["profiles_at_start"] or deleted != context["deleted_at_start"] or listing.get("activeProfile") != context["active"]:
        problems.append(f"profiles {profiles}, deleted {deleted}, active {listing.get('activeProfile')}, session.sentinel {sentinel}; at the start {context['profiles_at_start']}")
    kept = f"backups\\saves\\{context.get('created')}\\ (one before_switch backup of a first launch) and the new backups of {context['active']}"
    return inspection.say(f"end: the same profiles, deleted list and active profile, no session.sentinel; left on purpose: {kept}", problems)


# ----- guards, the ledger row and main -----
def make_context(options):
    key, folder = os.environ.get("EEH_SAVE_KEY"), os.environ.get("EEH_SAVE_FOLDER")
    if options.real and (key or folder):
        refuse("--real uses the real save: unset EEH_SAVE_KEY and EEH_SAVE_FOLDER.")
    if not options.real and (not key or not folder or not short_key(key).startswith(SCRATCH_ROOT) or not options.data_folder):
        refuse(f"without --real, EEH_SAVE_KEY must lie under {SCRATCH_ROOT}, EEH_SAVE_FOLDER must be set and --data-folder given.")
    if inspection.game_is_running():
        refuse("epic.exe is running: close the game first.")
    if not options.cli.is_file():
        refuse(f"{options.cli} is not built: run dotnet build launcher/Launcher.slnx -c Release")
    environment = dict(os.environ, **({"EEH_DATA_FOLDER": str(options.data_folder)} if options.data_folder else {}))
    data = Path(environment.get("EEH_DATA_FOLDER") or Path(os.environ["LOCALAPPDATA"]) / "EEHRestoration")
    work = options.before_copy.parent / (options.before_copy.name + "-checks")
    work.mkdir(parents=True, exist_ok=True)
    return {"key": short_key(key) if key else REAL_KEY, "folder": Path(folder) if folder else REAL_FOLDER, "cli": options.cli, "environment": environment,
            "work": work, "before_copy": options.before_copy, "data_folder": data, "real": options.real, "commands": [],
            "first_launch": {"key": False, "lines": None, "db": None}}


def start_profiles(context):
    listing, problems, _ = core(context, "profile-list", {})
    if problems or not listing.get("activeProfile"):
        refuse(f"profile-list failed before any write: {problems}")
    context["active"] = listing["activeProfile"]
    context["profiles_at_start"] = [entry["id"] for entry in listing.get("profiles", [])]
    context["deleted_at_start"] = [entry["backup"] for entry in listing.get("deleted", [])]


def record_result(passed, real, notes):
    sys.path.insert(0, str(inspection.TOOLS_FOLDER))
    return importlib.import_module("eeh.ledger").record(TEST_ID, passed, COVERS if passed and real else [], None, notes)


def finish(options, context, problems):
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    where = "the real save" if context["real"] else f"a scratch save ({context['key']})"
    notes = (f"eeh-core on {where}: save-reset (key and {DATABASE} gone, before_reset backup intact), save-restore of it identical to the before copy "
             f"({describe(context['before'])}), save-backup, save-list newest first, profile-create, switch to it (first launch), switch back (identical), delete with a final "
             f"backup, restore-deleted, delete, purge, 3 error paths, recover nothing pending; ends identical to the before copy, no session.sentinel, same profiles. "
             f"{len(context['commands'])} eeh-core runs." + ("" if passed else " FAILED: " + " | ".join(problems)[:1500]))
    if options.no_record:
        print("--no-record: the ledger was not written")
        return 0 if passed else 1
    print("ledger row: " + json.dumps(record_result(passed, context["real"], notes)))
    return 0 if passed else 1


def main():
    parser = argparse.ArgumentParser(description="Phase 3 smoke: saves and profiles through eeh-core on one save (writes it).")
    parser.add_argument("--before-copy", type=Path, required=True)
    parser.add_argument("--data-folder", type=Path)
    parser.add_argument("--cli", type=Path, default=DEFAULT_CLI)
    parser.add_argument("--real", action="store_true")
    parser.add_argument("--no-record", action="store_true")
    options = parser.parse_args()
    options.before_copy = options.before_copy.resolve()
    context = make_context(options)
    take_before_copy(context, options.before_copy)
    start_profiles(context)
    problems = guarded_run(context)
    problems += leftovers(context)
    after = save_now(context, "final")
    problems += inspection.say("end: the save is identical to the before copy (sorted lines with the key line, db bytes, key presence)",
                               [] if after == context["before"] else [f"the save is {describe(after)}, before {describe(context['before'])}"])
    return finish(options, context, problems)


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())
