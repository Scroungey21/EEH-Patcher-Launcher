// FILE: launcher/Core/Shapes/LauncherManifest.cs
// WHAT: The release manifest eeh-launcher-files.json that every release folder carries next to EEH.Launcher.exe (2026-12-13, written by launcher/tools/build_release.py): the version and every file of the release. An update replaces or sets aside only the files a manifest lists, never anything else in the folder.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/LauncherFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Version is the user's syntax ("0.0.3a"). Files never lists the manifest itself. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LauncherManifest(
    [property: JsonPropertyName("version"), JsonPropertyOrder(1)] string Version,
    [property: JsonPropertyName("files"), JsonPropertyOrder(2)] IReadOnlyList<LauncherFile> Files)
{
    // The manifest's own file name, next to EEH.Launcher.exe in every release folder.
    public const string FileName = "eeh-launcher-files.json";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
