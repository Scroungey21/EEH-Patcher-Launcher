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
    [JsonStringEnumMemberName("BACKUP_DAMAGED")]
    BackupDamaged,

    // A game file could not be written or removed; the message says whether the files were put back from the backup it names.
    [JsonStringEnumMemberName("GAME_WRITE_FAILED")]
    GameWriteFailed,

    // After writing, a game file's hash is not the one it should have; the files were put back from the backup the message names.
    [JsonStringEnumMemberName("VERIFY_MISMATCH")]
    VerifyMismatch,

    // Another repair, remove-patch or rollback is running for this data folder (its lock file is held).
    [JsonStringEnumMemberName("OPERATION_IN_PROGRESS")]
    OperationInProgress,
}
