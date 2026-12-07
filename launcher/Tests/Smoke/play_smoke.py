# FILE: launcher/Tests/Smoke/play_smoke.py
# WHAT: The Phase 4 smoke script: drives the play loop through eeh-core play on one install and one save (Play 1: the launcher presses the Unity dialog's Play!, the game is closed through its window, a normal end; Play 2: game.py's own dismiss_config_dialog presses it, so both dismissals are checked by one scenario; fake mode only: a hard kill, the recovery note, RECOVERY_PENDING, recover restore, Play 3 ended by a stdin force-quit, PATCH_NOT_READY and repair), checks every JSON line, the summary, the fake game's events and the save with its own reg.exe export and hashes, and always ends by stopping only what it started, answering a pending note, putting ReShade and the save back as found and comparing, then records one row in the test ledger.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/play_smoke_session.py, launcher/Tests/Smoke/inspection_smoke.py, launcher/Tests/Smoke/saves_smoke.py, launcher/Cli/Program.cs, restoration/tools/eeh/ledger.py
# EDIT HERE: TEST_ID, COVERS and DISPLAY (the waits are SECONDS in launcher/Tests/Smoke/play_smoke_session.py); the step list is play_steps, the end order is end_steps.
#   Run:  python -B launcher/Tests/Smoke/play_smoke.py --install <new empty folder> --before-copy <new folder> --data-folder <folder> [--no-record] [--inject ignore-close|launcher-death]
#         (fake mode: EEH_SAVE_KEY under HKCU\Software\EEHRestorationTest\ and EEH_SAVE_FOLDER set; the fake test game is copied in as epic.exe, never the real game)
#         python -B launcher/Tests/Smoke/play_smoke.py --real --before-copy <new folder> --data-folder <folder> [--no-record]   (starts the REAL epic.exe twice; only the
#         runs the user approved by name; neither EEH_SAVE_* variable set). Before any write: no epic.exe runs, the builds exist, nothing is pending, the save is exported into
#         --before-copy in the SaveGuard layout (save_registry.reg, persistent\ without Logs, had_key.txt) and its hashes are printed. --inject (fake mode only) makes the run fail on purpose.

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import importlib
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import inspection_smoke as inspection
import play_smoke_session as sessions
import saves_smoke as saves

REPOSITORY = Path(__file__).resolve().parents[3]
CLI_TEMPLATE = REPOSITORY / "launcher" / "Cli" / "bin" / "{0}" / "net10.0" / "eeh-core.exe"
FAKE_TEMPLATE = REPOSITORY / "launcher" / "Tests" / "FakeGame" / "bin" / "{0}" / "net10.0"
FAKE_FILES = ["eeh-fake-game.exe", "eeh-fake-game.dll", "eeh-fake-game.deps.json", "eeh-fake-game.runtimeconfig.json"]
FAKE_RESHADE = b"EEH play smoke: a stand-in for ReShade's d3d9.dll proxy (fake install only)\n"
TEST_ID = "launcher.phase4.play_loop"
COVERS = ["system:modding.launcher"]
DISPLAY = {"width": 1280, "height": 720, "windowed": True}
EXPECTED_ARGUMENTS = ["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"]
RESHADE_ON, RESHADE_OFF = "d3d9.dll", "d3d9.dll.eeh-disabled"
ENDINGS = {"normal": (0, False), "exited_with_error": (1, True), "force_quit": (-1, False)}


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- the play summary -----
def summary_problems(context, result, dialog, ending):
    summary = (result.get("data") or {}).get("session") or {}
    exit_code, kept = ENDINGS[ending]
    wanted = {"ending": ending, "exitCode": exit_code, "sentinelKept": kept, "dialog": dialog, "arguments": EXPECTED_ARGUMENTS, "reshade": context["reshade_expected"]}
    return [f"play summary: {key} is {summary.get(key)!r}, expected {value!r}" for key, value in wanted.items() if summary.get(key) != value]


# ----- eeh-core runs and the steps -----
def core(context, command, arguments, expect_ok=True):
    run = inspection.run_core(context["cli"], command, arguments, context["environment"])
    context["commands"].append(command)
    return inspection.data_of(run), inspection.protocol_problems(run, expect_ok), run


def recovery(context, choice=None):
    data, problems, _ = core(context, "recover", {"choice": choice} if choice else {})
    return data.get("recovery") or {}, problems


def no_note_problems(context, what):
    # A normal end and a confirmed force-quit remove the sentinel (BUILD_PROMPT 5.1): recover reports nothing pending.
    report, problems = recovery(context)
    return problems + ([] if report.get("pending") is False else [f"{what}: a recovery note is pending: {report}"])


def backup_problems(context, result):
    # The session's before_play backup is still listed in Saves after the session.
    backup_id = ((result.get("data") or {}).get("session") or {}).get("backupId")
    data, problems, _ = core(context, "save-list", {})
    listed = [(entry.get("id"), entry.get("reason")) for entry in data.get("backups") or []]
    return problems + ([] if (backup_id, "before_play") in listed else [f"the before_play backup {backup_id} is not listed: {listed}"])


def reshade_files(install):
    return {name: inspection.hash_file(install / name) if (install / name).is_file() else None for name in (RESHADE_ON, RESHADE_OFF)}


def graphics(context, values):
    data, problems, _ = core(context, "graphics-set", dict(values, path=str(context["install"])))
    return data.get("options") or {}, problems


def start_step(context):
    data, problems, _ = core(context, "patch-state", {"path": str(context["install"])})
    files = context["reshade_found"] = reshade_files(context["install"])
    options, more, _ = core(context, "launch-options", {"path": str(context["install"])})
    context["display_found"], state = (options.get("options") or {}).get("display") or {}, (options.get("options") or {}).get("reshade")
    if (data.get("patch") or {}).get("state") != "patched_verified" or state == "conflict":
        return inspection.say("the start", problems + more + [f"patch-state {(data.get('patch') or {}).get('state')}, ReShade {state}: not patched_verified or in conflict"])
    wish = {"reshade": False} if state in ("on", "off") else {}
    context["reshade_expected"] = "off" if wish else state
    found, more2 = graphics(context, dict(DISPLAY, **wish))
    problems += more + more2
    off = {RESHADE_ON: None, RESHADE_OFF: files[RESHADE_ON] or files[RESHADE_OFF]} if wish else files
    if found.get("arguments") != EXPECTED_ARGUMENTS or reshade_files(context["install"]) != off:
        problems.append(f"graphics-set: arguments {found.get('arguments')}, ReShade files {reshade_files(context['install'])}, expected {off}")
    return inspection.say(f"patch-state patched_verified; graphics-set: ReShade set aside ({state}), 1280 x 720 windowed", problems)


def after_normal_problems(context, result, process_id):
    summary = (result.get("data") or {}).get("session") or {}
    listed, problems, _ = core(context, "save-list", {})
    backup = next((entry for entry in listed.get("backups", []) if entry.get("id") == summary.get("backupId")), {})
    report, more = recovery(context)
    problems += more + ([] if backup.get("reason") == "before_play" and backup.get("intact") else [f"save-list: before_play backup {summary.get('backupId')} is {backup}"])
    problems += [] if report.get("pending") is False else [f"recover: {report}"]
    if not context["real"]:
        started = (sessions.fake_events(context, process_id, "started") or [{}])[0]
        exiting = (sessions.fake_events(context, process_id, "exiting") or [{}])[0]
        if started.get("arguments") != EXPECTED_ARGUMENTS or os.path.normcase(started.get("workingDirectory") or "") != os.path.normcase(str(context["install"])):
            problems.append(f"fake game started with {started.get('arguments')} in {started.get('workingDirectory')}")
        problems += [] if sessions.fake_events(context, process_id, "close-received") and exiting.get("exitCode") == 0 else [f"fake game events: exiting {exiting}"]
        problems += [] if saves.save_now(context, "after-play-1") != context["before"] else ["the fake game's save touch did not change the scratch save"]
    return problems


def normal_play_step(context):
    result, problems = sessions.run_play(context, {"path": str(context["install"])}, lambda session, pid: sessions.dialog_pressed(context, pid, False) or sessions.close_game(context, session, pid))
    if context["play"].get("forced"):
        problems += no_note_problems(context, "Play 1 force-quit")
        return inspection.say("Play 1: ended by force-quit after the close timeout (counted as a failure below); a force-quit leaves no note, so Play 2 can run", problems)
    problems = problems or summary_problems(context, result, "dismissed", "normal") or after_normal_problems(context, result, context["seen"][-1])
    return inspection.say("Play 1: the launcher pressed Play!, WM_CLOSE, exit 0, normal end, sentinel removed, before_play backup intact", problems)


def caller_play_step(context):
    context["before_second"] = saves.save_now(context, "before-play-2")
    then = sessions.kill_game if not context["real"] else sessions.close_game
    result, problems = sessions.run_play(context, {"path": str(context["install"]), "dismissDialog": False},
                                lambda session, pid: sessions.dialog_pressed(context, pid, True) or then(context, session, pid))
    ending = "normal" if context["real"] and not context["play"].get("forced") else "force_quit" if context["play"].get("forced") else "exited_with_error"
    problems = problems or summary_problems(context, result, "left_to_caller", ending)
    if context["real"] and ending == "force_quit":
        problems += no_note_problems(context, "Play 2 force-quit")
    return inspection.say(f"Play 2: game.py's dismiss_config_dialog pressed Play! (dismissDialog false, left_to_caller), ending {ending}", problems)


def recovery_step(context):
    report, problems = recovery(context)
    sentinel = report.get("sentinel") or {}
    wanted = {"kind": "play", "step": "exited", "gameExitCode": sessions.HARD_KILL_CODE, "ending": "exited_with_error"}
    if not report.get("pending") or report.get("gameRunning") is not False or any(sentinel.get(key) != value for key, value in wanted.items()):
        problems.append(f"recover report after the kill: {report}")
    starts = len(sessions.fake_events(context, name="started"))
    result, more = sessions.run_play(context, {"path": str(context["install"])}, expect_ok=False)
    problems += more + ([] if sessions.error_code(result) == "RECOVERY_PENDING" and len(sessions.fake_events(context, name="started")) == starts else [f"play while pending: {result}"])
    restored, more = recovery(context, "restore")
    after, more2 = recovery(context)
    problems += more + more2 + ([] if after.get("pending") is False and saves.save_now(context, "after-recover") == context["before_second"] else [f"recover restore: {restored}, then {after}"])
    return inspection.say("after the hard kill: the note pending (play, exited, code 1, game not running), play refused RECOVERY_PENDING, recover restore = the save before Play 2", problems)


def force_quit_step(context):
    result, problems = sessions.run_play(context, {"path": str(context["install"])}, lambda session, pid: sessions.force_quit_game(context, session, pid))
    problems = problems or summary_problems(context, result, "dismissed", "force_quit")
    problems += [f"process {context['seen'][-1]} still runs"] if sessions.is_own_game(context, context["seen"][-1]) else []
    return inspection.say("Play 3: force-quit on stdin, exit -1, ending force_quit, sentinel removed (no recovery note), the before_play backup kept",
                          problems + no_note_problems(context, "Play 3") + backup_problems(context, result))


def error_step(context):
    install, problems = context["install"], []
    result, more = sessions.run_play(context, {"path": str(install), "speed": 2}, expect_ok=False)
    problems += more + ([] if sessions.error_code(result) == "INVALID_ARGUMENT" else [f"play with an unknown key: {sessions.error_code(result)}"])
    _, more, run = core(context, "graphics-set", {"path": str(install), "width": 100, "height": 100}, expect_ok=False)
    problems += more + ([] if sessions.error_code(run["lines"][-1] if run["lines"] else {}) == "DISPLAY_INVALID" else ["graphics-set 100 x 100 was not DISPLAY_INVALID"])
    if not context["real"]:
        managed, starts = install / "epic_Data" / "Managed", len(sessions.fake_events(context, name="started"))
        shutil.copy2(managed / "Assembly-CSharp.dll.orig", managed / "Assembly-CSharp.dll")
        result, more = sessions.run_play(context, {"path": str(install)}, expect_ok=False)
        problems += more + ([] if sessions.error_code(result) == "PATCH_NOT_READY" and len(sessions.fake_events(context, name="started")) == starts else [f"play on an unpatched install: {result}"])
        data, more, _ = core(context, "repair", {"path": str(install)})
        problems += more + ([] if (data.get("patch") or {}).get("state") == "patched_verified" else [f"repair: {data.get('patch')}"])
    return inspection.say("error paths: an unknown play key, a 100 x 100 display" + ("" if context["real"] else ", PATCH_NOT_READY then repair"), problems)


def play_steps(context):
    steps = [start_step, normal_play_step, caller_play_step]
    return steps + ([] if context["real"] else [recovery_step, force_quit_step]) + [error_step]


# ----- the end: stop only what this run started, answer the note, put ReShade, the display and the save back, compare -----
def end_play_child(context):
    session = context.get("play")
    if not session or session["child"].poll() is not None:
        return []
    sent = sessions.send_force_quit(session)
    try:
        session["child"].wait(sessions.SECONDS["end"])
        return [f"eeh-core play still ran: {'force-quit sent on its stdin' if sent else 'its stdin was already closed'}, then it ended"]
    except subprocess.TimeoutExpired:
        session["child"].kill()
        session["child"].wait(10)
        return ["eeh-core play still ran and ignored force-quit: ended through its own Popen handle"]


def stop_seen_games(context):
    stopped = [process_id for process_id in dict.fromkeys(context["seen"]) if sessions.stop_own_game(context, process_id)]
    return [f"this run's game process {process_id} ({context['install'] / 'epic.exe'}) still ran: hard-killed through its checked handle" for process_id in stopped]


def answer_pending(context):
    report, problems = recovery(context)
    if report.get("pending"):
        problems += recovery(context, "keep")[1] + [f"a recovery note was pending at the end ({(report.get('sentinel') or {}).get('step')}): answered keep"]
    return problems + ([f"recover reports inProgress: {report}"] if report.get("inProgress") else [])


def reshade_back(context):
    found, display = context.get("reshade_found"), context.get("display_found") or {}
    if found is None:
        return []
    wish = {"reshade": found[RESHADE_ON] is not None} if any(found.values()) else {}
    _, problems = graphics(context, dict({key: display[key] for key in ("width", "height", "windowed") if key in display}, **wish))
    now = reshade_files(context["install"])
    print(f"ReShade files at the start {found}, now {now}")
    return problems + ([] if now == found else ["the ReShade files did not end as found"])


def put_save_back(context):
    if saves.save_now(context, "end") == context["before"]:
        return []
    _, problems, _ = core(context, "save-restore", {"folder": str(context["before_copy"])})
    if saves.save_now(context, "end-restored") == context["before"]:
        return []
    copy = context["before_copy"]
    first = next((line for line in (copy / "save_registry.reg").read_text(encoding="utf-16").splitlines() if line.startswith("[")), "") if (copy / "save_registry.reg").is_file() else None
    if first not in (None, "[HKEY_CURRENT_USER\\" + context["key"][len("HKCU\\"):] + "]"):
        return problems + [f"NOT PUT BACK: {copy} names {first}, not {context['key']}"]
    saves.reg("delete", context["key"], "/f")
    imported = first is None or saves.reg("import", str(copy / "save_registry.reg")).returncode == 0
    database, kept = context["folder"] / saves.DATABASE, copy / "persistent" / saves.DATABASE
    shutil.copy2(kept, database) if kept.is_file() else database.unlink(missing_ok=True)
    print("!!!!! SAVE PUT BACK BY HAND from " + str(copy))
    return problems + [f"save-restore did not put the save back; by hand: reg import {imported}"]


def end_steps(context):
    problems = []
    for label, step in (("eeh-core play ended", end_play_child), ("no game of this run left", stop_seen_games), ("no recovery note pending", answer_pending),
                        ("ReShade and the display as found", reshade_back), ("the save put back", put_save_back)):
        try:
            problems += inspection.say(f"end: {label}", step(context))
        except Exception as problem:
            problems += inspection.say(f"end: {label}", [f"stopped: {problem!r}"])
    return problems


def guarded_run(context):
    problems = ["the run did not finish"]
    try:
        for step in play_steps(context):
            problems = step(context)
            if problems:
                break
    except Exception as problem:
        problems = inspection.say("the steps ran to the end", [f"the run stopped: {problem!r}"])
    finally:
        ended = end_steps(context)
    return problems + inspection.say("every close was obeyed (no force-quit needed)", context["late"]) + ended


# ----- guards, the before copy, the fake install, the ledger row and main -----
def make_context(options):
    key, folder = os.environ.get("EEH_SAVE_KEY"), os.environ.get("EEH_SAVE_FOLDER")
    cli, fake = Path(str(CLI_TEMPLATE).format(options.configuration)), Path(str(FAKE_TEMPLATE).format(options.configuration))
    if options.real and (key or folder or options.install or options.inject):
        saves.refuse("--real uses the real game and save: no --install, no --inject, and EEH_SAVE_KEY / EEH_SAVE_FOLDER unset.")
    if not options.real and (not key or not folder or not saves.short_key(key).startswith(saves.SCRATCH_ROOT) or not options.install):
        saves.refuse(f"fake mode needs --install and a scratch save: EEH_SAVE_KEY under {saves.SCRATCH_ROOT} and EEH_SAVE_FOLDER.")
    if os.path.normcase(str(options.data_folder)) == os.path.normcase(str((Path(os.environ["LOCALAPPDATA"]) / "EEHRestoration").resolve())):
        saves.refuse("--data-folder is the launcher's own data folder: give a scratch folder.")
    install = REPOSITORY if options.real else options.install.resolve()
    if not options.real and (install == REPOSITORY or REPOSITORY in install.parents or (install.exists() and any(install.iterdir()))):
        saves.refuse(f"--install {install} must be a new or empty folder outside the repository.")
    if inspection.game_is_running() or not cli.is_file() or not (options.real or (fake / FAKE_FILES[1]).is_file()):
        saves.refuse(f"epic.exe is running, or {cli} or the fake game ({fake}) is not built: run dotnet build launcher/Launcher.slnx -c {options.configuration}")
    sys.path.insert(0, str(inspection.TOOLS_FOLDER))
    work = options.before_copy.parent / (options.before_copy.name + "-checks")
    work.mkdir(parents=True, exist_ok=True)
    return {"key": saves.short_key(key) if key else saves.REAL_KEY, "folder": Path(folder) if folder else saves.REAL_FOLDER, "cli": cli, "fake_build": fake,
            "environment": dict(os.environ, EEH_DATA_FOLDER=str(options.data_folder)), "data_folder": options.data_folder, "install": install, "real": options.real,
            "work": work, "before_copy": options.before_copy, "inject": options.inject, "game": importlib.import_module("eeh.game"), "commands": [], "seen": [], "late": []}


def take_before_copy(context):
    copy = context["before_copy"]
    report, problems = recovery(context)
    if problems or report.get("pending") or report.get("inProgress") or (copy.exists() and any(copy.iterdir())):
        saves.refuse(f"a recovery note is pending or running ({report.get('pending')}, {report.get('inProgress')}), or --before-copy {copy} is not new or empty.")
    copy.mkdir(parents=True, exist_ok=True)
    had = saves.reg("export", context["key"], str(copy / "save_registry.reg"), "/y").returncode == 0
    if context["folder"].is_dir():
        shutil.copytree(context["folder"], copy / "persistent", ignore=lambda _, names: [name for name in names if name == "Logs"])
    (copy / "had_key.txt").write_text("1" if had else "0")
    context["before"] = before = saves.save_now(context, "before")
    kept = copy / "persistent" / saves.DATABASE
    if before["key"] != had or before["db"] != (inspection.hash_file(kept) if kept.is_file() else None):
        saves.refuse("the before copy does not match the save read again.")
    raw = inspection.hash_file(copy / "save_registry.reg") if had else None
    print(f"before copy in {copy}: {saves.describe(before)} (sorted lines SHA-256 {before['lines']}, raw export {raw}, db SHA-256 {before['db']})")


def build_fake_install(context):
    install, build, game = context["install"], context["fake_build"], REPOSITORY / "epic_Data"
    (install / "epic_Data" / "Managed").mkdir(parents=True)
    for name in FAKE_FILES:
        shutil.copy2(build / name, install / name)
    shutil.copy2(build / FAKE_FILES[0], install / "epic.exe")
    shutil.copy2(game / "mainData", install / "epic_Data" / "mainData")
    for file in (game / "Managed").iterdir():
        if file.is_file():
            shutil.copy2(file, install / "epic_Data" / "Managed" / file.name)
    (install / RESHADE_ON).write_bytes(FAKE_RESHADE)
    control = {"maximumSeconds": sessions.SECONDS["fake_lifetime"], "touchSaveKey": context["key"], "touchSaveFolder": str(context["folder"]), "ignoreClose": context["inject"] == "ignore-close"}
    (install / "fake_game.json").write_text(json.dumps(control), encoding="utf-8")
    data, problems, _ = core(context, "repair", {"path": str(install)})
    if problems or (data.get("patch") or {}).get("state") != "patched_verified":
        saves.refuse(f"repair of the fake install did not end patched_verified: {problems} {data.get('patch')}")
    print(f"fake install in {install}: the fake game as epic.exe, the real mainData and Managed copied (read only), a stand-in d3d9.dll; repaired: patched_verified")


def leftovers(context):
    sentinel = (context["data_folder"] / "session.sentinel").exists()
    alive = [process_id for process_id in dict.fromkeys(context["seen"]) if sessions.is_own_game(context, process_id)]
    problems = ([f"session.sentinel is left in {context['data_folder']}"] if sentinel else []) + [f"game process {process_id} still runs" for process_id in alive]
    after = saves.save_now(context, "final")
    for label, save in (("before", context["before"]), ("after", after)):
        print(f"the save {label}: sorted lines SHA-256 {save['lines']}, db SHA-256 {save['db']}, key {save['key']}")
    problems += [] if after == context["before"] else [f"the save is {saves.describe(after)}, before {saves.describe(context['before'])}"]
    return inspection.say("end: the save identical to the before copy (sorted lines, db bytes, key presence), no sentinel, no game left", problems)


def finish(options, context, problems):
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    where = "the real game and save" if context["real"] else f"the fake test game and a scratch save ({context['key']})"
    notes = (f"eeh-core play on {where}: Play 1 (the launcher's dialog dismissal, WM_CLOSE, normal end), Play 2 (game.py's dismiss_config_dialog, dismissDialog false)"
             + ("" if context["real"] else ", a hard kill, the recovery note, RECOVERY_PENDING, recover restore, Play 3 force-quit, PATCH_NOT_READY and repair")
             + f", error paths; ReShade and the display put back as found; the save put back identical ({saves.describe(context['before'])}). {len(context['commands'])} eeh-core runs."
             + ("" if passed else " FAILED: " + " | ".join(problems)[:1500]))
    if options.no_record:
        print("--no-record: the ledger was not written")
        return 0 if passed else 1
    row = importlib.import_module("eeh.ledger").record(TEST_ID, passed, COVERS if passed and context["real"] else [], None, notes)
    print("ledger row: " + json.dumps(row))
    return 0 if passed else 1


def main():
    parser = argparse.ArgumentParser(description="Phase 4 smoke: the play loop through eeh-core play (fake test game, or --real for the approved runs only).")
    parser.add_argument("--install", type=Path)
    parser.add_argument("--before-copy", type=Path, required=True)
    parser.add_argument("--data-folder", type=Path, required=True)
    parser.add_argument("--configuration", choices=["Release", "Debug"], default="Release")
    parser.add_argument("--real", action="store_true")
    parser.add_argument("--inject", choices=["ignore-close", "launcher-death"])
    parser.add_argument("--no-record", action="store_true")
    options = parser.parse_args()
    options.before_copy, options.data_folder = options.before_copy.resolve(), options.data_folder.resolve()
    context = make_context(options)
    take_before_copy(context)
    if not context["real"]:
        build_fake_install(context)
    problems = guarded_run(context)
    return finish(options, context, problems + leftovers(context))


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())
