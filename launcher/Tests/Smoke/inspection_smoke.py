# FILE: launcher/Tests/Smoke/inspection_smoke.py
# WHAT: The Phase 1 smoke script: runs eeh-core detect, patch-state and check-files against the real install, checks the JSON-line protocol and today's known values with its own hashes, proves that no byte of the game folder (or the restoration folder, or the registry key's write time) changed, then records one row in the test ledger.
# ROLE: smoke
# TALKS TO: launcher/Cli/Program.cs, restoration/tools/eeh/ledger.py
# EDIT HERE: PATCH_FILES and the expected values in the *_problems functions when a later phase changes what the real install should show; TEST_ID names the ledger row.
#   Run:  python -B launcher/Tests/Smoke/inspection_smoke.py [--no-record] [--install <folder>] [--cli <eeh-core.exe>]
#   Needs only the Python standard library and a built eeh-core.exe (Release, else Debug). Reads the game, never writes it. The one write is the ledger row, made through
#   restoration/tools/eeh/ledger.py record() after every check ran; --no-record prints the verdict and writes nothing. Run it with -B so Python leaves no __pycache__ in restoration/tools.

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import hashlib
import importlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import winreg
from pathlib import Path

sys.dont_write_bytecode = True

REPOSITORY = Path(__file__).resolve().parents[3]
CLI_FOLDER = REPOSITORY / "launcher" / "Cli" / "bin"
TOOLS_FOLDER = REPOSITORY / "restoration" / "tools"
TEST_ID = "launcher.phase1.inspect_real_install"
REGISTRY_KEY = r"Software\Zadzen Games\Elements: Epic Heroes"
SKIPPED_NAMES = {"re-agent.yaml"}
PATCH_FILES = ["epic_Data/Managed/Assembly-CSharp.dll", "epic_Data/Managed/EEHOffline.dll"]
LIVE_PATH, ORIGINAL_PATH, HELPER_PATH = PATCH_FILES[0], "epic_Data/Managed/Assembly-CSharp.dll.orig", PATCH_FILES[1]
ERROR_CODE = re.compile(r"^[A-Z]+(_[A-Z]+)*$")
LEDGER_ROW_PATH = "restoration/data/results.jsonl"
WINDOWS_TIMEOUT_SECONDS = 180


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- the snapshot: sha256, size and write time of every file, plus the registry key's last write -----
def load_baseline(install):
    folders = sorted((install / "restoration" / "backups").glob("baseline_*"))
    manifest = folders[-1] / "game_files_manifest.json"
    return json.loads(manifest.read_text(encoding="utf-8-sig"))


def hash_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as stream:
        for block in iter(lambda: stream.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def snapshot_paths(install, rows):
    roots = [name for name in (row["path"] for row in rows) if "/" not in name]
    found = [install / name for name in roots]
    for folder in ("epic_Data", "restoration"):
        found += [path for path in (install / folder).rglob("*") if path.is_file()]
    return [path for path in found if path.name.lower() not in SKIPPED_NAMES]


def registry_stamp():
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, REGISTRY_KEY, 0, winreg.KEY_READ) as key:
            subkeys, values, written = winreg.QueryInfoKey(key)
        return f"last write {written}, {values} values, {subkeys} subkeys"
    except OSError as problem:
        return f"unreadable: {problem}"


def take_snapshot(install, rows):
    files = {}
    for path in snapshot_paths(install, rows):
        status = path.stat()
        files[path.relative_to(install).as_posix()] = (hash_file(path), status.st_size, status.st_mtime_ns)
    return {"files": files, "registry": registry_stamp()}


def differences(before, after):
    found = []
    for name in sorted(set(before["files"]) | set(after["files"])):
        if before["files"].get(name) != after["files"].get(name):
            found.append(f"{name}: {before['files'].get(name)} -> {after['files'].get(name)}")
    if before["registry"] != after["registry"]:
        found.append(f"registry key: {before['registry']} -> {after['registry']}")
    return found


# ----- running eeh-core and checking its JSON lines -----
def find_cli(argument):
    if argument:
        return Path(argument)
    for configuration in ("Release", "Debug"):
        candidate = CLI_FOLDER / configuration / "net10.0" / "eeh-core.exe"
        if candidate.is_file():
            return candidate
    raise SystemExit("eeh-core.exe is not built: run dotnet build launcher/Launcher.slnx -c Release")


def run_core(cli, command, arguments, environment):
    started = time.monotonic()
    command_line = [str(cli), command, "--json-args", json.dumps(arguments)]
    finished = subprocess.run(command_line, capture_output=True, text=True, encoding="utf-8", env=environment, timeout=WINDOWS_TIMEOUT_SECONDS)
    lines, unreadable = [], []
    for text in finished.stdout.splitlines():
        try:
            lines.append(json.loads(text))
        except ValueError:
            unreadable.append(text[:80])
    return {"command": command, "lines": lines, "unreadable": unreadable, "exit": finished.returncode, "stderr": finished.stderr.strip(),
            "seconds": round(time.monotonic() - started, 2)}


def protocol_problems(run, expect_ok):
    name, lines = run["command"], run["lines"]
    problems = [f"{name}: stdout line is not JSON: {text}" for text in run["unreadable"]]
    results = [line for line in lines if line.get("type") == "result"]
    if run["stderr"]:
        problems.append(f"{name}: wrote to stderr: {run['stderr'][:120]}")
    if any(line.get("type") not in ("progress", "result") for line in lines):
        problems.append(f"{name}: a line is neither progress nor result")
    if len(results) != 1 or not lines or lines[-1].get("type") != "result":
        return problems + [f"{name}: expected exactly one result line, last (found {len(results)})"]
    problems += progress_problems(name, [line for line in lines if line.get("type") == "progress"], results[0].get("ok") is True)
    return problems + result_problems(name, results[0], run["exit"], expect_ok)


def progress_problems(name, progress, finished=True):
    # Each step counts on its own (Phase 2 runs several steps, each from 0 to its total): done never goes back within a step, and every step of a finished (ok) run
    # ends at its total. A refused run may stop inside a step (rollback reports checking-backup 0 of 2, then BACKUP_NOT_FOUND).
    problems, last = [], {}
    for line in progress:
        step, done, total = line.get("step"), line.get("done"), line.get("total")
        if not (isinstance(step, str) and isinstance(done, int) and isinstance(total, int)) or done < last.get(step, {}).get("done", -1) or done > total:
            problems.append(f"{name}: bad progress line {line}")
            break
        last[step] = line
    for step, line in last.items():
        if finished and line["done"] != line["total"]:
            problems.append(f"{name}: progress of {step} ends at {line['done']} of {line['total']}")
    return problems


def result_problems(name, result, exit_code, expect_ok):
    problems = []
    if result.get("ok") is not expect_ok:
        problems.append(f"{name}: ok is {result.get('ok')}, expected {expect_ok}")
    if exit_code != (0 if result.get("ok") else 1):
        problems.append(f"{name}: exit code {exit_code} does not match ok={result.get('ok')}")
    if result.get("ok") and (not isinstance(result.get("data"), dict) or "error" in result):
        problems.append(f"{name}: an ok result needs data and no error")
    error = result.get("error") or {}
    if not result.get("ok") and not (ERROR_CODE.match(str(error.get("code"))) and isinstance(error.get("message"), str) and error["message"]):
        problems.append(f"{name}: a failed result needs an upper-case error code and a message: {error}")
    return problems


def data_of(run):
    results = [line for line in run["lines"] if line.get("type") == "result"]
    return results[0].get("data", {}) if results else {}


# ----- today's known values, each cross-checked against this script's own hashes -----
def detect_problems(run, install):
    found = data_of(run).get("install", {})
    expected = {"folder": str(install), "source": "argument", "engineVersion": "4.6.3f1", "executableBits": 32}
    return [f"detect: {key} is {found.get(key)!r}, expected {value!r}" for key, value in expected.items() if str(found.get(key)).lower() != str(value).lower()]


def patch_problems(run, files):
    patch = data_of(run).get("patch", {})
    expected = {"state": "patched_verified", "liveSha256": files[LIVE_PATH][0], "originalSha256": files[ORIGINAL_PATH][0],
                "helperSha256": files[HELPER_PATH][0], "verifiedSha256": files[LIVE_PATH][0]}
    found = [f"patch-state: {key} is {patch.get(key)!r}, expected {value!r}" for key, value in expected.items() if patch.get(key) != value]
    counts = patch.get("counts") or {}
    if counts.get("failed") != 0 or counts.get("total") != counts.get("applied", 0) + counts.get("noOp", 0):
        found.append(f"patch-state: patch counts are not consistent or have failures: {counts}")
    return found


def files_problems(run, rows, files):
    summary = data_of(run).get("files", {})
    lists = {kind: [entry["path"] for entry in summary.get(kind, [])] for kind in ("expected", "volatile", "unexpected")}
    differing = sorted(row["path"] for row in rows if files.get(row["path"], (None,))[0] != row["sha256"].upper())
    found = []
    if summary.get("checked") != len(rows):
        found.append(f"check-files: checked {summary.get('checked')}, the manifest has {len(rows)} rows")
    if sorted(lists["expected"]) != sorted(PATCH_FILES) or lists["unexpected"]:
        found.append(f"check-files: expected {lists['expected']} unexpected {lists['unexpected']}, wanted only {PATCH_FILES}")
    if differing != sorted(sum(lists.values(), [])):
        found.append(f"check-files: this script's own hashes differ from the baseline in {differing}, the action reported {lists}")
    if summary.get("unchanged") != len(rows) - len(differing):
        found.append(f"check-files: unchanged {summary.get('unchanged')}, expected {len(rows) - len(differing)}")
    progress = [line for line in run["lines"] if line.get("type") == "progress"]
    return found + ([] if len(progress) == len(rows) + 1 else [f"check-files: {len(progress)} progress lines for {len(rows)} files"])


def error_path_problems(cli, environment, scratch):
    missing = run_core(cli, "detect", {"path": str(scratch / "no-such-install")}, environment)
    wrong = run_core(cli, "detect", {"path": 5}, environment)
    found = protocol_problems(missing, False) + protocol_problems(wrong, False)
    for run, code in ((missing, "INSTALL_NOT_FOUND"), (wrong, "INVALID_ARGUMENT")):
        if run["lines"] and run["lines"][-1].get("error", {}).get("code") != code:
            found.append(f"{run['command']}: expected error code {code}, got {run['lines'][-1]}")
    return found


# ----- the ledger row and the proof that it was the only write -----
def game_is_running():
    listing = subprocess.run(["tasklist", "/FI", "IMAGENAME eq epic.exe", "/NH"], capture_output=True, text=True).stdout
    return "epic.exe" in listing.lower()


def record_result(passed, notes):
    sys.path.insert(0, str(TOOLS_FOLDER))
    ledger = importlib.import_module("eeh.ledger")
    return ledger.record(TEST_ID, passed, [], None, notes)


def after_record_problems(install, rows, before):
    after = take_snapshot(install, rows)
    changed = [line.split(":")[0] for line in differences(before, after)]
    return [] if changed == [LEDGER_ROW_PATH] else [f"after recording, these paths differ from the start: {changed}"]


def summary_notes(file_count, summary):
    lists = {kind: len(summary.get(kind, [])) for kind in ("expected", "volatile", "unexpected")}
    return (f"eeh-core detect, patch-state and check-files on the real install (inspection only; does not cover system:modding.launcher: no deploy, verify or play). "
            f"{summary.get('checked')} files checked against the baseline: {summary.get('unchanged')} unchanged, {lists['expected']} expected (patch), "
            f"{lists['volatile']} volatile (game log), {lists['unexpected']} unexpected; patch state patched_verified; protocol, error paths and this script's own hashes agree; "
            f"{file_count} files hashed before and after with 0 differences, registry key write time unchanged.")


def say(label, problems):
    print(("PASS " if not problems else "FAIL ") + label)
    for text in problems:
        print("     " + text)
    return problems


def run_everything(cli, install, rows, scratch):
    environment = dict(os.environ, EEH_DATA_FOLDER=str(scratch / "data"))
    before = take_snapshot(install, rows)
    print(f"snapshot before: {len(before['files'])} files, registry {before['registry']}")
    runs = {name: run_core(cli, name, {"path": str(install)}, environment) for name in ("detect", "patch-state", "check-files")}
    errors = error_path_problems(cli, environment, scratch)
    return before, runs, errors, take_snapshot(install, rows)


def report(install, rows, before, runs, errors, after):
    files, problems = before["files"], []
    for name, run in runs.items():
        problems += say(f"{name}: protocol ({len(run['lines'])} lines, exit {run['exit']}, {run['seconds']} s)", protocol_problems(run, True))
    problems += say("detect: the real install", detect_problems(runs["detect"], install))
    problems += say("patch-state: patched_verified against this script's hashes", patch_problems(runs["patch-state"], files))
    problems += say("check-files: baseline rows against this script's hashes", files_problems(runs["check-files"], rows, files))
    problems += say("error paths: a missing folder and a wrong argument type", errors)
    problems += say("nothing changed: game folder, restoration folder, registry key", differences(before, after))
    return problems


def finish(options, install, rows, before, runs, problems):
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    if options.no_record:
        print("--no-record: the ledger was not written")
        return 0 if passed else 1
    print("ledger row: " + json.dumps(record_result(passed, summary_notes(len(before["files"]), data_of(runs["check-files"]).get("files", {})))))
    later = say("after recording: the ledger file is the only path that changed", after_record_problems(install, rows, before))
    return 0 if passed and not later else 1


def main():
    parser = argparse.ArgumentParser(description="Phase 1 smoke: eeh-core against the real install.")
    parser.add_argument("--install", default=str(REPOSITORY))
    parser.add_argument("--cli")
    parser.add_argument("--no-record", action="store_true")
    options = parser.parse_args()
    install, cli = Path(options.install).resolve(), find_cli(options.cli)
    if game_is_running():
        raise SystemExit("epic.exe is running: stop it first, this smoke needs a quiet game folder.")
    rows = load_baseline(install)
    scratch = Path(tempfile.mkdtemp(prefix="eeh-inspection-smoke-"))
    try:
        before, runs, errors, after = run_everything(cli, install, rows, scratch)
    finally:
        shutil.rmtree(scratch, ignore_errors=True)
    return finish(options, install, rows, before, runs, report(install, rows, before, runs, errors, after))


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())