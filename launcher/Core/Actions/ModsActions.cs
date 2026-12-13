// FILE: launcher/Core/Actions/ModsActions.cs
// WHAT: The mod store commands (Phase 6, BUILD_PROMPT 5.4, 7.2; CLI mod-validate, mod-install, mod-uninstall): validate reads a mod ZIP and reports every problem without writing; install (under mods/operation.lock) extracts the listed files into mods/<id>/<version>.writing/ with their hashes checked, decides first, unchanged, upgrade, replace or refusal, moves the version into place and creates the empty deployed.json at the first install (since build 3 a checked repository download takes the same path through InstallDownloaded, with the repository rules and its source recorded); uninstall (under the save guards and the mods lock) removes mods/<id>/ and the id from every live profile. None of them touches the game folder (store-only operations never finish a game write, critique L2).
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ModArchiveArguments.cs, launcher/Core/Shapes/ModIdentityArguments.cs, launcher/Core/Shapes/ModInstallArguments.cs, launcher/Core/Shapes/ModInstallOutcome.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ModSource.cs, launcher/Core/Shapes/ModSourceKind.cs, launcher/Core/Shapes/ModStoreFile.cs, launcher/Core/Shapes/ModStoreRecord.cs, launcher/Core/Shapes/ModValidation.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Rules/ModArchiveRules.cs, launcher/Core/Rules/ModManifestRules.cs, launcher/Core/Rules/ModPathRules.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/ModStoreRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ModBackupConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Connections/ModStoreConnection.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/ZipArchiveConnection.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ModEntry.cs
// EDIT HERE: the result keys, progress steps and sentences are the constants in SETUP; the ZIP and store decisions are launcher/Core/Rules/ModArchiveRules.cs and ModStoreRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ModsActions
{
    public const string ValidKey = "valid";
    public const string ManifestKey = "manifest";
    public const string FilesKey = "files";
    public const string ProblemsKey = "problems";
    public const string ModKey = "mod";
    public const string ChangedKey = "changed";
    public const string RemovedKey = "removed";
    public const string ProfilesChangedKey = "profilesChanged";
    public const string ReadingStep = "reading-zip";
    public const string ExtractingStep = "extracting";
    private const string NoZipMessage = "Give the mod ZIP to read: {\"zip\": \"<path>\"}.";
    private const string NotFoundMessage = "There is no file {0}.";
    private const string UnreadableMessage = "{0} cannot be read as a ZIP: {1}. Nothing was installed.";
    private const string NoManifestMessage = "{0}: {1}. Nothing was installed.";
    private const string EntryMessage = "{0} in {1} could not be read: {2}. Nothing was installed.";
    private const string CancelledMessage = "The install was stopped. Nothing was installed.";
    private const string DiskFullMessage = "The disk of the launcher's data folder is full. Nothing was installed.";
    private const string StoreMessage = "The mod could not be stored in {0}. Nothing was installed.";
    private const string NoIdMessage = "Give the id of the mod to remove: {\"id\": \"<id>\"}.";
    private const string NotInstalledMessage = "{0} is not installed. Nothing was changed.";
    private const string RemoveMessage = "{0} could not be removed from {1} (a file in it may be in use). Nothing was changed.";

    // What reading a ZIP gave: the manifest and its exact bytes (null on any problem), the entries and every problem found, in order.
    private sealed record ModArchive(string Name, ModManifest? Manifest, byte[]? ManifestBytes, IReadOnlyList<ArchiveEntry> Entries, IReadOnlyList<ModProblem> Problems);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // mod-validate: {"valid", "manifest", "files": [{path, size, sha256 (the packer's, may be null)}], "problems"}; problems are ok:true, valid:false.
    // Refusals: INVALID_ARGUMENT (no zip), NOT_FOUND.
    public static ActionResult Validate(ModArchiveArguments arguments)
    {
        (string? zip, ActionResult? refused) = ZipOf(arguments.Zip);
        if (zip is null)
        {
            return refused!;
        }
        ModArchive read = Read(zip);
        IReadOnlyList<Dictionary<string, object?>> files = read.Manifest?.Files.Select(file => new Dictionary<string, object?>
        {
            ["path"] = file.Path, ["size"] = read.Entries.FirstOrDefault(entry => entry.Name == file.Path)?.Length, ["sha256"] = file.Sha256,
        }).ToList() ?? [];
        DataFolderConnection.AppendLogLine($"ModsActions.Validate: {read.Name}: {(read.Problems.Count == 0 ? "valid" : $"{read.Problems.Count} problems")}");
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [ValidKey] = read.Problems.Count == 0, [ManifestKey] = read.Manifest, [FilesKey] = files, [ProblemsKey] = read.Problems,
        });
    }

    private static (string? Zip, ActionResult? Refused) ZipOf(string? given)
    {
        string? zip = string.IsNullOrWhiteSpace(given) ? null : ZipArchiveConnection.FullPathOf(given);
        if (zip is null)
        {
            return (null, ActionResult.Failure(ErrorCode.InvalidArgument, NoZipMessage));
        }
        return ZipArchiveConnection.IsFile(zip) ? (zip, null) : (null, ActionResult.Failure(ErrorCode.NotFound, string.Format(NotFoundMessage, zip)));
    }

    // The ZIP's entries, its eeh-mod.json at the top, the manifest's own checks, then the layout; the first problem stops the reading. displayName
    // names the ZIP in the sentences (its file name when null).
    private static ModArchive Read(string zip, string? displayName = null)
    {
        string name = displayName ?? ZipArchiveConnection.FileNameOf(zip);
        (IReadOnlyList<ArchiveEntry>? entries, string? problem) = ZipArchiveConnection.ListEntries(zip);
        string? sentence = entries is null ? string.Format(UnreadableMessage, name, problem) : ModArchiveRules.EntriesProblem(name, entries);
        if (entries is null || sentence is not null)
        {
            return new ModArchive(name, null, null, entries ?? [], [ModManifestRules.Invalid(sentence!)]);
        }
        (byte[]? bytes, string? readProblem) = ZipArchiveConnection.ReadEntryBytes(zip, ModRules.ManifestName, ModManifestRules.MaximumBytes,
            ZipArchiveConnection.NoEntryProblem(ModRules.ManifestName), $"{ModRules.ManifestName} is larger than {ModManifestRules.MaximumBytes} bytes");
        if (bytes is null)
        {
            return new ModArchive(name, null, null, entries, [ModManifestRules.Invalid(string.Format(NoManifestMessage, name, readProblem))]);
        }
        ModValidation validation = ModManifestRules.Check(bytes);
        string? layout = validation.Manifest is null ? null : ModArchiveRules.LayoutProblem(name, entries, validation.Manifest);
        IReadOnlyList<ModProblem> problems = layout is null ? validation.Problems : [.. validation.Problems, ModManifestRules.Invalid(layout)];
        return new ModArchive(name, problems.Count == 0 ? validation.Manifest : null, bytes, entries, problems);
    }

    // mod-install: {"mod": ModEntry, "changed"}. Refusals: INVALID_ARGUMENT, NOT_FOUND, MOD_INVALID, MOD_UNSUPPORTED (the first problem of the ZIP),
    // OPERATION_IN_PROGRESS (mods/operation.lock), MOD_VERSION_EXISTS, DISK_FULL, CANCELLED. Never touches the game folder.
    public static ActionResult Install(ModInstallArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation = default)
    {
        (string? zip, ActionResult? refused) = ZipOf(arguments.Zip);
        if (zip is null)
        {
            return refused!;
        }
        progress?.Report(new ProgressLine(ReadingStep, 0, 1));
        return Begin(zip, Read(zip), null, arguments.Replace, progress, cancellation);
    }

    // repo-install after a checked download (Phase 6 build 3): the same path as a ZIP the user chose, plus the repository rules (a sha256 on every file,
    // the id and version the index listed), and the repository recorded as the source in store.json. The mods lock is taken here, after the download
    // finished (critique M7). source.FileName names the ZIP in every sentence (the download file's own name is a stamp).
    internal static ActionResult InstallDownloaded(string zip, ModSource source, string expectedId, string expectedVersion, bool replace, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        progress?.Report(new ProgressLine(ReadingStep, 0, 1));
        ModArchive read = Read(zip, source.FileName);
        IReadOnlyList<ModProblem> extra = read.Manifest is null ? [] : ModManifestRules.RepositoryProblems(read.Manifest, expectedId, expectedVersion);
        return Begin(zip, read with { Problems = [.. read.Problems, .. extra] }, source, replace, progress, cancellation);
    }

    // The first problem refuses; otherwise the store write under mods/operation.lock.
    private static ActionResult Begin(string zip, ModArchive read, ModSource? source, bool replace, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        if (read.Problems.Count > 0)
        {
            return ActionResult.Failure(read.Problems[0].Code, read.Problems[0].Message);
        }
        progress?.Report(new ProgressLine(ReadingStep, 1, 1));
        using IDisposable? held = ModRecordConnection.LockOperation();
        return held is null ? ModStoreActions.BusyFailure() : Store(zip, read, source, replace, progress, cancellation);
    }

    // Under the mods lock: the version extracted and checked, the outcome decided, the version moved into place, the empty record at the first install.
    private static ActionResult Store(string zip, ModArchive read, ModSource? source, bool replace, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        ModManifest manifest = read.Manifest!;
        IReadOnlyDictionary<string, string> versions = ModStoreActions.CurrentVersions();
        ModStoreRecord? current = versions.TryGetValue(manifest.Id, out string? version) ? ModStoreConnection.ReadStoreRecord(manifest.Id, version) : null;
        string? writing = ModStoreConnection.BeginVersion(manifest.Id, manifest.Version);
        if (writing is null)
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(StoreMessage, ModStoreConnection.Folder));
        }
        (IReadOnlyList<ModStoreFile>? files, ActionResult? failure) = Extract(zip, read, writing, progress, cancellation);
        ModInstallOutcome outcome = files is null ? ModInstallOutcome.Unchanged : ModStoreRules.OutcomeOf(current, manifest, files, replace);
        ModProblem? problem = files is null ? null : ModStoreRules.OutcomeProblem(outcome, current, manifest);
        if (files is null || problem is not null || outcome == ModInstallOutcome.Unchanged)
        {
            ModStoreConnection.AbandonVersion(writing);
            if (files is null || problem is not null)
            {
                return failure ?? ActionResult.Failure(problem!.Code, problem.Message);
            }
        }
        else if (!Kept(manifest, read, files, source ?? new ModSource(ModSourceKind.Zip, read.Name, FileSystemConnection.Sha256OfFile(zip) ?? ""), writing))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(StoreMessage, ModStoreConnection.Folder));
        }
        EnsureRecord(versions.Count > 0);
        ModStoreConnection.SweepLeftovers(ModStoreActions.CurrentVersions());
        DataFolderConnection.AppendLogLine($"ModsActions.Install: {manifest.Id} {manifest.Version} from {read.Name}: {outcome}");
        return ActionResult.Success(new Dictionary<string, object?> { [ModKey] = EntryOf(manifest.Id), [ChangedKey] = outcome != ModInstallOutcome.Unchanged });
    }

    // Every listed file streamed into the version being written (CRC and size checked), then the packer's hashes compared with what was extracted.
    private static (IReadOnlyList<ModStoreFile>? Files, ActionResult? Failure) Extract(string zip, ModArchive read, string writing, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        var files = new List<ModStoreFile>();
        IReadOnlyList<string> paths = read.Manifest!.Files.Select(file => file.Path).ToList();
        for (int index = 0; index < paths.Count; index++)
        {
            progress?.Report(new ProgressLine(ExtractingStep, index, paths.Count));
            string destination = ModStoreConnection.FilePathIn(writing, paths[index]);
            if (ModPathRules.FullPathProblem(destination) is { } tooLong || !ModStoreConnection.PrepareFile(destination))
            {
                return (null, ActionResult.Failure(ErrorCode.ModInvalid, string.Format(EntryMessage, paths[index], read.Name, ModPathRules.FullPathProblem(destination) ?? "its folder could not be made")));
            }
            TransferOutcome outcome = ZipArchiveConnection.ExtractEntry(zip, paths[index], destination, null, cancellation);
            if (!outcome.Ok)
            {
                return (null, outcome.Cancelled ? ActionResult.Failure(ErrorCode.Cancelled, CancelledMessage)
                    : outcome.DiskFull ? ActionResult.Failure(ErrorCode.DiskFull, DiskFullMessage)
                    : ActionResult.Failure(ErrorCode.ModInvalid, string.Format(EntryMessage, paths[index], read.Name, outcome.Problem)));
            }
            files.Add(new ModStoreFile(paths[index], outcome.Size, outcome.Sha256!));
        }
        progress?.Report(new ProgressLine(ExtractingStep, paths.Count, paths.Count));
        IReadOnlyDictionary<string, string> hashes = files.ToDictionary(file => file.Path, file => file.Sha256, StringComparer.Ordinal);
        string? wrong = ModArchiveRules.HashProblem(read.Name, read.Manifest, hashes);
        return wrong is null ? (files, null) : (null, ActionResult.Failure(ErrorCode.ModInvalid, wrong));
    }

    // eeh-mod.json and store.json (with where the ZIP came from) written into the version, which then moves into place.
    private static bool Kept(ModManifest manifest, ModArchive read, IReadOnlyList<ModStoreFile> files, ModSource source, string writing)
    {
        ModStoreRecord record = ModStoreRules.RecordOf(manifest, source, files, DateTimeOffset.UtcNow);
        if (ModStoreConnection.WriteVersionFiles(writing, read.ManifestBytes!, record) && ModStoreConnection.FinishVersion(manifest.Id, manifest.Version, writing))
        {
            return true;
        }
        ModStoreConnection.AbandonVersion(writing);
        return false;
    }

    // deployed.json is created empty at the first install (plan B.5), so a record missing later, while the store holds a mod, reads as lost. Never over
    // a record that is there, and never when the store already held a mod or an original is kept (that record was lost).
    private static void EnsureRecord(bool storeHadMods)
    {
        (DeployedRecord? record, bool unreadable) = ModStoreActions.ReadRecord();
        if (record is null && !unreadable && !storeHadMods && ModBackupConnection.BlobHashes().Count == 0)
        {
            ModRecordConnection.WriteRecord(new DeployedRecord(ModRecordRules.Schema, null, null, null, []));
        }
    }

    // The row of an id in the active profile's list (an empty list when there is no active profile).
    private static ModEntry? EntryOf(string id)
    {
        (Profile? profile, _) = ModStoreActions.ProfileOf(null);
        return ModStoreActions.EntryOf(id, profile?.Mods ?? [], ModStoreActions.Installed());
    }

    // mod-uninstall: {"removed": {id, version}, "profilesChanged": [ids]}. Under the save guards (OPERATION_IN_PROGRESS during a launcher-started game,
    // plan B.9) and the mods lock; allowed while its files are deployed (the next Apply or Play puts the originals back). INVALID_ARGUMENT, MOD_NOT_FOUND.
    public static ActionResult Uninstall(ModIdentityArguments arguments, SaveLocation? location = null)
    {
        if (string.IsNullOrWhiteSpace(arguments.Id) || !ModStoreActions.IsStoreId(arguments.Id))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoIdMessage);
        }
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, () => false, null, null);
        return context is null ? failure! : SaveWriteActions.Guarded(context, false, false, "mod-uninstall", _ => Remove(arguments.Id));
    }

    private static ActionResult Remove(string id)
    {
        using IDisposable? held = ModRecordConnection.LockOperation();
        if (held is null)
        {
            return ModStoreActions.BusyFailure();
        }
        if (!ModStoreConnection.FolderNames().Contains(id, StringComparer.Ordinal))
        {
            return ActionResult.Failure(ErrorCode.ModNotFound, string.Format(NotInstalledMessage, id));
        }
        string? version = ModStoreConnection.ReadInstalled(id)?.Version;
        if (!ModStoreConnection.RemoveMod(id))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(RemoveMessage, id, ModStoreConnection.Folder));
        }
        IReadOnlyList<string> changed = WithoutMod(id);
        ModStoreConnection.SweepLeftovers(ModStoreActions.CurrentVersions());
        DataFolderConnection.AppendLogLine($"ModsActions.Uninstall: removed {id} {version}; profiles changed: {string.Join(", ", changed)}");
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [RemovedKey] = new Dictionary<string, object?> { ["id"] = id, ["version"] = version }, [ProfilesChangedKey] = changed,
        });
    }

    // The id taken out of every live profile's mods list (plan B.9, corrected: an uninstalled id is not kept as a "missing" row); the ids rewritten.
    private static IReadOnlyList<string> WithoutMod(string id)
    {
        var changed = new List<string>();
        foreach (Profile profile in ProfileStoreActions.Profiles().Where(profile => profile.Mods.Any(row => row.Id == id)))
        {
            if (ProfileStoreConnection.WriteProfile(profile with { Mods = profile.Mods.Where(row => row.Id != id).ToList() }))
            {
                changed.Add(profile.Id);
            }
        }
        return changed;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Mods screen, by the app)
}
