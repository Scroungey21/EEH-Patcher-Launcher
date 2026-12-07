// FILE: launcher/Core/Shapes/SessionKind.cs
// WHAT: What wrote a session.sentinel (BUILD_PROMPT 6.5, 7.6): a save operation that writes the live save (Phase 3) or a Play session (Phase 4).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<SessionKind>))]
public enum SessionKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // save-restore, save-reset, profile-switch or a recover that restores: written after the backup is checked, removed when the save is checked.
    [JsonStringEnumMemberName("operation")]
    Operation,

    // Phase 4: written by Play after its backup and before epic.exe starts, removed when the game exits normally.
    [JsonStringEnumMemberName("play")]
    Play,
}
