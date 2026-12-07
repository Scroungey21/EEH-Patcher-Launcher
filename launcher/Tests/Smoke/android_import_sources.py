# FILE: launcher/Tests/Smoke/android_import_sources.py
# WHAT: The import sources of the Phase 9a smoke (launcher/Tests/Smoke/android_import_smoke.py): in fixture mode, a made-up Android build written from nothing but its values (a minimal binary AndroidManifest.xml, a deflated APK, random OBB bytes, a stored XAPK with manifest.json and a stand-in icon.png, the "separate files" set, the "folder" set, a zip-slip XAPK and another package's APK) and the fake adb copied into the work folder as adb.exe with its fake_adb.json; in --real mode, the read-only check of the reference XAPK (size and SHA-256) and the streamed extraction of its APK and OBB into the work folder.
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/inspection_smoke.py, launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeProgram.cs, launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeControl.cs, launcher/Tests/Rules/BinaryManifestWriter.cs
# EDIT HERE: the fixture's package, version and sizes and the reference XAPK's facts are the constants in SETUP; binary_manifest is the Python twin of launcher/Tests/Rules/BinaryManifestWriter.cs
#   (keep the two in step). Never copy a byte of a real APK, XAPK or OBB into the repository: fixtures are written into --work, the reference's entries are extracted into --work only.

# ===== 1. SETUP: imports, settings, connections, tools =====
import json
import random
import shutil
import struct
import sys
import zipfile
from pathlib import Path

sys.dont_write_bytecode = True
import inspection_smoke as inspection

PACKAGE, OTHER_PACKAGE = "com.gamevil.elements", "com.example.other"
VERSION_CODE, VERSION_NAME = 914, "1.6.7"
APK_NAME = PACKAGE + ".apk"
MAIN_OBB = f"main.{VERSION_CODE}.{PACKAGE}.obb"
OBB_INSIDE = f"Android/obb/{PACKAGE}/{MAIN_OBB}"
OBB_BYTES = 3 * 1024 * 1024
XAPK_NAME = "Elements_+Smoke+Fixture_1.6.7.xapk"
FIXED_TIME = (2026, 12, 7, 0, 0, 0)
SERIAL, MODEL = "FAKE0001", "Pixel_7"
REMOTE_APK = "/data/app/~~fake==/com.gamevil.elements-1==/base.apk"
OBB_FOLDER = "/sdcard/Android/obb/com.gamevil.elements/"
FAKE_FILES = ["eeh-fake-adb.exe", "eeh-fake-adb.dll", "eeh-fake-adb.deps.json", "eeh-fake-adb.runtimeconfig.json"]
READ_ONLY_VERBS = [["version"], ["devices", "-l"], ["shell", "pm", "path"], ["shell", "stat"], ["shell", "ls"], ["pull"]]
VERSION_CODE_ID, VERSION_NAME_ID, NO_INDEX = 0x0101021B, 0x0101021C, 0xFFFFFFFF
ANDROID_NAMESPACE = "http://schemas.android.com/apk/res/android"
REFERENCE = {"size": 186650357, "sha256": "FD0B199DFCED9AA5688BF633F2A38404AA0E58079F1AD2DA556C7F4736954F62", "apk": 25397896, "obb": 161201705}
MANIFEST_LIMIT = 1024 * 1024


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- the binary AndroidManifest.xml (AXML), the Python twin of launcher/Tests/Rules/BinaryManifestWriter.cs (UTF-16 pool, resource map, one <manifest>) -----
def u16(value):
    return struct.pack("<H", value)


def u32(value):
    return struct.pack("<I", value)


def string_pool(strings):
    data, offsets = b"", b""
    for text in strings:
        offsets += u32(len(data))
        data += u16(len(text)) + text.encode("utf-16-le") + b"\0\0"
    data += b"\0" * (-len(data) % 4)
    start = 28 + len(offsets)
    return u16(0x0001) + u16(28) + u32(start + len(data)) + u32(len(strings)) + u32(0) + u32(0) + u32(start) + u32(0) + offsets + data


def attribute(space, name, raw, kind, data):
    return u32(space) + u32(name) + u32(raw) + u16(8) + bytes([0, kind]) + u32(data)


def binary_manifest(package, version_code, version_name):
    # Pool indexes 0 and 1 are versionCode and versionName, because the resource map gives its two ids to string 0 and string 1.
    pool = ["versionCode", "versionName", ANDROID_NAMESPACE, "package", "manifest", package, version_name]
    attributes = attribute(NO_INDEX, 3, 5, 0x03, 5) + attribute(2, 0, NO_INDEX, 0x10, version_code) + attribute(2, 1, 6, 0x03, 6)
    extension = u32(NO_INDEX) + u32(4) + u16(20) + u16(20) + u16(3) + u16(0) + u16(0) + u16(0)
    element = u16(0x0102) + u16(16) + u32(16 + len(extension) + len(attributes)) + u32(1) + u32(NO_INDEX) + extension + attributes
    resource_map = u16(0x0180) + u16(8) + u32(16) + u32(VERSION_CODE_ID) + u32(VERSION_NAME_ID)
    body = string_pool(pool) + resource_map + element
    return u16(0x0003) + u16(8) + u32(8 + len(body)) + body


# ----- the fixture files: an APK (deflated), OBBs (random bytes), an XAPK (stored), the separate files, the folder, two refused sources -----
def write_zip(path, entries, method):
    with zipfile.ZipFile(path, "w") as archive:
        for name, data in entries:
            info = zipfile.ZipInfo(name, FIXED_TIME)
            info.compress_type = method
            archive.writestr(info, data)
    return path


def apk_entries(package):
    return [("AndroidManifest.xml", binary_manifest(package, VERSION_CODE, VERSION_NAME)), ("classes.dex", b"EEH smoke fixture: not dex code\n"),
               ("assets/bin/Data/Managed/Assembly-CSharp.dll", b"EEH smoke fixture: not an assembly\n" * 64)]


def xapk_manifest():
    expansion = {"file": OBB_INSIDE, "install_location": "EXTERNAL_STORAGE", "install_path": OBB_INSIDE}
    return json.dumps({"xapk_version": 1, "package_name": PACKAGE, "name": "EEH smoke fixture", "version_code": str(VERSION_CODE),
                       "version_name": VERSION_NAME, "min_sdk_version": "10", "expansions": [expansion]}).encode("utf-8")


def make_fixtures(folder):
    files, other, layout = folder / "files", folder / "other", folder / "folder"
    for place in (files, other, layout / "Android" / "obb" / PACKAGE):
        place.mkdir(parents=True)
    apk = write_zip(files / APK_NAME, apk_entries(PACKAGE), zipfile.ZIP_DEFLATED)
    obb, other_obb = files / MAIN_OBB, other / MAIN_OBB
    obb.write_bytes(random.Random(914).randbytes(OBB_BYTES))
    other_obb.write_bytes(random.Random(915).randbytes(OBB_BYTES))
    shutil.copyfile(apk, layout / APK_NAME)
    shutil.copyfile(obb, layout / "Android" / "obb" / PACKAGE / MAIN_OBB)
    xapk_entries = [(APK_NAME, apk.read_bytes()), ("icon.png", b"EEH smoke stand-in, not a picture\n"), (OBB_INSIDE, obb.read_bytes()), ("manifest.json", xapk_manifest())]
    xapk = write_zip(folder / XAPK_NAME, xapk_entries, zipfile.ZIP_STORED)
    slip = write_zip(folder / "slip.xapk", [("../evil.apk", apk.read_bytes())] + xapk_entries, zipfile.ZIP_STORED)
    wrong = write_zip(other / (OTHER_PACKAGE + ".apk"), apk_entries(OTHER_PACKAGE), zipfile.ZIP_DEFLATED)
    print(f"fixtures in {folder}: {APK_NAME} {apk.stat().st_size} bytes, {MAIN_OBB} {OBB_BYTES} bytes (and a different one), {XAPK_NAME} {xapk.stat().st_size} bytes")
    return {"apk": apk, "obb": obb, "other_obb": other_obb, "xapk": xapk, "folder": layout, "slip": slip, "wrong": wrong,
            "sizes": {"base": apk.stat().st_size, "main_obb": OBB_BYTES}, "hashes": {"base": inspection.hash_file(apk), "main_obb": inspection.hash_file(obb), "other_obb": inspection.hash_file(other_obb)}}


# ----- the fake adb: the build output copied into --work as adb.exe, fake_adb.json (one ready phone with the game), its events -----
def make_fake_adb(folder, build, fixtures):
    folder.mkdir()
    for name in FAKE_FILES:
        shutil.copy2(build / name, folder / name)
    shutil.copy2(build / FAKE_FILES[0], folder / "adb.exe")
    write_fake_control(folder / "adb.exe", fixtures, 0)
    return folder / "adb.exe"


def write_fake_control(adb, fixtures, delay):
    control = {"devices": [SERIAL + "            device usb:1-1 product:panther model:" + MODEL + " device:panther transport_id:1"],
               "packages": {SERIAL: [REMOTE_APK]},
               "files": {REMOTE_APK: str(fixtures["apk"]), OBB_FOLDER + MAIN_OBB: str(fixtures["obb"])},
               "pullDelayMilliseconds": delay}
    (adb.parent / "fake_adb.json").write_text(json.dumps(control), encoding="utf-8")


def fake_events(adb):
    path = adb.parent / "fake_adb_events.jsonl"
    events = []
    for text in (path.read_text(encoding="utf-8").splitlines() if path.is_file() else []):
        try:
            events.append(json.loads(text))
        except ValueError:
            pass
    return events


def write_command_problems(events):
    # Every command the fake was asked for must be one of the read-only ones; "refused" is what it logs for anything else (install, push, rm, kill-server...).
    problems = [f"the fake adb refused {event.get('arguments')}" for event in events if event.get("event") == "refused"]
    for event in (event for event in events if event.get("event") == "started"):
        arguments = event.get("arguments") or []
        rest = arguments[2:] if arguments[:1] == ["-s"] else arguments
        if not any(rest[:len(verb)] == verb for verb in READ_ONLY_VERBS):
            problems.append(f"the fake adb was asked for a command that is not read only: {arguments}")
    return problems


# ----- --real: the reference XAPK, read only, and its APK and OBB streamed into --work -----
def reference_facts(xapk):
    status = xapk.stat()
    return {"size": status.st_size, "mtime": status.st_mtime_ns}


def reference_problems(xapk):
    facts = reference_facts(xapk)
    if facts["size"] != REFERENCE["size"]:
        return [f"{xapk} is {facts['size']} bytes, not the reference {REFERENCE['size']}"]
    found = inspection.hash_file(xapk)
    return [] if found == REFERENCE["sha256"] else [f"{xapk} SHA-256 is {found}, not the reference {REFERENCE['sha256']}"]


def entry_name_problem(name):
    parts = name.split("/")
    if not name or "\\" in name or ":" in name or name.startswith("/") or any(part in ("", ".", "..") for part in parts):
        return f"unsafe entry name {name!r}"
    return None


def extract_reference(xapk, folder):
    # Only the root *.apk entries and the expansions manifest.json lists, streamed in 1 MiB blocks into new files (never overwriting), names checked first.
    folder.mkdir(parents=True)
    with zipfile.ZipFile(xapk) as archive:
        info = archive.getinfo("manifest.json")
        if info.file_size > MANIFEST_LIMIT:
            raise RuntimeError(f"manifest.json is {info.file_size} bytes")
        manifest = json.loads(archive.read(info).decode("utf-8"))
        wanted = [name for name in archive.namelist() if "/" not in name and name.lower().endswith(".apk")]
        wanted += [expansion["file"] for expansion in manifest.get("expansions") or []]
        problems = [problem for problem in map(entry_name_problem, wanted) if problem]
        if problems or len(set(wanted)) != len(wanted):
            raise RuntimeError(f"the reference XAPK holds entries the smoke will not extract: {problems or wanted}")
        for name in wanted:
            with archive.open(name) as source, open(folder / name.split("/")[-1], "xb") as target:
                shutil.copyfileobj(source, target, 1 << 20)
    return {name.split("/")[-1]: (folder / name.split("/")[-1]).stat().st_size for name in wanted}


# ===== 3. RUN: what executes when this file is used =====
# (none: imported by launcher/Tests/Smoke/android_import_smoke.py)
