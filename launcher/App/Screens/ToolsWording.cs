// FILE: launcher/App/Screens/ToolsWording.cs
// WHAT: User-facing text for extraction results and SDK status.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ToolsScreen.axaml, launcher/App/Screens/ToolsScreen.axaml.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ExtractKindCount.cs, launcher/Core/Shapes/ExtractProblem.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs, launcher/Core/Shapes/UnityWorkspaceExport.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

internal static class ToolsWording
{
    public const string NoFolder = "No folder chosen";
    public const string NoInstall = "Select an installed copy of the game to extract its assets.";
    public const string NoKinds = "Select at least one asset kind.";
    public const string NoPreview = "The selected texture could not be opened.";
    public static readonly (AssetKind Kind, string Title, string Detail)[] ExtractKinds =
    [
        (AssetKind.Textures, "Textures", "PNG, original names"),
        (AssetKind.Audio, "Audio", "OGG and WAV, as stored"),
        (AssetKind.Models, "Models", "OBJ meshes, no materials"),
        (AssetKind.Text, "Text", "As stored, .txt or .bytes"),
        (AssetKind.Fonts, "Fonts", "TTF or OTF, as stored"),
    ];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Counts(AssetKind kind, ExtractKindCount count) =>
        $"{kind}: {count.Written} written, {count.Skipped} skipped, {count.Kept} kept, {count.Failed} failed";

    public static string Problem(ExtractProblem problem) =>
        $"{problem.Source}{(problem.Name is null ? "" : $" / {problem.Name}")} — {problem.Reason}";

    public static string Progress(ProgressLine line) =>
        $"{char.ToUpperInvariant(line.Step[0])}{line.Step[1..]}: {line.Done} of {line.Total}";

    public static string UnityWorkspaceReady(UnityWorkspaceExport workspace)
    {
        string issues = workspace.ProblemCount == 0 ? "" : $" {workspace.ProblemCount} items were skipped or could not be read.";
        return $"Exported {workspace.AssetCount:N0} assets.{issues} Add the project in Unity Hub with Unity {workspace.EditorVersion} and open ModPreview.";
    }

    public static string SdkDetails(SdkTool tool)
    {
        if (!tool.Found)
        {
            return tool.Note ?? ToolsScreen.MissingLine;
        }
        string? place = tool.Origin switch
        {
            SdkToolOrigin.Argument => "Given path",
            SdkToolOrigin.Path => "PATH",
            SdkToolOrigin.Settings => "Settings",
            SdkToolOrigin.EnvironmentVariable => "Environment",
            SdkToolOrigin.WindowsRegistry => "Registry",
            SdkToolOrigin.KnownFolder => "Known folder",
            _ => null,
        };
        return string.Join(" · ", new[] { place, tool.Path, tool.Version, tool.Note }.OfType<string>());
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Called by the Tools sections.
}
