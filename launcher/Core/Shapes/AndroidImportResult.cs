// FILE: launcher/Core/Shapes/AndroidImportResult.cs
// WHAT: The data of android-import's result (BUILD_PROMPT 5.1, 7.1): what happened, the build's folder and the build as stored now.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/AndroidBuild.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Build is the build.json now in Folder: for Unchanged it is the stored one (its first source and import time), so the app shows what is really kept.
public sealed record AndroidImportResult(
    [property: JsonPropertyName("outcome"), JsonPropertyOrder(1)] AndroidImportOutcome Outcome,
    [property: JsonPropertyName("folder"), JsonPropertyOrder(2)] string Folder,
    [property: JsonPropertyName("build"), JsonPropertyOrder(3)] AndroidBuild Build)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
