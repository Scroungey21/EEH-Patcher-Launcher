// FILE: launcher/Core/Shapes/ModInstallOutcome.cs
// WHAT: What installing a mod ZIP does to the store given the version already installed for that id: a first install, nothing (same version, same bytes), an upgrade, a replace the user asked for, or a refusal (MOD_VERSION_EXISTS).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Decided by launcher/Core/Rules/ModStoreRules.cs; one installed version per id, version folders compared with case ignored.
[JsonConverter(typeof(JsonStringEnumConverter<ModInstallOutcome>))]
public enum ModInstallOutcome
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("first")]
    First,

    [JsonStringEnumMemberName("unchanged")]
    Unchanged,

    [JsonStringEnumMemberName("upgrade")]
    Upgrade,

    [JsonStringEnumMemberName("replace")]
    Replace,

    [JsonStringEnumMemberName("version-exists")]
    VersionExists,
}
