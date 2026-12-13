// FILE: launcher/Core/Shapes/ModFileOperation.cs
// WHAT: What a mod does to one game path (BUILD_PROMPT 7.2 files[].op): replace a file the game has, or add one it does not have.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Checked against the state before mods (the recorded original, or the live file when no mod owns the path); a mismatch blocks the mod when the
// reconcile is planned (MOD_BLOCKED), never at validation.
[JsonConverter(typeof(JsonStringEnumConverter<ModFileOperation>))]
public enum ModFileOperation
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The file must be there before mods.
    [JsonStringEnumMemberName("replace")]
    Replace,

    // The file must not be there before mods; zero mods deletes it again.
    [JsonStringEnumMemberName("add")]
    Addition,
}
