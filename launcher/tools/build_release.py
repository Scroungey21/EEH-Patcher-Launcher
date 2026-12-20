# FILE: launcher/tools/build_release.py
# WHAT: Builds one launcher release (2026-12-13, the self-contained Windows release and the launcher's own updates): publishes the app and eeh-core self-contained for win-x64 into one folder (one shared .NET runtime, so a PC needs no .NET and no Python), drops the *.pdb files, writes the release manifest eeh-launcher-files.json (every file with its upper-case SHA-256 and size), packs EEH-Launcher-v<version>-win-x64.zip (forward-slash names, the files at the top of the ZIP) and writes SHA256SUMS.txt beside it. The version is <LauncherVersion> in launcher/Directory.Build.props, never a command-line value.
# ROLE: tooling
# TALKS TO: launcher/Directory.Build.props, launcher/App/EEH.Launcher.csproj, launcher/Cli/EEH.Cli.csproj
# EDIT HERE: the projects, runtime and names are the constants in SETUP. Run from anywhere:  python -B launcher/tools/build_release.py --output <empty or new folder>
#   The output folder gets EEH-Launcher-v<version>-win-x64\ (the release folder), the ZIP and SHA256SUMS.txt. Nothing is uploaded or published.

# ===== 1. SETUP: imports, settings, connections, tools =====
import argparse
import hashlib
import json
import re
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

LAUNCHER = Path(__file__).resolve().parent.parent
PROPS = LAUNCHER / "Directory.Build.props"
PROJECTS = [LAUNCHER / "App" / "EEH.Launcher.csproj", LAUNCHER / "Cli" / "EEH.Cli.csproj"]
RUNTIME = "win-x64"
MANIFEST_NAME = "eeh-launcher-files.json"
SUMS_NAME = "SHA256SUMS.txt"
DROPPED_SUFFIXES = (".pdb",)
REQUIRED_FILES = (
    "EEH.Launcher.exe", "eeh-core.exe", "hostfxr.dll", "Patcher/IlPatcher.dll",
    "Patcher/Helper/EEHOffline.dll", "Patcher/Android/EEHOffline.dll", "Patcher/flags.json",
    "LICENSE", "SOURCE.txt",
)
VERSION_PATTERN = re.compile(r"<LauncherVersion>\s*([0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}[a-z]?)\s*</LauncherVersion>")
HASH_BLOCK = 1024 * 1024
NOTICE_PACKAGES = {
    "Avalonia.Angle.Windows.Natives", "HarfBuzzSharp.NativeAssets.Win32",
    "SkiaSharp.NativeAssets.Win32", "Microsoft.NETCore.App.Runtime.win-x64",
}
NOTICE_FILES = {"license", "license.txt", "third-party-notices.txt"}


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
def read_version():
    """The launcher version written in Directory.Build.props ("0.0.3a")."""
    found = VERSION_PATTERN.search(PROPS.read_text(encoding="utf-8"))
    if found is None:
        raise SystemExit(f"No <LauncherVersion> in {PROPS}.")
    return found.group(1)


def publish(folder):
    """Both projects published self-contained for win-x64 into the same folder (they share one runtime)."""
    for project in PROJECTS:
        command = ["dotnet", "publish", str(project), "-c", "Release", "-r", RUNTIME, "--self-contained", "true", "-o", str(folder), "-nologo"]
        print("running:", " ".join(command), flush=True)
        subprocess.run(command, check=True)


def drop_symbols(folder):
    """The debugging symbols removed (they are about half the folder and no user needs them); the count."""
    dropped = [path for path in folder.rglob("*") if path.is_file() and path.suffix.lower() in DROPPED_SUFFIXES]
    for path in dropped:
        path.unlink()
    return len(dropped)


def package_directory(name, version, roots):
    for root in roots:
        package = Path(root) / name.lower() / version
        if package.is_dir():
            return package
    raise SystemExit(f"Could not find the restored package {name}/{version}.")


def copy_notices(folder):
    """Include upstream notices and notice files belonging to the runtime packages shipped in this build."""
    release_notices = folder / "third-party-notices"
    shutil.copytree(LAUNCHER / "notices", release_notices)
    libraries = json.loads((folder / "EEH.Launcher.deps.json").read_text(encoding="utf-8-sig"))["libraries"]
    assets = json.loads((PROJECTS[0].parent / "obj" / "project.assets.json").read_text(encoding="utf-8-sig"))
    included = set()
    for library in libraries:
        name, version = library.split("/", 1)
        name = name.removeprefix("runtimepack.")
        if name not in NOTICE_PACKAGES:
            continue
        package = package_directory(name, version, assets["packageFolders"])
        notices = [path for path in package.iterdir() if path.is_file() and path.name.lower() in NOTICE_FILES]
        if not notices:
            raise SystemExit(f"No license or notice files were found in {name}/{version}.")
        for notice in notices:
            shutil.copyfile(notice, release_notices / f"{name}-{notice.name}")
        included.add(name)
    if included != NOTICE_PACKAGES:
        raise SystemExit(f"Check release notices for: {', '.join(sorted(NOTICE_PACKAGES - included))}.")


def copy_project_license(folder, version):
    """Include the project's license and the tagged source location with the binaries."""
    shutil.copyfile(LAUNCHER.parent / "LICENSE", folder / "LICENSE")
    message = (
        "EEH Restoration Launcher v" + version + "\n"
        "Project code is licensed under GPL-3.0-only (see LICENSE).\n"
        f"Source for this release: https://github.com/Scroungey21/EEH-Patcher-Launcher/tree/v{version}\n"
        "Third-party notices are included in third-party-notices/. Game files are supplied by the user.\n"
    )
    (folder / "SOURCE.txt").write_text(message, encoding="utf-8", newline="\n")


def sha256_of(path):
    """Upper-case hex SHA-256 of a file, read in blocks."""
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(HASH_BLOCK), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def write_manifest(folder, version):
    """eeh-launcher-files.json: every file of the folder except itself, sorted, forward slashes; returns its entries."""
    files = []
    for path in sorted(item for item in folder.rglob("*") if item.is_file() and item.name != MANIFEST_NAME):
        relative = path.relative_to(folder).as_posix()
        files.append({"path": relative, "sha256": sha256_of(path), "size": path.stat().st_size})
    listed = {entry["path"] for entry in files}
    missing = [name for name in REQUIRED_FILES if name not in listed]
    if missing:
        raise SystemExit(f"The published folder lacks {', '.join(missing)}.")
    manifest = {"version": version, "files": files}
    (folder / MANIFEST_NAME).write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8", newline="\n")
    return files


def write_zip(folder, files, zip_path):
    """The release ZIP: the manifest first, then every listed file at its forward-slash path (never Compress-Archive, which writes backslashes)."""
    with zipfile.ZipFile(zip_path, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        archive.write(folder / MANIFEST_NAME, MANIFEST_NAME)
        for entry in files:
            archive.write(folder / entry["path"], entry["path"])


def write_sums(zip_path):
    """SHA256SUMS.txt beside the ZIP, in sha256sum's format (lower-case hash, two spaces, the name)."""
    line = f"{sha256_of(zip_path).lower()}  {zip_path.name}\n"
    (zip_path.parent / SUMS_NAME).write_text(line, encoding="utf-8", newline="\n")
    return line


def prepare_output(output):
    """The output folder: created, or refused unless it is empty (an earlier release is never overwritten)."""
    output.mkdir(parents=True, exist_ok=True)
    if any(output.iterdir()):
        raise SystemExit(f"{output} is not empty; choose an empty or new folder.")


def main(arguments):
    parser = argparse.ArgumentParser(description="Build the self-contained launcher release folder, ZIP and SHA256SUMS.txt.")
    parser.add_argument("--output", required=True, help="an empty or new folder for the release folder, the ZIP and SHA256SUMS.txt")
    options = parser.parse_args(arguments)
    output = Path(options.output).resolve()
    prepare_output(output)
    version = read_version()
    name = f"EEH-Launcher-v{version}-{RUNTIME}"
    folder = output / name
    publish(folder)
    copy_notices(folder)
    copy_project_license(folder, version)
    unexpected = [path.relative_to(folder) for path in folder.rglob("*")
                  if path.name.lower() == "bridge" or path.suffix.lower() == ".py"]
    if unexpected:
        raise SystemExit(f"The release contains the retired Python bridge: {unexpected[0]}")
    dropped = drop_symbols(folder)
    files = write_manifest(folder, version)
    zip_path = output / f"{name}.zip"
    write_zip(folder, files, zip_path)
    sums = write_sums(zip_path)
    unpacked = sum(entry["size"] for entry in files)
    print(f"version {version}: {len(files)} files ({unpacked / 1048576:.1f} MiB unpacked, {dropped} .pdb dropped)")
    print(f"{zip_path} ({zip_path.stat().st_size / 1048576:.1f} MiB)")
    print(f"{SUMS_NAME}: {sums.strip()}")
    return 0


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    shutil.which("dotnet") or sys.exit("dotnet is not on PATH.")
    sys.exit(main(sys.argv[1:]))
