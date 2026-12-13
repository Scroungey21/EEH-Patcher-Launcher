// FILE: launcher/Core/Shapes/ModByteSource.cs
// WHAT: Where the bytes for a game path come from: nowhere (the file is absent), the originals store, a mod version in the mod store, or a copy set aside before overwriting.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// A plan step names the source of the bytes it writes and of the bytes the path holds now, so a failed run can be rolled back from stores alone:
// Preserved means no store holds the live bytes, so they are copied aside (backups/mods/displaced) before the path is overwritten.
[JsonConverter(typeof(JsonStringEnumConverter<ModByteSource>))]
public enum ModByteSource
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("absent")]
    Absent,

    [JsonStringEnumMemberName("original")]
    Original,

    [JsonStringEnumMemberName("store")]
    Store,

    [JsonStringEnumMemberName("preserved")]
    Preserved,
}
