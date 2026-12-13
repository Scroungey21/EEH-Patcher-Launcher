// FILE: launcher/Core/Actions/InstallActions.cs
// WHAT: The Install action group (BUILD_PROMPT 5.2, 7.1): detect finds the game folder and reads its engine line, check-files hashes the baseline's files against the install (Phase 6: a file deployed.json records is expected only with its recorded bytes, deployed files outside the baseline are hashed too, and every deployed file is listed), Remember stores the folder the user picked, and OpenSteamVerify asks Steam to verify the game files. Never writes in the game folder.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstallSource.cs, launcher/Core/Shapes/BaselineEntry.cs, launcher/Core/Shapes/FileDifference.cs, launcher/Core/Shapes/FileCheckResult.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Rules/InstallRules.cs, launcher/Core/Rules/FileCheckRules.cs, launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/RestorationFolderConnection.cs, launcher/Core/Connections/SteamConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ExplorerConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/FileDifferenceKind.cs, launcher/Core/Shapes/ModFileCheck.cs
// EDIT HERE: the result keys and the user-facing sentences are the constants in SETUP; the search order itself is InstallRules.Candidates.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class InstallActions
{
    public const string InstallKey = "install";
    public const string FilesKey = "files";
    public const string HashingStep = "hashing";
    private const string NotFoundAnywhere = "No install was found in the last used folder or the Steam libraries. Choose the game folder.";
    private const string NotFoundInFolder = "There is no epic.exe and epic_Data folder in {0}.";
    private const string NoBaseline = "There is no restoration baseline next to this install, so changes since the restoration started cannot be checked.";
    private const string CheckStopped = "Check files was stopped before it finished; nothing was changed.";


    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // With a path only that folder is looked at (no settings, no registry). Without one: the last used folder, then the Steam libraries. Cheap: no hashing.
    public static ActionResult Detect(string? path)
    {
        string? argument = path is null ? null : GameFolderConnection.FullFolder(path);
        if (path is not null && (string.IsNullOrWhiteSpace(path) || argument is null))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, $"Not a usable folder path: \"{path}\".");
        }
        string? lastUsed = argument is null ? DataFolderConnection.ReadSettings().GameFolder : null;
        IReadOnlyList<string> steamFolders = argument is null ? SteamFolders() : [];
        foreach ((string folder, InstallSource source) in InstallRules.Candidates(argument, lastUsed, steamFolders))
        {
            string? full = GameFolderConnection.FullFolder(folder);
            if (full is not null && GameFolderConnection.IsInstall(full))
            {
                Install install = Describe(full, source);
                DataFolderConnection.AppendLogLine($"InstallActions.Detect: found {full} ({source}), engine {install.EngineVersion ?? "unknown"}, {install.ExecutableBits?.ToString() ?? "unknown"}-bit");
                return ActionResult.Success(new Dictionary<string, object?> { [InstallKey] = install });
            }
        }
        string message = argument is null ? NotFoundAnywhere : string.Format(NotFoundInFolder, argument);
        DataFolderConnection.AppendLogLine($"InstallActions.Detect: {message}");
        return ActionResult.Failure(ErrorCode.InstallNotFound, message);
    }

    // Every folder Steam could hold the game in: the appmanifest's installdir in each library first, then every steamapps\common folder. The Steam
    // folder itself is always a library (the old libraryfolders.vdf format lists only the extra ones).
    private static IReadOnlyList<string> SteamFolders()
    {
        string? steam = SteamConnection.SteamFolder();
        if (steam is null)
        {
            return [];
        }
        string? libraryFolders = SteamConnection.ReadLibraryFolders(steam);
        IReadOnlyList<string> libraries = [steam, .. libraryFolders is null ? [] : InstallRules.SteamLibraryPaths(libraryFolders)];
        var folders = new List<string>();
        foreach (string library in libraries)
        {
            string? manifest = SteamConnection.ReadAppManifest(library);
            string? installDirectory = manifest is null ? null : InstallRules.SteamInstallDirectory(manifest);
            if (installDirectory is not null)
            {
                folders.Add(SteamConnection.CommonFolder(library, installDirectory));
            }
            folders.AddRange(SteamConnection.CommonFolders(library));
        }
        return folders;
    }

    private static Install Describe(string folder, InstallSource source)
    {
        return new Install(
            folder,
            source,
            InstallRules.EngineVersion(GameFolderConnection.ReadDataHeader(folder)),
            InstallRules.ExecutableBits(GameFolderConnection.ReadExecutableStart(folder)),
            GameFolderConnection.RestorationFolder(folder));
    }

    // App only (no CLI command): checks the folder the user picked, then stores it as the last used folder in settings.json (the data folder, never the game folder).
    public static ActionResult Remember(string path)
    {
        ActionResult detected = Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallKey]!;
        // Read first, so the other settings (Phase 3: backupsToKeep) are kept when the game folder changes.
        return DataFolderConnection.WriteSettings(DataFolderConnection.ReadSettings() with { GameFolder = install.Folder })
            ? detected
            : ActionResult.Failure(ErrorCode.Internal, "The game folder could not be saved in the launcher's settings.json.");
    }

    // App only: hands Steam's own "Verify integrity" (steam://validate/410490) to the shell. The Game files screen offers it only for an install found in a
    // Steam library, because Steam cannot check a copy it does not manage. NOT_FOUND when the shell could not take the address.
    public static ActionResult OpenSteamVerify()
    {
        return ExplorerConnection.OpenSteamVerify()
            ? ActionResult.Success(new Dictionary<string, object?>())
            : ActionResult.Failure(ErrorCode.NotFound, "Steam could not be asked to verify the game files.");
    }

    // Hashes every file of the newest baseline manifest in manifest order, reporting ("hashing", n, total) before each file and once more at the end.
    // A cancelled token stops it between two files with CANCELLED. Synchronous: screens run it inside Task.Run.
    public static ActionResult CheckFiles(string? path, IProgress<ProgressLine>? progress, CancellationToken cancellation = default)
    {
        ActionResult detected = Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallKey]!;
        (string? baseline, IReadOnlyList<BaselineEntry>? entries, ActionResult? problem) = LoadBaseline(install);
        if (problem is not null)
        {
            return problem;
        }
        var clock = Stopwatch.StartNew();
        (IReadOnlyList<DeployedFile> deployed, Dictionary<string, string?> deployedHashes, int total) = DeployedOf(entries!);
        IReadOnlyList<FileDifference>? differences = Compare(install.Folder, entries!, deployedHashes, total, progress, cancellation);
        IReadOnlyList<ModFileCheck>? mods = differences is null ? null : ModChecks(install.Folder, entries!, deployed, differences, total, progress);
        if (differences is null)
        {
            DataFolderConnection.AppendLogLine($"InstallActions.CheckFiles: stopped by the user after {clock.Elapsed.TotalSeconds:0.0} s");
            return ActionResult.Failure(ErrorCode.Cancelled, CheckStopped);
        }
        FileCheckResult result = FileCheckRules.Summarize(baseline!, entries!.Count, differences, deployedHashes, deployed.Count == 0 ? null : mods);
        DataFolderConnection.AppendLogLine(
            $"InstallActions.CheckFiles: hashed {result.Checked} files of {baseline} in {clock.Elapsed.TotalSeconds:0.0} s: " +
            $"{result.Expected.Count} expected, {result.Volatile.Count} volatile, {result.Unexpected.Count} unexpected");
        return ActionResult.Success(new Dictionary<string, object?> { [InstallKey] = install, [FilesKey] = result });
    }

    // Phase 6: the deployed files (the record read checked: one path named twice in different case is unusable, review finding 32, so each path is one
    // key), each one's expected hash (null while unfinished), and the progress total: the baseline rows plus the deployed files outside it, counted once.
    private static (IReadOnlyList<DeployedFile> Deployed, Dictionary<string, string?> Hashes, int Total) DeployedOf(IReadOnlyList<BaselineEntry> entries)
    {
        IReadOnlyList<DeployedFile> deployed = ModStoreActions.ReadRecord().Record?.Files ?? [];
        var hashes = deployed.ToDictionary(file => file.Path, file => file.State == DeployedState.Deployed ? file.Sha256 : null, StringComparer.OrdinalIgnoreCase);
        var baseline = new HashSet<string>(entries.Select(entry => entry.Path), StringComparer.OrdinalIgnoreCase);
        return (deployed, hashes, entries.Count + deployed.Count(file => !baseline.Contains(file.Path)));
    }

    // The newest baseline's name and rows, or the failure to return (BASELINE_MISSING or BASELINE_INVALID).
    private static (string? Name, IReadOnlyList<BaselineEntry>? Entries, ActionResult? Problem) LoadBaseline(Install install) => BaselineIn(install.RestorationFolder);

    // The newest baseline of a restoration folder (null: none), as LoadBaseline; the one lookup of check-files and BaselineHashes.
    private static (string? Name, IReadOnlyList<BaselineEntry>? Entries, ActionResult? Problem) BaselineIn(string? restoration)
    {
        string? name = restoration is null ? null : FileCheckRules.NewestBaseline(RestorationFolderConnection.BaselineFolderNames(restoration), DateTime.Now);
        if (restoration is null || name is null || !RestorationFolderConnection.BaselineExists(restoration, name))
        {
            return (null, null, ActionResult.Failure(ErrorCode.BaselineMissing, NoBaseline));
        }
        IReadOnlyList<BaselineEntry?>? entries = RestorationFolderConnection.ReadBaseline(restoration, name);
        string? sentence = entries is null ? $"The baseline manifest of {name} cannot be read as a list of files." : FileCheckRules.BaselineProblem(entries);
        return sentence is null ? (name, entries!.OfType<BaselineEntry>().ToList(), null) : (null, null, ActionResult.Failure(ErrorCode.BaselineInvalid, sentence));
    }

    // The differences in manifest order; null when the token was cancelled before the last file.
    // The progress total also counts the deployed files outside the baseline (hashed after it, Phase 6).
    private static IReadOnlyList<FileDifference>? Compare(string folder, IReadOnlyList<BaselineEntry> entries, IReadOnlyDictionary<string, string?> deployedHashes, int total,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        var differences = new List<FileDifference>();
        for (int index = 0; index < entries.Count; index++)
        {
            if (cancellation.IsCancellationRequested)
            {
                return null;
            }
            progress?.Report(new ProgressLine(HashingStep, index, total));
            BaselineEntry entry = entries[index];
            string? actual = GameFolderConnection.Sha256OfGameFile(folder, entry.Path);
            bool present = actual is not null || GameFolderConnection.GameFileExists(folder, entry.Path);
            long? size = present ? GameFolderConnection.SizeOfGameFile(folder, entry.Path) : null;
            FileDifference? difference = FileCheckRules.Compare(entry, actual, size, present, FileCheckRules.OwnerOf(entry.Path, deployedHashes));
            if (difference is not null)
            {
                differences.Add(difference);
            }
        }
        return differences;
    }

    // Phase 6: every deployed file with its state; a baseline row's hash is taken from the comparison, a file outside the baseline is hashed now.
    private static IReadOnlyList<ModFileCheck> ModChecks(string folder, IReadOnlyList<BaselineEntry> entries, IReadOnlyList<DeployedFile> deployed,
        IReadOnlyList<FileDifference> differences, int total, IProgress<ProgressLine>? progress)
    {
        var checks = new List<ModFileCheck>();
        int done = entries.Count;
        foreach (DeployedFile file in deployed)
        {
            BaselineEntry? row = entries.FirstOrDefault(entry => string.Equals(entry.Path, file.Path, StringComparison.OrdinalIgnoreCase));
            FileDifference? difference = differences.FirstOrDefault(item => string.Equals(item.Path, file.Path, StringComparison.OrdinalIgnoreCase));
            (bool present, string? actual, _, _, _) = row is null ? ModGameFileConnection.Read(folder, file.Path) : (difference?.Kind != FileDifferenceKind.Missing, difference is null ? row.Sha256 : difference.ActualSha256, null, true, false);
            done += row is null ? 1 : 0;
            progress?.Report(new ProgressLine(HashingStep, Math.Min(done, total), total));
            checks.Add(FileCheckRules.ModCheckOf(file.Path, file.Owner, file.State == DeployedState.Deployed ? file.Sha256 : null, actual, present));
        }
        progress?.Report(new ProgressLine(HashingStep, total, total));
        return checks;
    }

    // Phase 6: path -> SHA-256 of the newest baseline next to an install (empty for a plain Steam install or a baseline that does not read).
    internal static IReadOnlyDictionary<string, string> BaselineHashes(string installFolder)
    {
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (BaselineEntry row in BaselineIn(GameFolderConnection.RestorationFolder(installFolder)).Entries ?? [])
        {
            hashes[row.Path] = row.Sha256;
        }
        return hashes;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Game files screen, by the app)
}
