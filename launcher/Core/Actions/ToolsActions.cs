// FILE: launcher/Core/Actions/ToolsActions.cs
// WHAT: The Tools action group (BUILD_PROMPT 4.4, 5.6, 7.1): extract-art writes the launcher's art from the detected install into a staging folder next to the art folder, checks every expected file, then swaps it in (the old art kept as art.previous), one run per art folder at a time; MissingArt tells the stage which art files are absent; Phase 9a: sdk-status (the Android platform-tools row) and, app only, the platform-tools page for Tools' "Set up". Never writes in the game folder.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/InstallActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ArtExtraction.cs, launcher/Core/Shapes/ArtSource.cs, launcher/Core/Shapes/ExtractArtArguments.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Rules/ArtRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ExplorerConnection.cs, launcher/Core/Actions/ArtExtractActions.cs, launcher/Core/Actions/SdkActions.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/LauncherSettings.cs, launcher/Core/Shapes/SdkStatusArguments.cs
// EDIT HERE: the result keys and the user-facing sentences are the constants in SETUP; which files count as complete art is ArtRules.ExpectedFiles.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ToolsActions
{
    public const string ArtKey = "art";
    public const string MissingKey = "missing";
    public const string SdksKey = "sdks";
    private const string ArtOverlapsGame = "The art folder must be outside the game folder and must not contain it: the launcher never writes, moves or deletes game files.";
    private const string NotArtFolder = "{0} holds files or folders that are not launcher art; extract-art replaces only a folder that holds art.";
    private const string NotUsableFolder = "Not a usable art folder path: \"{0}\".";
    private const string AlreadyRunning = "Another extract-art is already writing {0}; try again when it has finished.";
    private const string StagingFailed = "The launcher could not create a folder next to {0} to extract the art into.";
    private const string FilesMissing = "The art extraction finished but did not write: {0}.";
    private const string SwapFailed = "The new art could not be put in place of {0}; the art there was left as it was.";
    private const string PageFailed = "The platform-tools page could not be opened. Open developer.android.com/tools/releases/platform-tools in a browser.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Detects the install, holds the art folder's lock, extracts into "<art folder>.staging-<time>-<id>", checks the files, then swaps the staging folder in.
    // On any failure the staging folder is removed and the art folder is untouched. Data: {"art": ArtExtraction}.
    public static ActionResult ExtractArt(ExtractArtArguments arguments, IProgress<ProgressLine>? progress)
    {
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        (string? artFolder, ActionResult? refused) = ChooseArtFolder(arguments.ArtFolder, install.Folder);
        if (refused is not null)
        {
            return refused;
        }
        using IDisposable? held = DataFolderConnection.LockArtFolder(artFolder!);
        if (held is null)
        {
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, string.Format(AlreadyRunning, artFolder));
        }
        DataFolderConnection.RemoveStaleStaging(artFolder!, ArtRules.StaleStagingAge);
        return ExtractInto(artFolder!, install.Folder, arguments.UpscaledFolder, progress);
    }

    // The part of ExtractArt that runs under the lock: a fresh staging folder, the extraction, the check and the swap.
    private static ActionResult ExtractInto(string artFolder, string installFolder, string? upscaledFolder, IProgress<ProgressLine>? progress)
    {
        string? staging = DataFolderConnection.CreateArtStaging(artFolder);
        if (staging is null)
        {
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, string.Format(StagingFailed, artFolder));
        }
        string? upscaled = upscaledFolder is null ? GameFolderConnection.UpscaledFolder(installFolder) : GameFolderConnection.FullFolder(upscaledFolder);
        ActionResult extracted = ArtExtractActions.Write(GameFolderConnection.DataFolder(installFolder), staging, upscaled, progress);
        ActionResult result = extracted.Ok ? PutInPlace(extracted, staging, artFolder) : extracted;
        if (!result.Ok)
        {
            DataFolderConnection.RemoveStaging(staging);
        }
        return result;
    }

    // The art folder as a full path (the data folder's art\ when none is given). Refused, before anything is written, when it is unusable,
    // lies in the game folder or holds it (as written and with junctions and links resolved), or when it or its .previous holds anything but art.
    private static (string? Folder, ActionResult? Refused) ChooseArtFolder(string? chosen, string installFolder)
    {
        string? folder = chosen is null ? DataFolderConnection.ArtFolder : GameFolderConnection.FullFolder(chosen);
        string? problem = folder is null ? string.Format(NotUsableFolder, chosen)
            : OverlapsInstall(folder, installFolder) ? ArtOverlapsGame
            : !HoldsOnlyArt(folder) ? string.Format(NotArtFolder, folder)
            : !HoldsOnlyArt(DataFolderConnection.PreviousArtFolder(folder)) ? string.Format(NotArtFolder, DataFolderConnection.PreviousArtFolder(folder))
            : null;
        if (problem is not null)
        {
            DataFolderConnection.AppendLogLine($"ToolsActions.ExtractArt: refused the art folder {folder ?? chosen}: {problem}");
            return (null, ActionResult.Failure(ErrorCode.InvalidArgument, problem));
        }
        return (folder, null);
    }

    // The art folder and its .previous (the staging folder and the lock are their siblings) against the install, both as written and as Windows resolves them,
    // so a junction or link on any folder above the art folder cannot lead the swap into the game folder.
    private static bool OverlapsInstall(string artFolder, string installFolder)
    {
        string resolvedInstall = FileSystemConnection.FinalPath(installFolder);
        string previous = DataFolderConnection.PreviousArtFolder(artFolder);
        return ArtRules.Overlaps(artFolder, installFolder)
            || ArtRules.Overlaps(FileSystemConnection.FinalPath(artFolder), resolvedInstall)
            || ArtRules.Overlaps(FileSystemConnection.FinalPath(previous), resolvedInstall);
    }

    private static bool HoldsOnlyArt(string folder)
    {
        return ArtRules.HoldsOnlyArt(FileSystemConnection.FileSizes(folder).Select(file => file.Name), FileSystemConnection.FolderNames(folder));
    }

    // Checks that every expected file is there and not empty, then swaps the staging folder in as the art folder.
    private static ActionResult PutInPlace(ActionResult extracted, string staging, string artFolder)
    {
        IReadOnlyList<string> missing = ArtRules.MissingFiles(FileSystemConnection.FileSizes(staging));
        if (missing.Count > 0)
        {
            DataFolderConnection.AppendLogLine($"ToolsActions.ExtractArt: {staging} lacks {string.Join(", ", missing)}");
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, string.Format(FilesMissing, string.Join(", ", missing)));
        }
        if (!DataFolderConnection.SwapArtFolder(staging, artFolder, out string? previous))
        {
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, string.Format(SwapFailed, artFolder));
        }
        var source = (ArtSource)extracted.Data![ArtExtractActions.SourceKey]!;
        var files = (IReadOnlyList<string>)extracted.Data[ArtExtractActions.FilesKey]!;
        DataFolderConnection.AppendLogLine($"ToolsActions.ExtractArt: {files.Count} files from the {source.ToString().ToLowerInvariant()} textures are now in {artFolder}");
        return ActionResult.Success(new Dictionary<string, object?> { [ArtKey] = new ArtExtraction(artFolder, source, files, previous) });
    }

    // The expected art files that are absent or empty in the data folder's art\ (the stage re-extracts when any is). Data: {"missing": [names]}.
    public static ActionResult MissingArt()
    {
        IReadOnlyList<string> missing = ArtRules.MissingFiles(FileSystemConnection.FileSizes(DataFolderConnection.ArtFolder));
        return ActionResult.Success(new Dictionary<string, object?> { [MissingKey] = missing });
    }

    // sdk-status (Phase 9a: only Android platform-tools): adb found or not, with where, its version line and how it was found. It reports, it never
    // fails for a missing tool, and runs only "adb version" (which never starts the adb server). Data: {"sdks": [SdkTool]}.
    public static ActionResult SdkStatus(SdkStatusArguments arguments) =>
        ActionResult.Success(new Dictionary<string, object?> { [SdksKey] = SdkActions.Find(arguments) });

    // App only (Tools, "Set up"): opens Google's platform-tools page in the default browser; nothing is downloaded or installed. Data: {} on success.
    public static ActionResult OpenPlatformToolsPage()
    {
        return OpenSetUpPage("android-platform-tools");
    }

    public static ActionResult OpenSetUpPage(string id) =>
        ExplorerConnection.OpenSdkPage(id) ? ActionResult.Success(new Dictionary<string, object?>())
            : ActionResult.Failure(ErrorCode.Internal, "The vendor page could not be opened.");

    public static LauncherSettings ExtractChoices() => DataFolderConnection.ReadSettings();

    public static ActionResult RememberExtractChoice(string? folder, IReadOnlyList<AssetKind> kinds)
    {
        var settings = DataFolderConnection.ReadSettings() with { ExtractFolder = folder, ExtractKinds = kinds };
        return DataFolderConnection.WriteSettings(settings) ? ActionResult.Success(new Dictionary<string, object?>())
            : ActionResult.Failure(ErrorCode.ExtractWriteFailed, "The extraction choices could not be saved.");
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs (extract-art, sdk-status), at start when art is missing by launcher/App/App.axaml.cs, and by the Tools screen)
}
