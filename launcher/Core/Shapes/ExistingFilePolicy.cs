// FILE: launcher/Core/Shapes/ExistingFilePolicy.cs
// WHAT: What extract does with a file that is already in the output folder: skip it (the default), or replace it when it is still exactly what an earlier extract wrote.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<ExistingFilePolicy>))]
public enum ExistingFilePolicy
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("skip")]
    Skip,

    // A file whose bytes changed since the manifest recorded them, or that no manifest lists, is kept.
    [JsonStringEnumMemberName("replace")]
    Replace,
}
