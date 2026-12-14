// FILE: launcher/Core/Rules/ExtractOutputRules.cs
// WHAT: Whether a folder may receive an extraction (BUILD_PROMPT 5.6): refused when it is not a full path, is a drive root, is the game folder or lies in it or holds it (as written and with junctions and links resolved), or lies in the launcher's data folder or the launcher's own folder. Pure decisions over full paths the action passes in.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/ArtRules.cs
// EDIT HERE: the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Rules;

public static class ExtractOutputRules
{
    private const string NotFull = "The output folder must be a full path, such as D:\\Game assets.";
    private const string DriveRoot = "Choose a folder for the output, not the top of a drive.";
    private const string InGame = "The output folder must be outside the game folder and must not contain it: extraction never writes into the game.";
    private const string InDataFolder = "The output folder must be outside the launcher's own data folder.";
    private const string InProgramFolder = "The output folder must be outside the launcher's program folder.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // written/final: the output folder as given (made full) and as Windows resolves it; install/installFinal likewise; the data and program folders as full paths.
    public static string? Problem(string written, string final, string install, string installFinal, string dataFolder, string programFolder)
    {
        if (!IsFull(written))
        {
            return NotFull;
        }
        if (IsDriveRoot(written) || IsDriveRoot(final))
        {
            return DriveRoot;
        }
        if (ArtRules.Overlaps(written, install) || ArtRules.Overlaps(final, installFinal) || ArtRules.Overlaps(final, install))
        {
            return InGame;
        }
        if (ArtRules.IsInsideFolder(written, dataFolder) || ArtRules.IsInsideFolder(final, dataFolder))
        {
            return InDataFolder;
        }
        return ArtRules.IsInsideFolder(written, programFolder) || ArtRules.IsInsideFolder(final, programFolder) ? InProgramFolder : null;
    }

    // "C:\..." or a UNC path "\\server\share\...".
    public static bool IsFull(string path) =>
        (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/') || path.StartsWith(@"\\", StringComparison.Ordinal);

    // "C:", "C:\" or "\\server\share" (with or without a trailing separator).
    public static bool IsDriveRoot(string path)
    {
        string trimmed = path.Replace('/', '\\').TrimEnd('\\');
        if (trimmed.Length == 2 && trimmed[1] == ':')
        {
            return true;
        }
        return trimmed.StartsWith(@"\\", StringComparison.Ordinal) && trimmed[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries).Length <= 2;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
