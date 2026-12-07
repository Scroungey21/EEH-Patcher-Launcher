# FILE: launcher/Tests/Smoke/save_parity_smoke.py
# WHAT: The Phase 3 handover parity test (BUILD_PROMPT 8): runs the old and the new restoration/tools eeh/saveguard.py side by side in scratch copies against two scratch registry keys and scratch LocalLow folders, feeds both the same five saves, and compares export_save layouts, import_save and reset_save results, the SaveGuard round trips (clean, a fixture, current, a failing body) and recover() with a planted sentinel, proves the real save did not change, then records one row in the test ledger.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/inspection_smoke.py, launcher/Cli/Program.cs, restoration/tools/eeh/saveguard.py, restoration/tools/eeh/core.py, restoration/tools/eeh/ledger.py
# EDIT HERE: the inputs are make_inputs; the logged differences of the handover are new_only_problems; TEST_ID names the ledger row.
# WHY LONG: about 40 lines are DRIVER, the code each side runs inside its own tools copy (python -c), kept next to the rounds that read its answers; six rounds of old-against-new checks.
#   Run:  python -B launcher/Tests/Smoke/save_parity_smoke.py --old-tools <folder> --new-tools <folder> --work <empty scratch folder> [--no-record]
#   Each side gets its own copy of the tools in --work whose eeh/paths.py is overridden (REG_KEY = HKCU\Software\EEHRestorationTest\parity-<stamp>-<side>\..., PERSISTENT
#   = <work>\<side>\LocalLow; RUNS, DATA_DIR and FIXTURES follow the copy; GAME = EEH_GAME_DIR = <work>\<side>\game). A probe proves every path before anything runs.
#   Every folder the old side imports names that side's scratch key (old import_save runs reg import as is). The scratch keys are deleted at the end, also on failure.

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import hashlib
import importlib
import json
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

sys.dont_write_bytecode = True
import inspection_smoke as inspection

REPOSITORY = Path(__file__).resolve().parents[3]
TEST_ID = "launcher.phase3.parity_save_lifecycle"
DEFAULT_CLI = REPOSITORY / "launcher" / "Cli" / "bin" / "Release" / "net10.0" / "eeh-core.exe"
REAL_KEY = r"HKCU\Software\Zadzen Games\Elements: Epic Heroes"
REAL_FOLDER = Path(os.environ["USERPROFILE"]) / "AppData" / "LocalLow" / "Zadzen Games" / "Elements_ Epic Heroes"
SCRATCH_ROOT = "HKCU\\Software\\EEHRestorationTest\\"
FIXTURE = REPOSITORY / "restoration" / "fixtures" / "returning_l14"
SECOND_SAVE = REPOSITORY / "restoration" / "runs" / "20261205_194538_scn_save_progress_kill" / "save_after"
SIDES = ("old", "new")
OWN_VARIABLES = ("EEH_GAME_DIR", "EEH_DATA_FOLDER", "EEH_CORE", "EEH_SAVE_KEY", "EEH_SAVE_FOLDER")
SYNTHETIC = ("Windows Registry Editor Version 5.00\n\n[HKEY_CURRENT_USER\\Software\\Zadzen Games\\Elements: Epic Heroes]\n\"name_h1\"=\"synthetic\"\n"
             "\"count_h2\"=dword:0000002a\n\"blob_h3\"=hex:" + ",".join(f"{n:02x}" for n in range(60)) + "\n\n")
# Runs inside one side's tools copy: python -B -c DRIVER <operation> <json>; prints one JSON line last. "guard" snapshots the save inside the guard and
# then writes a marker value and a new eeh_local.db, as a game run would.
DRIVER = r'''
import json, subprocess, sys
from pathlib import Path
from eeh import paths, saveguard
operation, args = sys.argv[1], json.loads(sys.argv[2])
def inside(folder):
    folder.mkdir(parents=True)
    if subprocess.run(["reg", "query", paths.REG_KEY], capture_output=True).returncode == 0:
        subprocess.run(["reg", "export", paths.REG_KEY, str(folder / "save_registry.reg"), "/y"], capture_output=True, check=True)
    if (paths.PERSISTENT / "eeh_local.db").exists():
        (folder / "persistent").mkdir()
        (folder / "persistent" / "eeh_local.db").write_bytes((paths.PERSISTENT / "eeh_local.db").read_bytes())
    subprocess.run(["reg", "add", paths.REG_KEY, "/v", "parity_marker_h9", "/t", "REG_SZ", "/d", "written in the guard", "/f"], capture_output=True, check=True)
    paths.PERSISTENT.mkdir(parents=True, exist_ok=True)
    (paths.PERSISTENT / "eeh_local.db").write_bytes(b"written in the guard")
    if args.get("fail"):
        raise RuntimeError("the guarded body failed on purpose")
def guard():
    try:
        with saveguard.SaveGuard(Path(args["run"]), args["profile"]):
            inside(Path(args["inside"]))
    except RuntimeError as problem:
        if "on purpose" not in str(problem):
            raise
calls = {"export": lambda: saveguard.export_save(Path(args["folder"])), "import": lambda: saveguard.import_save(Path(args["folder"])),
         "reset": lambda: saveguard.reset_save(Path(args["folder"])), "key": saveguard.key_exists, "recover": saveguard.recover, "guard": guard}
try:
    print(json.dumps({"ok": True, "value": calls[operation]()}))
except Exception as problem:
    print(json.dumps({"ok": False, "error": f"{type(problem).__name__}: {problem}"}))
'''


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- the registry (scratch keys only, except one read-only export of the real key) and canonical lines -----
def reg(*arguments):
    return subprocess.run(["reg", *arguments], capture_output=True, text=True)


def scratch_only(key):
    if not key.startswith(SCRATCH_ROOT) or len(key) <= len(SCRATCH_ROOT):
        raise SystemExit(f"refusing to write {key}: not under {SCRATCH_ROOT}")
    return key


def full_name(key):
    return "HKEY_CURRENT_USER\\" + key[len("HKCU\\"):]


def lines_sha(text, values=True):
    lines = sorted(line for line in text.splitlines()[1:] if line.strip())
    root = next((line[1:].split("]")[0] for line in text.splitlines() if line.startswith("[")), "")
    if values:
        lines = sorted("[*" + line[1 + len(root):] if line.startswith("[" + root) else line for line in lines)
    return hashlib.sha256("\n".join(lines).encode("utf-8")).hexdigest().upper()


def retarget(text, key):
    root = next(line[1:].split("]")[0] for line in text.splitlines() if line.startswith("["))
    brackets = [line for line in text.splitlines() if line.startswith("[")]
    if any(not (line == f"[{root}]" or line.startswith(f"[{root}\\")) for line in brackets):
        raise SystemExit(f"a .reg holds a bracket line outside its root {root}")
    return "\n".join("[" + full_name(key) + line[1 + len(root):] if line.startswith("[") else line for line in text.split("\n"))


def exported_text(key, file):
    file.parent.mkdir(parents=True, exist_ok=True)
    return file.read_text(encoding="utf-16", errors="replace") if reg("export", key, str(file), "/y").returncode == 0 else None


def tree(folder):
    folder = Path(folder)
    if not folder.is_dir():
        return None
    return {path.relative_to(folder).as_posix() + ("/" if path.is_dir() else ""): inspection.hash_file(path) if path.is_file() else "" for path in sorted(folder.rglob("*"))}


def live_state(side):
    text = exported_text(side["key"], side["root"] / "probe" / f"{time.monotonic_ns()}.reg")
    database = side["folder"] / "eeh_local.db"
    return {"key": text is not None, "values": lines_sha(text) if text else None, "db": inspection.hash_file(database) if database.is_file() else None,
            "tree": tree(side["folder"])}


def folder_state(folder):
    registry = Path(folder) / "save_registry.reg"
    files = {name: value for name, value in (tree(folder) or {}).items() if name != "save_registry.reg"}
    return {"values": lines_sha(registry.read_text(encoding="utf-16", errors="replace")) if registry.is_file() else None, "tree": files}


# ----- the inputs, seeding a side and running its tools -----
def make_inputs():
    if not SECOND_SAVE.is_dir() or not FIXTURE.is_dir():
        raise SystemExit(f"{FIXTURE} or {SECOND_SAVE} is missing")
    text = lambda folder: (folder / "save_registry.reg").read_text(encoding="utf-16")
    database = lambda folder: (folder / "persistent" / "eeh_local.db").read_bytes()
    inputs = {"A": (text(FIXTURE), {"eeh_local.db": database(FIXTURE), "Logs/Log#1.txt": b"log"}),
              "B": (text(SECOND_SAVE), {"eeh_local.db": database(SECOND_SAVE), "Logs/Log#2.txt": b"log"}),
              "C": (SYNTHETIC, {"eeh_local.db": b"synthetic db", "extra.bin": b"\x00\x01", "sub/keep.txt": b"k", "sub/logs/y.txt": b"y", "Logs/x.txt": b"x"}),
              "D": (None, None), "E": (text(FIXTURE), {"Logs/only.txt": b"only logs"})}
    if lines_sha(inputs["A"][0]) == lines_sha(inputs["B"][0]):
        raise SystemExit("inputs A and B are the same save, so a restore that did nothing could pass")
    return inputs


def expected_state(save):
    text, files = save
    database = (files or {}).get("eeh_local.db")
    return {"key": text is not None, "values": lines_sha(text) if text else None, "db": hashlib.sha256(database).hexdigest().upper() if database else None}


def seed(side, save, label):
    key, (text, files) = scratch_only(side["key"]), save
    if reg("query", key).returncode == 0 and reg("delete", key, "/f").returncode != 0:
        raise SystemExit(f"could not delete {key}")
    if text is not None:
        copy = side["root"] / "seed" / f"{label}-{time.monotonic_ns()}.reg"
        copy.parent.mkdir(parents=True, exist_ok=True)
        copy.write_text(retarget(text, key), encoding="utf-16")
        if reg("import", str(copy)).returncode != 0:
            raise SystemExit(f"could not seed {key} from {copy}")
    shutil.rmtree(side["folder"], ignore_errors=True)
    for name, data in (files or {}).items():
        (side["folder"] / name).parent.mkdir(parents=True, exist_ok=True)
        (side["folder"] / name).write_bytes(data)


def profile_folder(side, save, label):
    folder = side["root"] / "profiles" / label
    (folder / "persistent").mkdir(parents=True)
    (folder / "save_registry.reg").write_text(retarget(save[0], side["key"]), encoding="utf-16")
    (folder / "persistent" / "eeh_local.db").write_bytes(save[1]["eeh_local.db"])
    (folder / "had_key.txt").write_text("1")
    return folder


def names_own_key(side, folder):
    registry = Path(folder) / "save_registry.reg"
    first = next((line for line in registry.read_text(encoding="utf-16").splitlines() if line.startswith("[")), "") if registry.is_file() else ""
    if registry.is_file() and first != f"[{full_name(side['key'])}]":
        raise SystemExit(f"refusing: {registry} names {first}, not the {side['name']} scratch key")


def call(side, operation, **arguments):
    if operation in ("import", "guard") and side["name"] == "old":
        names_own_key(side, arguments.get("folder") or arguments.get("profile"))
    if operation == "recover" and inspection.game_is_running():
        raise SystemExit("epic.exe is running: the old recover() would kill it. Nothing was run.")
    finished = subprocess.run([sys.executable, "-B", "-c", DRIVER, operation, json.dumps(arguments)], cwd=side["tools"], env=side["env"], capture_output=True,
                              text=True, encoding="utf-8", timeout=900)
    lines = [line for line in finished.stdout.splitlines() if line.strip()]
    answer = json.loads(lines[-1]) if lines and lines[-1].startswith("{") else {"ok": False, "error": f"no answer: {finished.stderr.strip()[-300:]}"}
    return answer


# ----- one side: tools copy, overridden paths, environment and the probe -----
def prepare_side(name, tools, options, stamp):
    root = options.work / name
    key = f"{SCRATCH_ROOT}parity-{stamp}-{name}\\Elements: Epic Heroes"
    shutil.copytree(tools, root / "tools", ignore=shutil.ignore_patterns("__pycache__", "re-agent.yaml"))
    with open(root / "tools" / "eeh" / "paths.py", "a", encoding="utf-8") as stream:
        stream.write(f"\n# save_parity_smoke.py: scratch overrides\nREG_KEY = r\"{key}\"\nPERSISTENT = Path(r\"{root / 'LocalLow'}\")\n")
    (root / "game").mkdir()
    environment = {k: v for k, v in os.environ.items() if k not in OWN_VARIABLES}
    environment.update(EEH_GAME_DIR=str(root / "game"), PYTHONDONTWRITEBYTECODE="1")
    if name == "new":
        environment.update(EEH_CORE=str(options.cli), EEH_DATA_FOLDER=str(root / "core-data"), EEH_SAVE_KEY=key, EEH_SAVE_FOLDER=str(root / "LocalLow"))
    return {"name": name, "root": root, "tools": root / "tools", "key": key, "folder": root / "LocalLow", "game": root / "game", "env": environment}


def probe_problems(side, work):
    probe = "from eeh import paths; print(paths.REG_KEY); [print(p) for p in (paths.PERSISTENT, paths.RUNS, paths.GAME, paths.DATA_DIR, paths.BACKUPS, paths.FIXTURES)]"
    finished = subprocess.run([sys.executable, "-B", "-c", probe], cwd=side["tools"], env=side["env"], capture_output=True, text=True)
    found = finished.stdout.splitlines()
    if finished.returncode != 0 or len(found) != 7:
        return [f"{side['name']}: cannot read eeh.paths: {finished.stderr.strip()[:200]}"]
    problems = [] if found[0] == side["key"] and found[0].startswith(SCRATCH_ROOT) else [f"{side['name']}: REG_KEY is {found[0]}"]
    problems += [f"{side['name']}: {path} is outside {work}" for path in found[1:] if not Path(path).resolve().is_relative_to(work)]
    if side["name"] == "new" and not side["env"]["EEH_SAVE_KEY"].startswith(SCRATCH_ROOT):
        problems.append("new: EEH_SAVE_KEY is not a scratch key")
    return problems


# ----- the rounds: each compares old with new and with the expected save -----
def same(label, found, problems):
    if found["old"] != found["new"]:
        problems.append(f"{label}: old {json.dumps(found['old'])[:300]} new {json.dumps(found['new'])[:300]}")


def errors_of(answers, label):
    return [f"{label} ({name}): {answer['error']}" for name, answer in answers.items() if not answer["ok"]]


def export_round(sides, name, save):
    problems, live = [], {}
    for side in sides.values():
        seed(side, save, name)
        live[side["name"]] = live_state(side)
    answers = {s["name"]: call(s, "export", folder=str(s["root"] / "export" / name)) for s in sides.values()}
    found = {s["name"]: folder_state(s["root"] / "export" / name) for s in sides.values()}
    same(f"export_save {name}", found, problems)
    expected = expected_state(save)
    if found["old"]["values"] != expected["values"] or found["old"]["tree"].get("persistent/eeh_local.db") != expected["db"]:
        problems.append(f"export_save {name}: the export is not the seeded save")
    problems += [f"export_save {name} ({n}): the live save changed" for n, s in sides.items() if live_state(s) != live[n]]
    return errors_of(answers, f"export_save {name}") + problems


def import_round(sides, name, save, other_name, other):
    problems, found = [], {}
    for side in sides.values():
        seed(side, other, other_name)
        start = live_state(side)
        answer = call(side, "import", folder=str(side["root"] / "export" / name))
        found[side["name"]] = live_state(side)
        problems += errors_of({side["name"]: answer}, f"import_save {name} over {other_name}")
        if {k: found[side["name"]][k] for k in ("key", "values", "db")} != expected_state(save):
            problems.append(f"import_save {name} ({side['name']}): the live save is not {name}")
        if expected_state(save) != expected_state(other) and start == found[side["name"]]:
            problems.append(f"import_save {name} ({side['name']}): the live save did not change")
    same(f"import_save {name} over {other_name}", found, problems)
    return problems


def reset_round(sides, name, save):
    problems, found = [], {}
    for side in sides.values():
        seed(side, save, name)
        answer = call(side, "reset", folder=str(side["root"] / "reset" / name))
        state = live_state(side)
        back = call(side, "import", folder=str(side["root"] / "reset" / name))
        undone = {k: v for k, v in live_state(side).items() if k != "tree"}
        found[side["name"]] = {"backup": folder_state(side["root"] / "reset" / name), "after": state}
        problems += errors_of({side["name"]: answer, side["name"] + " undo": back}, f"reset_save {name}")
        if state["key"] or state["db"] or found[side["name"]]["backup"] != folder_state(side["root"] / "export" / name):
            problems.append(f"reset_save {name} ({side['name']}): key {state['key']}, db {state['db']}, or the backup is not the export")
        if undone != expected_state(save):
            problems.append(f"reset_save {name} ({side['name']}): import_save of the backup did not give the save back")
    same(f"reset_save {name}", found, problems)
    return problems


def missing_round(sides, save):
    problems, found = [], {}
    for side in sides.values():
        seed(side, save, "missing")
        answer = call(side, "import", folder=str(side["root"] / "no-such-folder"))
        found[side["name"]] = live_state(side)
        problems += errors_of({side["name"]: answer}, "import_save of a missing folder")
        if found[side["name"]]["key"] or found[side["name"]]["db"]:
            problems.append(f"import_save of a missing folder ({side['name']}): key or db left")
    same("import_save of a missing folder (no key, no db, the other LocalLow files kept)", found, problems)
    return problems


def guard_round(sides, inputs, label, profile, expected_inside, fail=False):
    problems, found = [], {}
    for side in sides.values():
        seed(side, inputs["A"], "guard")
        chosen = str(profile_folder(side, inputs["B"], label)) if profile == "fixture" else profile
        run = side["root"] / "runs" / f"guard_{label}"
        answer = call(side, "guard", run=str(run), profile=chosen, inside=str(side["root"] / "inside" / label), fail=fail)
        inside = folder_state(side["root"] / "inside" / label)
        found[side["name"]] = {k: folder_state(run / k) for k in ("save_before", "save_after")} | {"inside": inside, "live": live_state(side)}
        problems += errors_of({side["name"]: answer}, f"SaveGuard {label}")
        sentinel = (side["root"] / "runs" / ".guard_active").exists()
        if {k: v for k, v in found[side["name"]]["live"].items() if k != "tree"} != expected_state(inputs["A"]) or sentinel:
            problems.append(f"SaveGuard {label} ({side['name']}): the save was not put back, or .guard_active stayed")
        if inside["values"] != expected_inside["values"] or inside["tree"].get("persistent/eeh_local.db") != expected_inside["db"]:
            problems.append(f"SaveGuard {label} ({side['name']}): the save inside the guard is not the {profile} profile")
    same(f"SaveGuard {label}", found, problems)
    return problems


def recover_round(sides, inputs):
    problems, found = [], {}
    for side in sides.values():
        seed(side, inputs["A"], "recover")
        before = side["root"] / "runs" / "killed" / "save_before"
        problems += errors_of({side["name"]: call(side, "export", folder=str(before))}, "recover setup")
        seed(side, inputs["B"], "recover-left")
        (side["root"] / "runs" / ".guard_active").write_text(str(before))
        (side["game"] / "eeh_test").mkdir()
        (side["game"] / "eeh_test" / "scenario.txt").write_text("quit")
        (side["game"] / "d3d9.dll.eeh-disabled").write_bytes(b"reshade")
        if side["name"] == "new":
            (side["root"] / "core-data" / "session.sentinel").write_text(json.dumps({"kind": "operation", "operation": "save_restore", "profileId": "x", "step": "writing-save"}))
        answer = call(side, "recover")
        found[side["name"]] = {"live": live_state(side), "game": tree(side["game"]), "sentinel": (side["root"] / "runs" / ".guard_active").exists()}
        problems += errors_of({side["name"]: answer}, "recover()") + ([] if answer.get("value") is True else [f"recover() ({side['name']}) answered {answer}"])
        if {k: v for k, v in found[side["name"]]["live"].items() if k != "tree"} != expected_state(inputs["A"]) or (side["root"] / "core-data" / "session.sentinel").exists():
            problems.append(f"recover() ({side['name']}): the save_before save is not live, or the core's session.sentinel stayed")
        if found[side["name"]]["game"] != {"d3d9.dll": hashlib.sha256(b"reshade").hexdigest().upper()} or found[side["name"]]["sentinel"]:
            problems.append(f"recover() ({side['name']}): game folder {found[side['name']]['game']}, .guard_active left {found[side['name']]['sentinel']}")
    same("recover(): save_before back, eeh_test removed, d3d9.dll back, sentinel removed", found, problems)
    return problems


def new_only_problems(sides, inputs):
    new, problems = sides["new"], []
    seed(new, inputs["B"], "real-fixture")
    answer = call(new, "import", folder=str(FIXTURE))
    if not answer["ok"] or {k: v for k, v in live_state(new).items() if k != "tree"} != expected_state(inputs["A"]):
        problems.append(f"new import_save of the real fixture (it names the real key) did not land in the scratch key: {answer}")
    busy = new["root"] / "export" / "A"
    refused, accepted = call(new, "export", folder=str(busy)), call(sides["old"], "export", folder=str(sides["old"]["root"] / "export" / "A"))
    if refused["ok"] or "INVALID_ARGUMENT" not in refused["error"] or not accepted["ok"]:
        problems.append(f"export into a non-empty folder: new {refused}, old {accepted} (expected: new refuses, old writes)")
    data = new["root"] / "core-data"
    if not list((data / "backups" / "saves").glob("*/*")) or not (data / "profiles" / "active.json").is_file():
        problems.append("new: no data-folder backups or no adopted profile in its own data folder")
    return problems


# ----- the run, the real save watch, the ledger row and the clean-up -----
def real_save(work):
    text = exported_text(REAL_KEY, work / "real-watch" / f"{time.monotonic_ns()}.reg")
    database = REAL_FOLDER / "eeh_local.db"
    return {"lines": lines_sha(text, values=False) if text else None, "db": inspection.hash_file(database) if database.is_file() else None}


def canonical_text(side, text):
    # the synthetic save as reg.exe exports it (its REG_BINARY wraps), so every expected value is in reg.exe's own form
    seed(side, (text, None), "canonical")
    return exported_text(side["key"], side["root"] / "seed" / "canonical-export.reg")


def rounds(sides, inputs):
    inputs["C"] = (canonical_text(sides["old"], inputs["C"][0]), inputs["C"][1])
    names = list(inputs)
    problems = []
    for index, name in enumerate(names):
        problems += inspection.say(f"export_save {name}: same layout, values and files", export_round(sides, name, inputs[name]))
        other = names[(index + 1) % len(names)]
        problems += inspection.say(f"import_save {name} over {other}: same live save", import_round(sides, name, inputs[name], other, inputs[other]))
        problems += inspection.say(f"reset_save {name}: backup = export, first launch, undo gives it back", reset_round(sides, name, inputs[name]))
    problems += inspection.say("import_save of a missing folder", missing_round(sides, inputs["C"]))
    first = {"values": None, "db": None}
    for label, profile, inside, fail in (("clean", "clean", first, False), ("fixture", "fixture", expected_state(inputs["B"]), False),
                                         ("current", "current", expected_state(inputs["A"]), False), ("failing", "current", expected_state(inputs["A"]), True)):
        problems += inspection.say(f"SaveGuard {label}: same before/after/inside, the save put back", guard_round(sides, inputs, label, profile, inside, fail))
    problems += inspection.say("recover() with a planted .guard_active", recover_round(sides, inputs))
    return problems + inspection.say("new only (logged differences): real-key file lands in scratch, non-empty export refused, own data folder", new_only_problems(sides, inputs))


def clean_up(sides):
    left = []
    for side in sides.values():
        parent = scratch_only(side["key"].rsplit("\\", 1)[0])
        if reg("query", parent).returncode == 0 and reg("delete", parent, "/f").returncode != 0:
            left.append(parent)
        print(f"deleted scratch key {parent}" if parent not in left else f"COULD NOT DELETE {parent}")
    return left


def record_result(passed, notes):
    sys.path.insert(0, str(inspection.TOOLS_FOLDER))
    return importlib.import_module("eeh.ledger").record(TEST_ID, passed, [], None, notes)


def main():
    parser = argparse.ArgumentParser(description="Phase 3 parity: old and new restoration/tools saveguard.py on scratch saves.")
    for name in ("--old-tools", "--new-tools", "--work"):
        parser.add_argument(name, type=Path, required=True)
    parser.add_argument("--cli", type=Path, default=DEFAULT_CLI)
    parser.add_argument("--no-record", action="store_true")
    options = parser.parse_args()
    options.work = options.work.resolve()
    if inspection.game_is_running() or not options.cli.is_file() or (options.work.exists() and any(options.work.iterdir())):
        raise SystemExit("refused: epic.exe runs, the Release eeh-core is missing, or --work is not new or empty")
    stamp, started = time.strftime("%Y%m%d%H%M%S"), time.monotonic()
    sides = {name: prepare_side(name, tools, options, stamp) for name, tools in (("old", options.old_tools), ("new", options.new_tools))}
    problems = [p for side in sides.values() for p in probe_problems(side, options.work)]
    if problems:
        raise SystemExit("refusing to run: " + "; ".join(problems))
    real = real_save(options.work)
    try:
        problems = rounds(sides, make_inputs())
    finally:
        left = clean_up(sides)
    problems += inspection.say("the real save did not change; the scratch keys are gone", ([] if real_save(options.work) == real else ["the real save changed"]) + left)
    return finish(options, problems, real, round(time.monotonic() - started))


def finish(options, problems, real, seconds):
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    notes = (f"Old vs new restoration/tools eeh/saveguard.py (new = eeh-core save-state/save-backup/save-restore/save-reset/recover) in scratch copies, two scratch keys: five "
             f"saves (fixture returning_l14, a different save_after, synthetic with REG_BINARY/DWORD and nested logs, no save, key with only Logs): export_save layouts, "
             f"values lines and files equal; import_save and import_save of a missing folder give equal live saves; reset_save backups equal the exports, first launch, undo "
             f"gives the save back; SaveGuard clean/fixture/current/failing body equal and put back; recover() with a planted .guard_active (and a core session.sentinel on the "
             f"new side) equal. Logged differences: the new side refuses a non-empty export folder and keeps its own data-folder backups and adopted profile; it writes a "
             f"real-key fixture into its scratch key. Real save unchanged (lines {str(real['lines'])[:16]}, db {str(real['db'])[:16]}). {seconds} s." + ("" if passed else " FAILED."))
    if options.no_record:
        print("--no-record: the ledger was not written")
        return 0 if passed else 1
    print("ledger row: " + json.dumps(record_result(passed, notes if passed else notes + " " + " | ".join(problems)[:1500])))
    return 0 if passed else 1


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())
