# FILE: launcher/Tests/Smoke/android_import_smoke.py
# WHAT: The Phase 9a smoke script: imports one Android build through eeh-core android-import from every source into fresh scratch data folders under --work and checks every JSON line, that each build.json key (package, versionName, versionCode, files) is identical across the sources, that re-importing changes nothing, and (fixture mode) ANDROID_VERSION_EXISTS then replaced, android-list, android-remove, refusals that leave nothing behind, android-devices and sdk-status with the fake adb, a "cancel" line on stdin mid-pull, and that the fake adb was only asked read-only commands; it always ends by stopping only what it started and deleting everything it made in --work, then records one row in the test ledger.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/android_import_sources.py, launcher/Tests/Smoke/android_import_session.py, launcher/Tests/Smoke/inspection_smoke.py, launcher/Cli/Program.cs, restoration/tools/eeh/ledger.py
# EDIT HERE: TEST_ID and COVERS (always empty: no inventory id is about the Android import); the step lists are fixture_steps and real_steps, the end order is end_steps.
#   Run:  python -B launcher/Tests/Smoke/android_import_smoke.py --work <new empty folder outside the repository> [--no-record] [--inject stop-before-cancel] [--configuration Release|Debug]
#         (fixture mode: made-up APK, XAPK and OBB files written into --work, the fake adb copied there as adb.exe and always passed explicitly; PATH entries holding an adb.exe are
#         removed from eeh-core's environment, so the real adb is never run. --inject makes the run stop on purpose while eeh-core and the fake adb still run, to show the end steps.)
#         python -B launcher/Tests/Smoke/android_import_smoke.py --real --work <new empty folder> [--xapk <path>] [--no-record]   (only the runs the user approved: reads the reference
#         XAPK, never writes it; checks its size and SHA-256 first; extracts its APK and OBB into --work; runs the real adb from PATH only through eeh-core android-devices and an adb import.)

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import importlib
import json
import os
import shutil
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import android_import_session as session
import android_import_sources as sources
import inspection_smoke as inspection

REPOSITORY = Path(__file__).resolve().parents[3]
CLI_TEMPLATE = REPOSITORY / "launcher" / "Cli" / "bin" / "{0}" / "net10.0" / "eeh-core.exe"
FAKE_TEMPLATE = REPOSITORY / "launcher" / "Tests" / "FakeAndroidDebugBridge" / "bin" / "{0}" / "net10.0"
DEFAULT_XAPK = Path(r"D:\Downloads\Elements_+Epic+Heroes_1.6.7_APKPure.xapk")
REAL_DATA = Path(os.environ.get("LOCALAPPDATA", "")) / "EEHRestoration"
TEST_ID = "launcher.phase9a.android_import"
COVERS = []
KEY_FIELDS = ("package", "versionName", "versionCode", "files")
PULL_DELAY_MILLISECONDS = 40


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- eeh-core runs: one scratch data folder per label (data-A, data-B, ...) under --work -----
def environment_for(context, label):
    return dict(context["environment"], EEH_DATA_FOLDER=str(context["work"] / ("data-" + label)))


def core(context, label, command, arguments, expect_ok=True):
    run = inspection.run_core(context["cli"], command, arguments, environment_for(context, label))
    context["runs"] += 1
    return inspection.data_of(run), inspection.protocol_problems(run, expect_ok), run


def error_code(run):
    last = run["lines"][-1] if run["lines"] else {}
    return (last.get("error") or {}).get("code")


def refused(context, label, command, arguments, code, mention=""):
    _, problems, run = core(context, label, command, arguments, expect_ok=False)
    message = str(((run["lines"][-1] if run["lines"] else {}).get("error") or {}).get("message"))
    same = error_code(run) == code and mention in message
    return problems + ([] if same else [f"data-{label} {command} {json.dumps(arguments)[:160]}: {error_code(run)} {message!r}, expected {code} naming {mention!r}"])


def android_folder(context, label):
    return context["work"] / ("data-" + label) / "android"


def stored_build(context, label):
    path = android_folder(context, label) / str(sources.VERSION_CODE) / "build.json"
    return json.loads(path.read_text(encoding="utf-8")) if path.is_file() else None


def key_of(build):
    return {name: (build or {}).get(name) for name in KEY_FIELDS}


def snapshot(context, label):
    folder = android_folder(context, label)
    paths = [path for path in folder.rglob("*") if path.is_file()] if folder.is_dir() else []
    return {path.relative_to(folder).as_posix(): (path.stat().st_size, path.stat().st_mtime_ns, inspection.hash_file(path)) for path in paths}


def leftover_problems(context, label):
    folder = android_folder(context, label)
    names = [path.name for path in folder.iterdir()] if folder.is_dir() else []
    return [f"data-{label}: {name} is left in android\\" for name in names if name.startswith(".") or name == "import.lock"]


# ----- the import checks: the result, build.json on disk, the stored files hashed again, the key -----
def stored_file_problems(context, label, build):
    folder, problems = android_folder(context, label) / str(sources.VERSION_CODE), []
    for row in build.get("files") or []:
        path = folder / str(row.get("name"))
        if not path.is_file() or path.stat().st_size != row.get("size") or inspection.hash_file(path) != row.get("sha256"):
            problems.append(f"data-{label}: the stored {row.get('name')} does not match build.json {row}")
    listed = sorted([str(row.get("name")) for row in build.get("files") or []] + ["build.json"])
    found = sorted(path.name for path in folder.iterdir()) if folder.is_dir() else []
    return problems + ([] if found == listed else [f"data-{label}: android\\914 holds {found}, build.json names {listed}"])


def import_problems(context, label, kind, run, data):
    result, stored = data.get("import") or {}, stored_build(context, label)
    build = result.get("build") or {}
    source, steps = build.get("source") or {}, {line.get("step") for line in run["lines"] if line.get("type") == "progress"}
    wanted = {"checking", "storing", "pulling" if kind == "adb" else "copying"}
    description = str(source.get("description"))
    problems = [] if result.get("outcome") == "imported" else [f"data-{label} {kind}: outcome {result.get('outcome')}"]
    problems += [] if stored == build else [f"data-{label} {kind}: build.json on disk differs from the result's build"]
    problems += [] if build.get("warnings") == [] else [f"data-{label} {kind}: warnings {build.get('warnings')}"]
    problems += [] if source.get("kind") == kind else [f"data-{label} {kind}: source kind {source.get('kind')}"]
    problems += [] if not any(mark in description for mark in ("\\", "/", sources.SERIAL)) else [f"data-{label} {kind}: the description {description!r} names a folder or a serial"]
    problems += [] if wanted <= steps else [f"data-{label} {kind}: progress steps {sorted(steps)} lack {sorted(wanted - steps)}"]
    return problems + stored_file_problems(context, label, stored or {})


def expected_key_problems(context, key):
    if context["real"]:
        files = [(row.get("role"), row.get("name"), row.get("size")) for row in key.get("files") or []]
        wanted = [("base", "base.apk", sources.REFERENCE["apk"]), ("main_obb", sources.MAIN_OBB, sources.REFERENCE["obb"])]
        same = files == wanted and (key["package"], key["versionCode"], key["versionName"]) == (sources.PACKAGE, sources.VERSION_CODE, sources.VERSION_NAME)
        return [] if same else [f"the reference build's key is {files} {key['package']} {key['versionCode']} {key['versionName']}, expected {wanted}"]
    fixtures = context["fixtures"]
    files = [{"role": role, "name": name, "size": fixtures["sizes"][role], "sha256": fixtures["hashes"][role]} for role, name in (("base", "base.apk"), ("main_obb", sources.MAIN_OBB))]
    wanted = {"package": sources.PACKAGE, "versionName": sources.VERSION_NAME, "versionCode": sources.VERSION_CODE, "files": files}
    return [] if key == wanted else [f"the key {key} is not the fixture's {wanted} (this script's own hashes)"]


def import_one(context, label, kind, arguments):
    data, problems, run = core(context, label, "android-import", dict(arguments, source=kind))
    problems += import_problems(context, label, kind, run, data)
    context["outcomes"].append(f"{kind} {(data.get('import') or {}).get('outcome')}")
    return key_of(stored_build(context, label)), problems


# ----- the steps -----
def source_list(context):
    found = context["fixtures"]
    listed = [("xapk", "A", {"path": str(found["xapk"])}), ("files", "B", {"files": [str(found["apk"]), str(found["obb"])]}), ("folder", "C", {"path": str(found["folder"])})]
    return listed if context["real"] else listed + [("apk", "E", {"path": str(found["apk"])}), ("adb", "D", {"adb": str(context["adb"])})]


def sources_step(context):
    keys, problems = {}, []
    for kind, label, arguments in source_list(context):
        keys[kind], more = import_one(context, label, kind, arguments)
        problems += more
    first = next(iter(keys))
    problems += [f"the build.json key of {kind} differs from {first}'s: {key}" for kind, key in keys.items() if key != keys[first]]
    problems += expected_key_problems(context, keys[first])
    files = ", ".join(f"{row.get('name')} {row.get('size')} bytes" for row in keys[first].get("files") or [])
    context["notes"].append(f"imported from {', '.join(keys)} with identical build.json keys ({files})")
    return inspection.say(f"android-import from {', '.join(keys)}: each imported, no warnings, files hashed again, build.json keys identical ({files})", problems)


def unchanged_step(context):
    found, before = context["fixtures"], snapshot(context, "A")
    again = [("xapk", {"path": str(found["xapk"])})] + ([] if context["real"] else [("files", {"files": [str(found["apk"]), str(found["obb"])]}), ("folder", {"path": str(found["folder"])})])
    problems = []
    for kind, arguments in again:
        data, more, _ = core(context, "A", "android-import", dict(arguments, source=kind))
        outcome = (data.get("import") or {}).get("outcome")
        context["outcomes"].append(f"{kind} again {outcome}")
        problems += more + ([] if outcome == "unchanged" else [f"re-import from {kind}: outcome {outcome}, expected unchanged"])
    after = snapshot(context, "A")
    problems += [] if after == before else [f"data-A android\\ changed on re-import: {sorted(set(before.items()) ^ set(after.items()))[:4]}"]
    return inspection.say(f"re-import into data-A from {', '.join(kind for kind, _ in again)}: unchanged, build.json bytes and every file's size, time and hash unchanged", problems + leftover_problems(context, "A"))


def replace_step(context):
    found, before = context["fixtures"], snapshot(context, "A")
    arguments = {"source": "files", "files": [str(found["apk"]), str(found["other_obb"])]}
    problems = refused(context, "A", "android-import", arguments, "ANDROID_VERSION_EXISTS")
    problems += [] if snapshot(context, "A") == before else ["the refused import changed data-A android\\"]
    data, more, _ = core(context, "A", "android-import", dict(arguments, replace=True))
    outcome, stored = (data.get("import") or {}).get("outcome"), stored_build(context, "A") or {}
    obb = next((row for row in stored.get("files") or [] if row.get("role") == "main_obb"), {})
    problems += more + ([] if outcome == "replaced" and obb.get("sha256") == found["hashes"]["other_obb"] else [f"replace: outcome {outcome}, main OBB {obb}"])
    context["outcomes"].append(f"files other OBB ANDROID_VERSION_EXISTS, then {outcome}")
    return inspection.say("another OBB for 914: ANDROID_VERSION_EXISTS (data-A untouched), then replace true: replaced with the new OBB, no .replaced-* left",
                          problems + leftover_problems(context, "A") + stored_file_problems(context, "A", stored))


def list_remove_step(context):
    data, problems, _ = core(context, "A", "android-list", {})
    builds = data.get("builds") or []
    listed = [((entry.get("build") or {}).get("versionCode"), str(entry.get("folder")).endswith("android\\914")) for entry in builds]
    problems += [] if listed == [(914, True)] and data.get("unreadable") == [] else [f"android-list: {listed}, unreadable {data.get('unreadable')}"]
    data, more, _ = core(context, "A", "android-remove", {"versionCode": sources.VERSION_CODE})
    problems += more + ([] if data.get("removed") == 914 and not (android_folder(context, "A") / "914").exists() else [f"android-remove: {data}"])
    data, more, _ = core(context, "A", "android-list", {})
    problems += more + ([] if data.get("builds") == [] else [f"android-list after the removal: {data.get('builds')}"])
    problems += refused(context, "A", "android-remove", {"versionCode": sources.VERSION_CODE}, "NOT_FOUND")
    return inspection.say("android-list (914, nothing unreadable), android-remove 914 (folder gone), android-list empty, a second remove NOT_FOUND", problems)


def refusal_step(context):
    found, problems = context["fixtures"], []
    cases = [("xapk", {"path": str(context["work"] / "missing.xapk")}, "NOT_FOUND", ""), ("xapk", {"path": str(found["slip"])}, "ANDROID_SOURCE_INVALID", "../evil.apk"),
             ("apk", {"path": str(found["wrong"])}, "ANDROID_PACKAGE_MISMATCH", sources.OTHER_PACKAGE), ("files", {"files": [str(found["apk"])], "serial": "x"}, "INVALID_ARGUMENT", "")]
    for kind, arguments, code, mention in cases:
        problems += refused(context, "G", "android-import", dict(arguments, source=kind), code, mention)
    problems += [] if not (android_folder(context, "G") / "914").exists() else ["a refused import left android\\914 in data-G"]
    return inspection.say("refusals: a missing XAPK NOT_FOUND, a zip-slip entry ANDROID_SOURCE_INVALID, another package ANDROID_PACKAGE_MISMATCH, a serial for files INVALID_ARGUMENT; nothing left",
                          problems + leftover_problems(context, "G"))


def adb_step(context):
    adb, missing = str(context["adb"]), str(context["work"] / "no-adb" / "adb.exe")
    data, problems, _ = core(context, "D", "android-devices", {"adb": adb})
    tool, devices = data.get("adb") or {}, [(item.get("serial"), item.get("state"), item.get("model")) for item in data.get("devices") or []]
    problems += [] if tool.get("found") and tool.get("origin") == "argument" and os.path.normcase(str(tool.get("path"))) == os.path.normcase(adb) else [f"android-devices adb: {tool}"]
    problems += [] if devices == [(sources.SERIAL, "ready", sources.MODEL)] else [f"android-devices devices: {devices}"]
    data, more, _ = core(context, "D", "sdk-status", {"adb": adb})
    problems += more + ([] if [item.get("found") for item in data.get("sdks") or []] == [True] else [f"sdk-status with the fake: {data}"])
    data, more, _ = core(context, "D", "sdk-status", {"adb": missing})
    problems += more + ([] if [item.get("found") for item in data.get("sdks") or []] == [False] else [f"sdk-status with a missing adb: {data}"])
    problems += refused(context, "D", "android-devices", {"adb": missing}, "ADB_NOT_FOUND")
    return inspection.say("android-devices with the fake adb (found by argument, one ready Pixel 7), sdk-status found and not found, android-devices ADB_NOT_FOUND for a missing adb", problems)


# ----- the cancel leg: an adb import with a slow fake pull, "cancel" written on stdin once pulling has started -----
def cancel_step(context):
    sources.write_fake_control(context["adb"], context["fixtures"], PULL_DELAY_MILLISECONDS)
    run = session.cancel_run(context, environment_for(context, "F"), {"source": "adb", "adb": str(context["adb"])})
    problems = inspection.protocol_problems(run, False) + ([] if run["sent"] else ["no pulling line came, so no cancel was sent"])
    problems += [] if error_code(run) == "CANCELLED" else [f"the cancelled import ended {error_code(run)}"]
    problems += [] if not (android_folder(context, "F") / "914").exists() else ["the cancelled import left android\\914"]
    context["outcomes"].append(f"adb cancelled mid-pull {error_code(run)}")
    return inspection.say(f"\"cancel\" on stdin during the adb pull ({run['seconds']} s): CANCELLED, no build, no .importing-* or import.lock left", problems + leftover_problems(context, "F"))


def events_step(context):
    events = sources.fake_events(context["adb"])
    started = [event for event in events if event.get("event") == "started"]
    problems = sources.write_command_problems(events) + ([] if started else ["the fake adb logged no run"])
    return inspection.say(f"the fake adb ran {len(started)} times, only read-only commands (version, devices -l, shell pm path, stat, ls, pull), none refused", problems)


def phone_step(context):
    run = inspection.run_core(context["cli"], "android-devices", {}, environment_for(context, "D"))
    context["runs"] += 1
    ok = bool(run["lines"]) and run["lines"][-1].get("ok") is True
    problems, data = inspection.protocol_problems(run, ok), inspection.data_of(run)
    ready = [item for item in data.get("devices") or [] if item.get("state") == "ready"]
    if not ok or len(ready) != 1:
        context["notes"].append(f"adb: {error_code(run) or 'found ' + str((data.get('adb') or {}).get('path'))}, {len(data.get('devices') or [])} phones, {len(ready)} ready: phone leg skipped")
        return inspection.say(f"android-devices with the real adb: {context['notes'][-1]}", problems)
    said, more = phone_import(context, ready[0])
    return inspection.say(f"the phone over USB: {said}", problems + more)


def phone_import(context, device):
    # A phone may hold other files than the XAPK (or hide its OBB folder): package and version code must match, the files and warnings are reported only.
    data, problems, _ = core(context, "D", "android-import", {"source": "adb", "serial": device.get("serial")})
    result, reference = data.get("import") or {}, key_of(stored_build(context, "A"))
    key, warnings = key_of(stored_build(context, "D")), [item.get("code") for item in (result.get("build") or {}).get("warnings") or []]
    problems += [] if result.get("outcome") == "imported" else [f"the phone import ended {result.get('outcome')}"]
    problems += [] if (key["package"], key["versionCode"]) == (reference["package"], reference["versionCode"]) else [f"the phone's build is {key['package']} {key['versionCode']}"]
    context["outcomes"].append(f"adb {result.get('outcome')}")
    context["notes"].append(f"phone {device.get('model')}: imported {key['versionCode']}, warnings {warnings}, files identical to the XAPK's: {key['files'] == reference['files']}")
    return context["notes"][-1], problems + leftover_problems(context, "D")


def fixture_steps():
    return [sources_step, unchanged_step, replace_step, list_remove_step, refusal_step, adb_step, cancel_step, events_step]


def real_steps():
    return [sources_step, unchanged_step, phone_step]


# ----- the end: stop only what this run started and empty --work (launcher/Tests/Smoke/android_import_session.py), then compare what it must not touch -----
def untouched_problems(context):
    now = sorted(path.name for path in (REAL_DATA / "android").iterdir()) if (REAL_DATA / "android").is_dir() else None
    problems = [] if now == context["real_android"] else [f"{REAL_DATA}\\android was {context['real_android']}, now {now}"]
    if context["real"] and context.get("reference"):
        after = sources.reference_facts(context["xapk"])
        problems += [] if after == context["reference"] else [f"the reference XAPK's size or time changed: {context['reference']} -> {after}"]
    return problems


def end_steps(context):
    problems = []
    for label, step in (("no eeh-core of this run left", session.end_children), ("no fake adb of this run left", session.stop_own_fakes),
                        ("--work emptied", session.remove_work), ("the launcher's own data folder and the reference XAPK untouched", untouched_problems)):
        try:
            problems += inspection.say(f"end: {label}", step(context))
        except Exception as problem:
            problems += inspection.say(f"end: {label}", [f"stopped: {problem!r}"])
    return problems


# ----- the sources, guards, the run, the ledger row and main -----
def prepare(context):
    work = context["work"]
    if not context["real"]:
        context["fixtures"] = sources.make_fixtures(work / "fixtures")
        context["adb"] = sources.make_fake_adb(work / "adb", context["fake_build"], context["fixtures"])
        return
    problems = sources.reference_problems(context["xapk"])
    if problems:
        raise RuntimeError("the reference XAPK is not the expected file, nothing was extracted: " + "; ".join(problems))
    extracted = sources.extract_reference(context["xapk"], work / "extracted")
    print(f"reference XAPK checked (size and SHA-256) and its entries extracted into {work / 'extracted'}: {extracted}")
    files = [work / "extracted" / name for name in sorted(extracted)]
    context["fixtures"] = {"xapk": context["xapk"], "apk": files[0], "obb": files[-1], "folder": work / "extracted"}


def guarded_run(context):
    problems = ["the run did not finish"]
    try:
        prepare(context)
        for step in real_steps() if context["real"] else fixture_steps():
            problems = step(context)
            if problems:
                break
    except Exception as problem:
        problems = inspection.say("the steps ran to the end", [f"the run stopped: {problem!r}"])
    finally:
        ended = end_steps(context)
    return problems + ended


def path_without_adb(value):
    return os.pathsep.join(part for part in value.split(os.pathsep) if part and not (Path(part.strip('"')) / "adb.exe").is_file())


def refuse(message):
    print("REFUSED: " + message)
    sys.exit(2)


def check_options(options, cli, fake):
    work = options.work
    if options.real and options.inject:
        refuse("--inject is for fixture mode only.")
    if not options.real and options.xapk:
        refuse("--xapk is read only with --real; fixture mode never opens the reference file.")
    if options.real and not (options.xapk or DEFAULT_XAPK).is_file():
        refuse(f"there is no reference XAPK {options.xapk or DEFAULT_XAPK}.")
    if work == REPOSITORY or REPOSITORY in work.parents or os.path.normcase(str(work)).startswith(os.path.normcase(str(REAL_DATA.resolve()))):
        refuse(f"--work {work} lies in the repository or in the launcher's own data folder: give a scratch folder.")
    if work.exists() and (not work.is_dir() or any(work.iterdir())):
        refuse(f"--work {work} must be a new or empty folder.")
    if not cli.is_file() or not (options.real or (fake / sources.FAKE_FILES[0]).is_file()):
        refuse(f"{cli} or the fake adb ({fake}) is not built: run dotnet build launcher/Launcher.slnx -c {options.configuration}")


def make_context(options):
    cli, fake = Path(str(CLI_TEMPLATE).format(options.configuration)), Path(str(FAKE_TEMPLATE).format(options.configuration))
    check_options(options, cli, fake)
    environment = dict(os.environ)
    if not options.real:
        environment["PATH"] = path_without_adb(environment.get("PATH", ""))
        if shutil.which("adb", path=environment["PATH"]):
            refuse("an adb.exe is still on the PATH given to eeh-core; fixture mode must never reach the real adb.")
    made = not options.work.exists()
    options.work.mkdir(parents=True, exist_ok=True)
    xapk = (options.xapk or DEFAULT_XAPK).resolve() if options.real else None
    context = {"cli": cli, "fake_build": fake, "work": options.work, "made_work": made, "real": options.real, "inject": options.inject, "environment": environment,
               "xapk": xapk, "adb": None, "fixtures": None, "children": [], "runs": 0, "outcomes": [], "notes": [],
               "real_android": sorted(path.name for path in (REAL_DATA / "android").iterdir()) if (REAL_DATA / "android").is_dir() else None}
    if options.real:
        context["reference"] = sources.reference_facts(xapk)
    return context


def finish(options, context, problems):
    passed = not problems
    print("verdict: " + ("PASSED" if passed else f"FAILED ({len(problems)} problems)"))
    mode = "--real (the reference XAPK, read only; the real adb through eeh-core)" if context["real"] else "fixture mode (made-up APK, XAPK and OBB; the fake adb)"
    notes = (f"eeh-core android-import smoke, {mode}: {'; '.join(context['outcomes'])}. {' '.join(context['notes'])}. {context['runs']} eeh-core runs; every scratch file and data folder in --work deleted."
             + ("" if passed else " FAILED: " + " | ".join(problems)[:1500]))
    if options.no_record:
        print("--no-record: the ledger was not written")
        return 0 if passed else 1
    sys.path.insert(0, str(inspection.TOOLS_FOLDER))
    row = importlib.import_module("eeh.ledger").record(TEST_ID, passed, COVERS, None, notes)
    print("ledger row: " + json.dumps(row))
    return 0 if passed else 1


def main():
    parser = argparse.ArgumentParser(description="Phase 9a smoke: the Android import through eeh-core (fixture builds and the fake adb, or --real for the approved runs only).")
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--real", action="store_true")
    parser.add_argument("--xapk", type=Path)
    parser.add_argument("--configuration", choices=["Release", "Debug"], default="Release")
    parser.add_argument("--inject", choices=["stop-before-cancel"])
    parser.add_argument("--no-record", action="store_true")
    options = parser.parse_args()
    options.work = options.work.resolve()
    context = make_context(options)
    return finish(options, context, guarded_run(context))


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main())
