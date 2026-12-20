// FILE: launcher/Core/Shapes/UnityWorkspaceFileState.cs
// WHAT: The observed state of indexed asset bytes or their original Unity GUID.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<UnityWorkspaceFileState>))]
public enum UnityWorkspaceFileState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum only)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("unchanged")]
    Unchanged,
    [JsonStringEnumMemberName("modified")]
    Modified,
    [JsonStringEnumMemberName("missing")]
    Missing,
    [JsonStringEnumMemberName("unavailable")]
    Unavailable,
}
