// FILE: launcher/Core/Shapes/ErrorCode.cs
// WHAT: The one enum of error codes; each member carries its JSON wire name (BUILD_PROMPT 7.1), for example GameRunning is "GAME_RUNNING".
// ROLE: Shapes
// TALKS TO: nothing
// EDIT HERE: add a member with its [JsonStringEnumMemberName] wire name in UPPER_SNAKE_CASE; the UI and the CLI share this list.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The converter on the enum makes every serializer with default options write the wire name.
[JsonConverter(typeof(JsonStringEnumConverter<ErrorCode>))]
public enum ErrorCode
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("GAME_RUNNING")]
    GameRunning,

    [JsonStringEnumMemberName("NOT_FOUND")]
    NotFound,

    [JsonStringEnumMemberName("INVALID_ARGUMENT")]
    InvalidArgument,

    [JsonStringEnumMemberName("UNKNOWN_COMMAND")]
    UnknownCommand,

    [JsonStringEnumMemberName("INTERNAL")]
    Internal,

    // Phase 1, install and files (BUILD_PROMPT 5.2): no folder with epic.exe and epic_Data in the given path, the last used folder or the Steam libraries.
    [JsonStringEnumMemberName("INSTALL_NOT_FOUND")]
    InstallNotFound,

    // No restoration/backups/baseline_*/game_files_manifest.json next to the install (a plain Steam install has none).
    [JsonStringEnumMemberName("BASELINE_MISSING")]
    BaselineMissing,

    // The baseline manifest exists but cannot be read as a list of {path, size, sha256}.
    [JsonStringEnumMemberName("BASELINE_INVALID")]
    BaselineInvalid,

    // Phase 1, extract-art (BUILD_PROMPT 4.4): a texture or the Lithos font the launcher needs is not in epic_Data (or the game data folder is missing).
    // (PYTHON_MISSING, UNITYPY_MISSING and PYTHON_MODULE_MISSING were removed on 2026-12-14: the art is read by the launcher's own engine, no Python.)
    [JsonStringEnumMemberName("ART_SOURCE_MISSING")]
    ArtSourceMissing,

    // A needed texture uses a format the launcher does not decode (launcher/Core/Rules/TextureDecodeRules.cs lists the decoded ones).
    [JsonStringEnumMemberName("ART_FORMAT_UNSUPPORTED")]
    ArtFormatUnsupported,

    // The art could not be read or written in another way (an unreadable asset file, an image that cannot be encoded), or the art folder could not be swapped in.
    [JsonStringEnumMemberName("ART_EXTRACTION_FAILED")]
    ArtExtractionFailed,

    // The user stopped a long action (Check files) before it finished; nothing was changed.
    [JsonStringEnumMemberName("CANCELLED")]
    Cancelled,

    // Phase 2, patch lifecycle (BUILD_PROMPT 5.2, 7.4): there is no epic_Data/Managed/Assembly-CSharp.dll.orig, so nothing can be patched or put back
    // (verify, repair and remove-patch need it; a plain Steam install has none, and creating one is not done without asking the user).
    [JsonStringEnumMemberName("ORIGINAL_MISSING")]
    OriginalMissing,

    // The IlPatcher program or the EEHOffline.dll helper that ship in Patcher\ next to eeh-core (or the ones named in --json-args) are missing.
    [JsonStringEnumMemberName("PATCHER_MISSING")]
    PatcherMissing,

    // IlPatcher could not start, exited with an error, reported a failed patch, failed its IL validation or wrote no DLL; nothing in the game was changed.
    [JsonStringEnumMemberName("PATCH_FAILED")]
    PatchFailed,

    // The backup of the game files could not be written or did not read back with the hashes it was written with; nothing in the game was changed.
    // Phase 6: also a mod file's original (backups\mods\originals) or a set-aside copy (backups\mods\displaced).
    [JsonStringEnumMemberName("BACKUP_FAILED")]
    BackupFailed,

    // The backup named for rollback is not a backup of this install (an unknown id, a path, or another install's backup). A missing or empty id is INVALID_ARGUMENT.
    [JsonStringEnumMemberName("BACKUP_NOT_FOUND")]
    BackupNotFound,

    // The backup exists but cannot be put back safely: a launcher backup whose files no longer match its record or whose record cannot be read, or a deploy
    // (live_*) backup whose DLL is missing, unreadable or not the .NET assembly it is named for (truncated, for example). Nothing in the game was changed.
    // Phase 3: also a save backup (or a deleted profile's backup) whose files no longer match its backup.json, or a save_registry.reg that is not one
    // registry file naming one key and its subkeys; and BACKUP_NOT_FOUND an id that is not a save backup of the active profile or a deleted profile's backup.
    [JsonStringEnumMemberName("BACKUP_DAMAGED")]
    BackupDamaged,

    // A game file could not be written or removed; the message says whether the files were put back from the backup it names.
    // Phase 6: also a mod file written or removed by a reconcile or mod-resolve.
    [JsonStringEnumMemberName("GAME_WRITE_FAILED")]
    GameWriteFailed,

    // After writing, a game file's hash is not the one it should have; the files were put back from the backup the message names.
    // Phase 3: also when the live save, exported again after a restore, reset, switch or recovery, is not the save that was written (registry values
    // compared key-independently, eeh_local.db by SHA-256, key presence); the message says whether the save taken before was put back.
    // Phase 6: also a mod file, original or set-aside copy whose hash after writing is not the expected one.
    [JsonStringEnumMemberName("VERIFY_MISMATCH")]
    VerifyMismatch,

    // Another repair, remove-patch or rollback is running for this data folder (its lock file is held).
    // Phase 3, also another save or profile write on this data folder or on the same save (key and folder), or a session sentinel whose writer still holds the lock.
    [JsonStringEnumMemberName("OPERATION_IN_PROGRESS")]
    OperationInProgress,

    // Phase 3, saves and profiles (BUILD_PROMPT 5.3, 7.3): no profile with that id in the data folder's profiles\ (a missing or empty id is INVALID_ARGUMENT).
    [JsonStringEnumMemberName("PROFILE_NOT_FOUND")]
    ProfileNotFound,

    // The profile is the active one, whose save is the live save: it cannot be deleted ("Switch to another profile first"), nor switched to again.
    [JsonStringEnumMemberName("PROFILE_ACTIVE")]
    ProfileActive,

    // The profile is the last one left; there is always at least one profile.
    [JsonStringEnumMemberName("PROFILE_LAST")]
    ProfileLast,

    // A profile name that is empty after trimming, longer than the limit, or holds a control character.
    [JsonStringEnumMemberName("PROFILE_NAME_INVALID")]
    ProfileNameInvalid,

    // Another live profile already has that name (case ignored); deleted profiles do not count.
    [JsonStringEnumMemberName("PROFILE_NAME_TAKEN")]
    ProfileNameTaken,

    // The folder given to save-restore does not exist or holds no save in the SaveGuard layout (save_registry.reg, persistent\, had_key.txt).
    [JsonStringEnumMemberName("SAVE_NOT_FOUND")]
    SaveNotFound,

    // The backup of the save could not be written, or did not read back with the hashes it was written with; the save was not changed.
    [JsonStringEnumMemberName("SAVE_BACKUP_FAILED")]
    SaveBackupFailed,

    // Writing the live save (registry import or eeh_local.db) failed part way; the message says whether the backup taken first was put back.
    [JsonStringEnumMemberName("SAVE_WRITE_FAILED")]
    SaveWriteFailed,

    // reg.exe could not run, or refused an export, delete or import of the save key; its exit code and error text are in the message.
    [JsonStringEnumMemberName("REGISTRY_FAILED")]
    RegistryFailed,

    // A session.sentinel is left from a session or save operation that did not end (BUILD_PROMPT 6.5): save writes wait until recover is answered with
    // Keep current or Restore backup. Back up now and every read stay allowed.
    [JsonStringEnumMemberName("RECOVERY_PENDING")]
    RecoveryPending,

    // EEH_SAVE_KEY or EEH_SAVE_FOLDER is set but not usable (a key outside HKCU\Software, an empty or relative folder, a folder inside the data folder);
    // the launcher never falls back to the real save when an override is wrong.
    [JsonStringEnumMemberName("SAVE_LOCATION_INVALID")]
    SaveLocationInvalid,

    // Phase 4. Play is refused because the patch is not patched and verified now (missing, broken, interrupted, or its files changed since the last
    // verify); the message carries the patch state's own sentence and the UI offers one Repair button (BUILD_PROMPT 5.1).
    [JsonStringEnumMemberName("PATCH_NOT_READY")]
    PatchNotReady,

    // Phase 4. epic.exe could not be started (missing, blocked, or it ended before it could be held); the session sentinel is removed and the save was
    // not touched (the before_play backup stays in Saves).
    [JsonStringEnumMemberName("GAME_START_FAILED")]
    GameStartFailed,

    // Phase 4. The ReShade switch was changed but the game folder has neither d3d9.dll nor d3d9.dll.eeh-disabled.
    [JsonStringEnumMemberName("RESHADE_NOT_INSTALLED")]
    ReshadeNotInstalled,

    // Phase 4. The game folder has both d3d9.dll and d3d9.dll.eeh-disabled, or a rename failed: the launcher overwrites neither; the message names both.
    [JsonStringEnumMemberName("RESHADE_CONFLICT")]
    ReshadeConflict,

    // Phase 4. graphics-set got a width or height outside 640..7680 by 480..4320, or only one of the two.
    [JsonStringEnumMemberName("DISPLAY_INVALID")]
    DisplayInvalid,

    // Phase 9a, Android import (BUILD_PROMPT 5.1, 5.1.1). The source cannot be imported as it is: not a ZIP (APK or XAPK), a damaged or truncated
    // archive, an entry name that is unsafe (.., an absolute path, a drive letter, a backslash) or appears twice, an absurd size, a binary
    // AndroidManifest.xml that cannot be read, an XAPK without manifest.json or whose manifest.json disagrees with its APK, no base APK or two, an OBB
    // name that is not main./patch.<version code>.<package>.obb in a files import, an expansion the manifest lists but the archive lacks, or a folder
    // holding several builds of the game. The message names the file and the reason; nothing was stored. (A missing source path is NOT_FOUND.)
    [JsonStringEnumMemberName("ANDROID_SOURCE_INVALID")]
    AndroidSourceInvalid,

    // Phase 9a. The APK's package is not com.gamevil.elements (the launcher manages only this game), or a split APK or OBB given with it names
    // another package.
    [JsonStringEnumMemberName("ANDROID_PACKAGE_MISMATCH")]
    AndroidPackageMismatch,

    // Phase 9a. A build with this version code is already imported with different files, and replace was not passed; the app asks first (sheet) and
    // repeats the import with replace. Nothing was changed.
    [JsonStringEnumMemberName("ANDROID_VERSION_EXISTS")]
    AndroidVersionExists,

    // Phase 9a. The data folder's drive has not enough free space for the files (checked before copying, with a margin), or it filled up during the
    // copy; the temporary folder was removed and the stored builds were not changed.
    [JsonStringEnumMemberName("DISK_FULL")]
    DiskFull,

    // Phase 9a, phone over USB (BUILD_PROMPT 5.1 source 5, 5.6). No adb.exe: none given, none on PATH, and no usable settings adbPath; or the one
    // found does not run "adb version". The launcher never downloads it; Tools says how to get Android platform-tools.
    [JsonStringEnumMemberName("ADB_NOT_FOUND")]
    AdbNotFound,

    // Phase 9a. adb lists no device, or not the serial that was asked for.
    [JsonStringEnumMemberName("ADB_NO_DEVICE")]
    AdbNoDevice,

    // Phase 9a. Several devices are attached and no serial was given; the message lists them (the app lets the user choose).
    [JsonStringEnumMemberName("ADB_SEVERAL_DEVICES")]
    AdbSeveralDevices,

    // Phase 9a. The phone is listed as unauthorized: accept the "Allow USB debugging?" prompt on the phone, then try again.
    [JsonStringEnumMemberName("ADB_UNAUTHORIZED")]
    AdbUnauthorized,

    // Phase 9a. The phone is offline or in another state than ready (bootloader, recovery, no permissions, ...).
    [JsonStringEnumMemberName("ADB_DEVICE_OFFLINE")]
    AdbDeviceOffline,

    // Phase 9a. adb shell pm path com.gamevil.elements lists no APK: the game is not installed on that phone.
    [JsonStringEnumMemberName("ADB_PACKAGE_NOT_INSTALLED")]
    AdbPackageNotInstalled,

    // Phase 9a. adb could not start, timed out, exited with an error, or a pull did not leave the file with the size the phone reported; the
    // message carries adb's own error line. Nothing was stored.
    [JsonStringEnumMemberName("ADB_FAILED")]
    AdbFailed,

    // Phase 5 (runtime flags, BUILD_PROMPT 7.7). The patch in the game folder cannot switch gameplay changes off (it was not made by this launcher's
    // patcher, or the launcher ships no switch catalogue), and the asked change or the active profile needs a change off. Repair first. Nothing was changed.
    [JsonStringEnumMemberName("FLAGS_UNSUPPORTED")]
    FlagsUnsupported,

    // Phase 5. <game>\eeh_flags.json could not be written, or did not read back as written, so the game was not started (Play) or the file was left as it
    // was (flags-write); the session record was removed. The message names the file and why.
    [JsonStringEnumMemberName("FLAGS_WRITE_FAILED")]
    FlagsWriteFailed,

    // Phase 6, mods (BUILD_PROMPT 5.4, 7.2). The ZIP or its eeh-mod.json breaks a rule (an unknown or duplicate key, a bad value, a path a mod may not
    // write, a listed file missing from the ZIP or an entry it does not list, a SHA-256 that does not match); the message names it. Nothing was stored.
    [JsonStringEnumMemberName("MOD_INVALID")]
    ModInvalid,

    // Phase 6. A code mod (kind il-patch: "Code mods are not supported yet."), or enabling a mod that runs on Android only before Phase 9b. Nothing was changed.
    [JsonStringEnumMemberName("MOD_UNSUPPORTED")]
    ModUnsupported,

    // Phase 6. No installed mod with that id (or, for mod-resolve, no deployed file with that path); also a newly enabled id that is not installed.
    [JsonStringEnumMemberName("MOD_NOT_FOUND")]
    ModNotFound,

    // Phase 6. That id is installed with the same version but other bytes, or with a higher version, and replace was not passed. Nothing was changed.
    [JsonStringEnumMemberName("MOD_VERSION_EXISTS")]
    ModVersionExists,

    // Phase 6. mod-set would enable both mods of a declared conflicts pair. Nothing was changed.
    [JsonStringEnumMemberName("MOD_CONFLICT")]
    ModConflict,

    // Phase 6. mod-set would leave an enabled mod whose dependency is not installed, out of its range or switched off. Nothing was changed.
    [JsonStringEnumMemberName("MOD_DEPENDENCY")]
    ModDependency,

    // Phase 6. The mod's "game" range does not include the restoration build (launcher/Core/Rules/ModRules.cs). Nothing was changed.
    [JsonStringEnumMemberName("MOD_GAME_VERSION")]
    ModGameVersion,

    // Phase 6. Play or Apply now refused before anything was written: the profile's enabled mods break a rule now (a conflict, a dependency, the game
    // range, Android only, reached without mod-set), or a mod's op does not fit this game, or a path is a link. The message lists every problem.
    [JsonStringEnumMemberName("MOD_BLOCKED")]
    ModBlocked,

    // Phase 6. A deployed mod file was changed outside the launcher: Play (and reverting every mod) waits until the user chooses Redeploy or Keep in
    // Mods. Nothing was changed.
    [JsonStringEnumMemberName("MOD_DAMAGED")]
    ModDamaged,

    // Phase 6. mods/deployed.json belongs to another game folder; every mod write is refused until the record is adopted or set aside. Nothing was changed.
    [JsonStringEnumMemberName("MOD_INSTALL_MISMATCH")]
    ModInstallMismatch,

    // Phase 6. mods/deployed.json (or the journal) cannot be read, or it was lost while a mod's bytes are still live; nothing was written, and Mods
    // offers to rebuild the record or set it aside.
    [JsonStringEnumMemberName("MOD_RECORD_INVALID")]
    ModRecordInvalid,

    // Phase 6. A reconcile stopped part way (a file in use, a write or check that failed, the game started meanwhile); the files it had finished were
    // put back, and the message says whether that worked.
    [JsonStringEnumMemberName("MOD_APPLY_FAILED")]
    ModApplyFailed,

    // Phase 6, repositories (BUILD_PROMPT 5.4 Browse, 7.3). An address that is not https (http only for 127.0.0.1, [::1] or localhost), or an index that
    // is not JSON, has no "mods" list or is larger than 1 MiB. Nothing was stored.
    [JsonStringEnumMemberName("REPOSITORY_INVALID")]
    RepositoryInvalid,

    // Phase 6. The repository could not be reached: a connection error, a timeout, a redirect the address rule refuses, or a status other than 2xx.
    [JsonStringEnumMemberName("REPOSITORY_UNREACHABLE")]
    RepositoryUnreachable,

    // Phase 6. The address is not one the user added, or its cached index does not list that id and version.
    [JsonStringEnumMemberName("REPOSITORY_NOT_FOUND")]
    RepositoryNotFound,

    // Phase 6. The download's size or SHA-256 is not the index's; the file was deleted and nothing was installed.
    [JsonStringEnumMemberName("REPOSITORY_DOWNLOAD_MISMATCH")]
    RepositoryDownloadMismatch,

    // ReShade add-on (2026-12-13). Install or update was refused because the game folder holds a ReShade the launcher did not install ("installed by
    // you"); the launcher changes it only through reshade-adopt, which backs it up first. Nothing was changed.
    [JsonStringEnumMemberName("RESHADE_USER_INSTALLED")]
    ReshadeUserInstalled,

    // ReShade add-on (2026-12-13). Update or remove was asked for, but the launcher did not install the ReShade of this game folder (none, or not its
    // bytes). Nothing was changed.
    [JsonStringEnumMemberName("RESHADE_NOT_MANAGED")]
    ReshadeNotManaged,

    // ReShade add-on (2026-12-13). reshade.me or GitHub could not be reached, answered with an error, took too long, redirected where the address
    // rule refuses, or sent more than the size limit. Nothing was changed in the game folder.
    [JsonStringEnumMemberName("RESHADE_UNREACHABLE")]
    ReshadeUnreachable,

    // ReShade add-on (2026-12-13). What was downloaded is not what the launcher expects: no version on the page, no ZIP or no ReShade32.dll in the
    // setup, no Shaders folder in the shaders ZIP, or an unsafe entry. Nothing was changed in the game folder.
    [JsonStringEnumMemberName("RESHADE_PACKAGE_INVALID")]
    ReshadePackageInvalid,

    // ReShade add-on (2026-12-13). A game file could not be written, removed or checked; every file of the operation was put back as it was (the
    // message says so, or names what could not be put back).
    [JsonStringEnumMemberName("RESHADE_WRITE_FAILED")]
    ReshadeWriteFailed,

    // Launcher updates (2026-12-13). GitHub could not be reached, answered with an error (a missing repository or a rate limit too), took too long,
    // redirected where the address rule refuses, or sent more than the size limit. Nothing was changed.
    [JsonStringEnumMemberName("UPDATE_UNREACHABLE")]
    UpdateUnreachable,

    // Launcher updates (2026-12-13). What GitHub sent is not a usable release: unreadable release JSON or SHA256SUMS.txt, an unsafe ZIP entry, or a
    // release folder whose manifest is missing, for another version or does not match its files. Nothing was changed in the launcher's folder.
    [JsonStringEnumMemberName("UPDATE_INVALID")]
    UpdateInvalid,

    // Launcher updates (2026-12-13). The downloaded ZIP's SHA-256 is not the one SHA256SUMS.txt gives; the download was deleted. Nothing was changed.
    [JsonStringEnumMemberName("UPDATE_HASH_MISMATCH")]
    UpdateHashMismatch,

    // Launcher updates (2026-12-13). The launcher's own folder cannot be written (for example under Program Files), so it cannot update itself in
    // place; the release page is offered instead. Nothing was changed.
    [JsonStringEnumMemberName("UPDATE_FOLDER_NOT_WRITABLE")]
    UpdateFolderNotWritable,

    // Launcher updates (2026-12-13). The launcher's folder has no eeh-launcher-files.json (a build from source, not a release ZIP), so the launcher
    // does not know which files are its own and never replaces any; the release page is offered instead. Nothing was changed.
    [JsonStringEnumMemberName("UPDATE_NOT_MANAGED")]
    UpdateNotManaged,

    // Launcher updates (2026-12-13). The swap of the launcher's files failed (a file in use, a full disk, the old launcher still running); every
    // file was put back as it was, or the message names what could not be.
    [JsonStringEnumMemberName("UPDATE_APPLY_FAILED")]
    UpdateApplyFailed,

    // Phase 7 (2026-12-14), extract. None of the chosen asset files reads as a Unity 4 asset file (format 9); one unreadable file among others is
    // a problem row of the result, not this error. Nothing was written.
    [JsonStringEnumMemberName("ASSET_FILE_UNREADABLE")]
    AssetFileUnreadable,

    // Phase 7 (2026-12-14), extract. A write into the output folder failed for a reason other than space (access denied, a path too long); the run
    // stopped, the files already written stay and the manifest lists them.
    [JsonStringEnumMemberName("EXTRACT_WRITE_FAILED")]
    ExtractWriteFailed,
}
