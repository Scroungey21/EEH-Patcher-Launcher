// FILE: launcher/Core/Shapes/ModSourceKind.cs
// WHAT: Where an installed mod came from: a ZIP the user chose or a repository download (BUILD_PROMPT 5.4).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<ModSourceKind>))]
public enum ModSourceKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("zip")]
    Zip,

    [JsonStringEnumMemberName("repository")]
    Repository,
}
