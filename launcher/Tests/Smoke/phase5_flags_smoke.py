# FILE: launcher/Tests/Smoke/phase5_flags_smoke.py
# WHAT: The Phase 5 smoke script (runtime switches, fake mode only): on a fake install (the fake test game as epic.exe, repaired through eeh-core) and a scratch save it checks the four flag-file presets against the shipped catalogue, launch-options with every switch usable, that Play writes the active profile's exact eeh_flags.json before the start (the fake game reports what it read) and leaves it, that a profile switch changes the written file (the earlier bytes kept in backups\flags), that remove-patch deletes it with a kept copy holding the same bytes, that repair and rollback leave the file as it is and that flags-write gives the active profile's bytes; it always ends by stopping only what it started and putting the save back, then records one row in the test ledger.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/play_smoke.py, launcher/Tests/Smoke/play_smoke_session.py, launcher/Tests/Smoke/inspection_smoke.py, launcher/Tests/Smoke/saves_smoke.py, launcher/Cli/Program.cs, restoration/tools/eeh/ledger.py
# EDIT HERE: TEST_ID, COVERS and the profile names are the constants in SETUP; the step list is flag_steps.
#   Run:  python -B launcher/Tests/Smoke/phase5_flags_smoke.py --install <new empty folder> --before-copy <new folder> --data-folder <folder> [--configuration Release|Debug] [--no-record]
#         (EEH_SAVE_KEY under HKCU\Software\EEHRestorationTest\ and EEH_SAVE_FOLDER set; never the real game, the real game folder or the real save)

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import hashlib
import importlib
import json
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import inspection_smoke as inspection
import play_smoke as plays
import play_smoke_session as sessions
import saves_smoke as saves

TEST_ID = "launcher.phase5.runtime_flags"
COVERS = ["system:modding.launcher"]
FLAGS_FILE = "eeh_flags.json"
SECOND_PROFILE = "Smoke switches"
SKIP_TUTORIAL = "Patch_HomeTeleportArrive_SkipTutorial"


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- the catalogue, the expected maps and the file -----
def catalogue(context):
    return json.loads((context["cli"].parent / "Patcher" / "flags.json").read_text(encoding="utf-8"))


def preset_map(found, name):
    gameplay = set(found["gameplay"])
    value = {"custom": lambda key: True, "faithful": lambda key: False, "faithful-gameplay": lambda key: key not in gameplay,
             "qol-off": lambda key: key in gameplay}[name]
    return {key: value(key) for key in found["keys"]}


def flag_file(context, arguments):
    data, problems, _ = plays.core(context, "flag-file", arguments)
    return data.get("flagFile") or {}, problems


def file_text(context):
    path = context["install"] / FLAGS_FILE
    return path.read_bytes().decode("utf-8") if path.is_file() else None


def kept_copies(context):
    folder = context["data_folder"] / "backups" / "flags"
    return sorted(folder.glob("*.json")) if folder.is_dir() else []


# ----- the steps -----
def presets_step(context):
    found, problems = catalogue(context), []
    for name in ("custom", "faithful", "faithful-gameplay", "qol-off"):
        content, more = flag_file(context, {"preset": name})
        text = content.get("content") or ""
        parsed = json.loads(text) if text else {}
        problems += more + ([] if content.get("flags") == preset_map(found, name) and list(parsed) == found["keys"] and parsed == preset_map(found, name) else [f"preset {name}: {content}"])
        problems += [] if hashlib.sha256(text.encode("utf-8")).hexdigest().upper() == content.get("sha256") else [f"preset {name}: sha256 {content.get('sha256')} is not its bytes'"]
    return inspection.say(f"flag-file: the four presets match the catalogue ({len(found['keys'])} keys, {len(found['gameplay'])} gameplay), each sha256 its UTF-8 bytes", problems)


def start_step(context):
    data, problems, _ = plays.core(context, "launch-options", {"path": str(context["install"])})
    options = data.get("options") or {}
    rows = (options.get("gameplay") or []) + (options.get("comfort") or [])
    if not options.get("flagsSupported") or options.get("mode") != "custom" or any(row.get("locked") or not row.get("on") for row in rows):
        problems.append(f"launch-options: flagsSupported {options.get('flagsSupported')} ({options.get('flagsReason')}), mode {options.get('mode')}, rows {rows}")
    context["main"] = options.get("profileId")
    return inspection.say(f"launch-options: switches usable, Main ({context['main']}) Custom with all {len(rows)} switches on", problems)


def play_and_read(context, label, expected_preset=None):
    expected, problems = flag_file(context, {})
    result, more = sessions.run_play(context, {"path": str(context["install"])}, lambda session, pid: sessions.dialog_pressed(context, pid, False) or sessions.close_game(context, session, pid))
    started = (sessions.fake_events(context, context["seen"][-1], "started") or [{}])[0]
    problems += more + ([] if (result.get("data") or {}).get("session", {}).get("ending") == "normal" else [f"{label}: play {result}"])
    text = expected.get("content")
    if started.get("flagsFile") != text or file_text(context) != text:
        problems.append(f"{label}: the game read {started.get('flagsFile')!r}, the folder holds {file_text(context)!r}, flag-file gives {text!r}")
    if expected_preset and text != flag_file(context, {"preset": expected_preset})[0].get("content"):
        problems.append(f"{label}: the active profile's file is not the {expected_preset} preset")
    return text, inspection.say(f"{label}: the game read the active profile's eeh_flags.json ({expected.get('source')}), the file stays after the session", problems)


def main_play_step(context):
    context["main_text"], problems = play_and_read(context, "Play with Main", "custom")
    return problems


def second_profile_step(context):
    data, problems, _ = plays.core(context, "profile-create", {"name": SECOND_PROFILE})
    created = context["created"] = (data.get("profile") or {}).get("id")
    for arguments in ({"mode": "custom"}, {"mode": "faithful"}, {"key": SKIP_TUTORIAL, "on": True}):
        _, more, _ = plays.core(context, "gameplay-set", dict(arguments, path=str(context["install"]), profile=created))
        problems += more
    content, more = flag_file(context, {"profile": created})
    flags = content.get("flags") or {}
    problems += more + ([] if [key for key, on in flags.items() if on] == [SKIP_TUTORIAL] else [f"{SECOND_PROFILE}: {flags}"])
    _, more, _ = plays.core(context, "profile-switch", {"profile": created})
    copies = len(kept_copies(context))
    text, more2 = play_and_read(context, f"Play with {SECOND_PROFILE} (every gameplay change off, skip tutorial on)")
    kept = kept_copies(context)
    problems += more + more2 + ([] if len(kept) == copies + 1 and kept[-1].read_bytes().decode("utf-8") == context["main_text"] else [f"backups\\flags: {kept}"])
    context["second_text"] = text
    _, more, _ = plays.core(context, "profile-switch", {"profile": context["main"]})
    return inspection.say("profile-create, gameplay-set (custom, faithful, one switch), profile-switch: Play wrote the other map, Main's bytes kept first; switched back to Main", problems + more)


def remove_patch_step(context):
    data, problems, _ = plays.core(context, "remove-patch", {"path": str(context["install"])})
    context["remove_backup"] = ((data.get("operation") or {}).get("backup") or {}).get("id")
    kept = kept_copies(context)
    if file_text(context) is not None or not kept or kept[-1].read_bytes().decode("utf-8") != context["second_text"]:
        problems.append(f"remove-patch: eeh_flags.json {file_text(context)!r}, newest kept copy {kept[-1] if kept else None}")
    return inspection.say("remove-patch: eeh_flags.json deleted after the two-file write, its bytes in backups\\flags", problems)


def repair_and_rollback_step(context):
    install, path = context["install"], context["install"] / FLAGS_FILE
    data, problems, _ = plays.core(context, "repair", {"path": str(install)})
    problems += [] if (data.get("patch") or {}).get("state") == "patched_verified" and not path.exists() else [f"repair: {data.get('patch')}, file {path.exists()}"]
    written, more = plays.core(context, "flags-write", {"path": str(install)})[:2]
    problems += more + ([] if file_text(context) == context["main_text"] == (written.get("flagFile") or {}).get("content") else ["flags-write did not give Main's bytes"])
    _, more, _ = plays.core(context, "rollback", {"path": str(install), "backup": context["remove_backup"]})
    problems += more + ([] if file_text(context) == context["main_text"] else ["rollback changed eeh_flags.json"])
    _, more, _ = plays.core(context, "repair", {"path": str(install)})
    problems += more + ([] if file_text(context) == context["main_text"] else ["repair changed eeh_flags.json"])
    return inspection.say("repair leaves no file; flags-write gives Main's bytes; rollback and repair leave the file as it is", problems)


def flag_steps(context):
    return [presets_step, start_step, main_play_step, second_profile_step, remove_patch_step, repair_and_rollback_step]


def guarded_run(context):
    problems = ["the run did not finish"]
    try:
        for step in flag_steps(context):
            problems = step(context)
            if problems:
                break
    except Exception as problem:
        problems = inspection.say("the steps ran to the end", [f"the run stopped: {problem!r}"])
    finally:
        ended = plays.end_steps(context)
    return problems + inspection.say("every close was obeyed (no force-quit needed)", context["late"]) + ended


# ----- guards, the ledger row and main -----
def finish(options, context, problems):
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    notes = (f"eeh-core on the fake test game and a scratch save ({context['key']}): flag-file presets, launch-options switches usable, Play writes the active profile's"
             f" eeh_flags.json (read by the game, kept after), a profile switch rewrites it (earlier bytes kept), remove-patch deletes it with a copy, repair, rollback"
             f" and flags-write; the save put back identical ({saves.describe(context['before'])}). {len(context['commands'])} eeh-core runs."
             + ("" if passed else " FAILED: " + " | ".join(problems)[:1500]))
    if options.no_record:
        print("--no-record: the ledger was not written")
        return 0 if passed else 1
    row = importlib.import_module("eeh.ledger").record(TEST_ID, passed, COVERS if passed else [], None, notes)
    print("ledger row: " + json.dumps(row))
    return 0 if passed else 1


def main():
    parser = argparse.ArgumentParser(description="Phase 5 smoke: the runtime switch file through eeh-core (fake test game and a scratch save only).")
    parser.add_argument("--install", type=Path, required=True)
    parser.add_argument("--before-copy", type=Path, required=True)
    parser.add_argument("--data-folder", type=Path, required=True)
    parser.add_argument("--configuration", choices=["Release", "Debug"], default="Release")
    parser.add_argument("--no-record", action="store_true")
    options = parser.parse_args()
    options.before_copy, options.data_folder, options.real, options.inject = options.before_copy.resolve(), options.data_folder.resolve(), False, None
    context = plays.make_context(options)
    plays.take_before_copy(context)
    plays.build_fake_install(context)
    problems = guarded_run(context)
    return finish(options, context, problems + plays.leftovers(context))


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())
