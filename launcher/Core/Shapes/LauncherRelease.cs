// FILE: launcher/Core/Shapes/LauncherRelease.cs
// WHAT: The newest launcher release found on GitHub (2026-12-13, the launcher's own updates), as updates\latest.json keeps it and update-check prints it: its version and tag, the release page, the ZIP asset's name and size, the size of its SHA256SUMS.txt, and when it was read.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Version is the user's syntax without the "v" ("0.0.4"); Tag is GitHub's tag ("v0.0.4"); ZipName is "EEH-Launcher-v<version>-win-x64.zip". The
// download addresses are never stored: the launcher builds them from its own base, the tag and the name. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LauncherRelease(
    [property: JsonPropertyName("version"), JsonPropertyOrder(1)] string Version,
    [property: JsonPropertyName("tag"), JsonPropertyOrder(2)] string Tag,
    [property: JsonPropertyName("page"), JsonPropertyOrder(3)] string Page,
    [property: JsonPropertyName("zipName"), JsonPropertyOrder(4)] string ZipName,
    [property: JsonPropertyName("zipSize"), JsonPropertyOrder(5)] long ZipSize,
    [property: JsonPropertyName("sumsSize"), JsonPropertyOrder(6)] long SumsSize,
    [property: JsonPropertyName("checkedUtc"), JsonPropertyOrder(7)] DateTimeOffset CheckedUtc)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
