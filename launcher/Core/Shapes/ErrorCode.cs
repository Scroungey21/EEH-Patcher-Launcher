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
}
