// FILE: launcher/Core/Shapes/ModResolveChoice.cs
// WHAT: The user's answer for one damaged mod file (Phase 6, BUILD_PROMPT 5.4, user decision H2): write the desired bytes again, or keep the file as it is.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<ModResolveChoice>))]
public enum ModResolveChoice
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The live bytes are set aside, then the desired bytes (or the original when no enabled mod wants the path) are written.
    [JsonStringEnumMemberName("redeploy")]
    Redeploy,

    // The live bytes become the entry's bytes while the same mod id and version own the path (kept).
    [JsonStringEnumMemberName("keep")]
    Keep,
}
