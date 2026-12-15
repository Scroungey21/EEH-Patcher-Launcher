// FILE: launcher/Core/Shapes/AndroidExportArguments.cs
// WHAT: Arguments for exporting an installed Android library entry with a local signing key.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidExportArguments(
    [property: JsonPropertyName("versionCode")] int VersionCode,
    [property: JsonPropertyName("destinationFolder")] string? DestinationFolder,
    [property: JsonPropertyName("buildToolsFolder")] string? BuildToolsFolder,
    [property: JsonPropertyName("javaPath")] string? JavaPath,
    [property: JsonPropertyName("keyStorePath")] string? KeyStorePath,
    [property: JsonPropertyName("keyAlias")] string? KeyAlias,
    [property: JsonPropertyName("embedExpansion")] bool EmbedExpansion = false,
    [property: JsonPropertyName("workspaceFolder")] string? WorkspaceFolder = null,
    [property: JsonPropertyName("profile")] string? ProfileId = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The record carries file locations and the public key alias. Signing passphrases use environment variables.

    // ===== 3. RUN: what executes when this file is used =====
    // Nothing runs when the record is read.
}
