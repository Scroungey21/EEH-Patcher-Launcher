// FILE: launcher/Core/Shapes/FileDifferenceKind.cs
// WHAT: How a game file differs from the baseline: its bytes changed, it is missing, or it is there but could not be read.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<FileDifferenceKind>))]
public enum FileDifferenceKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("changed")]
    Changed,

    [JsonStringEnumMemberName("missing")]
    Missing,

    // The file exists but gave no hash: another program holds it without sharing, or access is denied.
    [JsonStringEnumMemberName("unreadable")]
    Unreadable,
}
