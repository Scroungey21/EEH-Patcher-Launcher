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

    // Phase 1, extract-art (BUILD_PROMPT 4.4): no Python interpreter could be started.
    [JsonStringEnumMemberName("PYTHON_MISSING")]
    PythonMissing,

    // Python runs but cannot import UnityPy.
    [JsonStringEnumMemberName("UNITYPY_MISSING")]
    UnityPyMissing,

    // Python runs but cannot import another module the art bridge needs (Pillow or texture2ddecoder); the message names it.
    [JsonStringEnumMemberName("PYTHON_MODULE_MISSING")]
    PythonModuleMissing,

    // A texture or the Lithos font the launcher needs is not in epic_Data (or the game data folder is missing).
    [JsonStringEnumMemberName("ART_SOURCE_MISSING")]
    ArtSourceMissing,

    // A needed texture uses a format the bridge does not decode (it decodes RGBA32, ARGB32, RGB24, DXT1 and DXT5).
    [JsonStringEnumMemberName("ART_FORMAT_UNSUPPORTED")]
    ArtFormatUnsupported,

    // The bridge ran but failed in another way, printed no result line, or the art folder could not be swapped in.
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
    [JsonStringEnumMemberName("GAME_WRITE_FAILED")]
    GameWriteFailed,

    // After writing, a game file's hash is not the one it should have; the files were put back from the backup the message names.
    // Phase 3: also when the live save, exported again after a restore, reset, switch or recovery, is not the save that was written (registry values
    // compared key-independently, eeh_local.db by SHA-256, key presence); the message says whether the save taken before was put back.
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
}
