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
}
