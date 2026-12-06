// FILE: launcher/Core/Shapes/LogLineKind.cs
// WHAT: How the Logs screen colours one line, as the concept's data-k values do: plain, ok, warn, or dim (engine noise).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<LogLineKind>))]
public enum LogLineKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("plain")]
    Plain,

    [JsonStringEnumMemberName("ok")]
    Ok,

    [JsonStringEnumMemberName("warn")]
    Warn,

    [JsonStringEnumMemberName("dim")]
    Dim,
}
