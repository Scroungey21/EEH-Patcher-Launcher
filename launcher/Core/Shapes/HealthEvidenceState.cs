// FILE: launcher/Core/Shapes/HealthEvidenceState.cs
// WHAT: Indicates whether a restoration evidence file could supply a report.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<HealthEvidenceState>))]
public enum HealthEvidenceState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("available")]
    Available,
    [JsonStringEnumMemberName("missing")]
    Missing,
    [JsonStringEnumMemberName("invalid")]
    Invalid,
}
