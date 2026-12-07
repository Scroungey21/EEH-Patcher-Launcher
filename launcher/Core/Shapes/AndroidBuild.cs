// FILE: launcher/Core/Shapes/AndroidBuild.cs
// WHAT: An imported Android build, the build.json in <data folder>\android\<versionCode>\ (BUILD_PROMPT 5.1.1): package, version name and code, every stored file with size and SHA-256, the warnings, the source and the import time.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/AndroidSource.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The comparison key is Package, VersionCode, VersionName and Files (in their fixed order: base, splits by name, main OBB, patch OBB): two imports
// with equal keys are the same build, whatever their Source, Warnings or ImportedUtc. VersionCode comes from the base APK's binary
// AndroidManifest.xml and names the folder. ImportedUtc is passed in by the action. Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidBuild(
    [property: JsonPropertyName("package"), JsonPropertyOrder(1)] string Package,
    [property: JsonPropertyName("versionName"), JsonPropertyOrder(2)] string VersionName,
    [property: JsonPropertyName("versionCode"), JsonPropertyOrder(3)] int VersionCode,
    [property: JsonPropertyName("files"), JsonPropertyOrder(4)] IReadOnlyList<AndroidBuildFile> Files,
    [property: JsonPropertyName("warnings"), JsonPropertyOrder(5)] IReadOnlyList<AndroidWarning> Warnings,
    [property: JsonPropertyName("source"), JsonPropertyOrder(6)] AndroidSource Source,
    [property: JsonPropertyName("importedUtc"), JsonPropertyOrder(7)] DateTimeOffset ImportedUtc)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only; the key comparison is AndroidImportRules' work)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
