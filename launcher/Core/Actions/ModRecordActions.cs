// FILE: launcher/Core/Actions/ModRecordActions.cs
// WHAT: mod-record-resolve (Phase 6, BUILD_PROMPT 5.4; critique C2, H7, C1.4; fix stage, review findings 25, 26, 28): what to do with a record that cannot be used as it is. Adopt: a record of another install folder (the game was moved) is bound to this one, only when every owned file here holds the mod's bytes or its original. Set aside: only what cannot be read moves to backups/mods/records/<stamp> (the journal alone; or the originals index, written again from the record; or the record with its journal, and then no new record is written, so the record is lost and Apply refuses a file that still holds a mod's bytes until Rebuild). Rebuild: a lost record is rebuilt from the originals index, deployed.json.previous, the installed mods and the live files, refused while any path or any kept original cannot be told.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Actions/ModPlanActions.cs, launcher/Core/Actions/ModResolveActions.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ModBackupConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedOriginal.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/ModLiveFile.cs, launcher/Core/Shapes/ModOperationKind.cs, launcher/Core/Shapes/ModRecordArguments.cs, launcher/Core/Shapes/ModRecordChoice.cs, launcher/Core/Shapes/ModRun.cs, launcher/Core/Shapes/ProgressLine.cs
// EDIT HERE: the sentences and keys are the constants in SETUP; what one path of a rebuild becomes is launcher/Core/Rules/ModRecordRules.cs RebuiltEntry.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ModRecordActions
{
    public const string ChoiceKey = "choice";
    public const string SetAsideKey = "setAside";
    public const string WarningKey = "warning";
    private const string NoChoiceMessage = "Give the choice: {\"choice\": \"adopt\", \"set-aside\" or \"rebuild\"}.";
    private const string NothingToAdoptMessage = "There is no record of another install folder to adopt. Nothing was changed.";
    private const string AdoptMessage = "The record cannot be adopted for this folder: {0} holds neither the mod's bytes nor its original. Set the record aside instead. Nothing was changed.";
    private const string RebuildNotLostMessage = "The record is not lost, so there is nothing to rebuild. Nothing was changed.";
    private const string RebuildMessage = "The record cannot be rebuilt: {0} holds bytes the launcher cannot tell apart (neither its known original nor an installed mod's, or a mod's over an original that was not kept). Put the original files back with Steam (Verify integrity of game files) and apply again. Nothing was changed.";
    private const string UnmappedMessage = "The record cannot be rebuilt: the kept original {0} names no game path (its index line is lost). Put the original files back with Steam (Verify integrity of game files) and apply again; the kept original stays listed. Nothing was changed.";
    private const string WriteMessage = "The launcher's record of deployed mods could not be written. Nothing was changed.";
    private const string SetAsideRecordWarning = "The record was set aside in {0}. Until it is rebuilt (Rebuild in Mods), Apply and Play refuse any file that still holds a mod's bytes; the originals stay kept.";
    private const string SetAsideJournalWarning = "The unreadable journal was set aside in {0}; the record stays, and the next Apply settles any unfinished file from what the game folder holds.";
    private const string SetAsideIndexWarning = "The unreadable index of kept originals was set aside in {0} and written again from the record.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // mod-record-resolve: {"install", "choice", "deployed"} (+ "setAside", "warning" for set-aside; "deployed" is null once the record itself was set
    // aside). Refusals: INVALID_ARGUMENT, INSTALL_NOT_FOUND, GAME_RUNNING, OPERATION_IN_PROGRESS, MOD_INSTALL_MISMATCH (adopt refused), MOD_RECORD_INVALID
    // (rebuild refused). Set-aside needs no readable record and finishes no crashed operation (an unreadable journal is set aside with it).
    public static ActionResult Resolve(ModRecordArguments arguments, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning = null)
    {
        if (arguments.Choice is not { } choice)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoChoiceMessage);
        }
        return ModResolveActions.Locked(arguments.Path, gameRunning, progress, null, ModOperationKind.Resolve, choice != ModRecordChoice.SetAside, (_, run) => choice switch
        {
            ModRecordChoice.Adopt => Adopt(run),
            ModRecordChoice.SetAside => SetAside(),
            _ => Rebuild(run),
        });
    }

    // Adopt: every owned file read here must hold the mod's bytes or its original; the record then names this folder.
    private static ActionResult Adopt(ModRun run)
    {
        (DeployedRecord? record, bool unreadable) = ModStoreActions.ReadRecord();
        if (record is null || unreadable || record.InstallFolder is null || record.Files.Count == 0)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NothingToAdoptMessage);
        }
        foreach (DeployedFile file in record.Files)
        {
            ModLiveFile live = ModPlanActions.LiveOf(run.Install, file.Path);
            string? hash = live.Present ? live.Sha256 : null;
            bool matches = live.Readable && (HashRules.SameOrBothAbsent(hash, file.Sha256) || HashRules.SameOrBothAbsent(hash, file.Original.Present ? file.Original.Sha256 : null)
                || (hash is null && !file.Original.Present));
            if (!matches)
            {
                return ActionResult.Failure(ErrorCode.ModInstallMismatch, string.Format(AdoptMessage, file.Path));
            }
        }
        return Written(record with { InstallFolder = run.Install }, ModRecordChoice.Adopt);
    }

    // Set aside what cannot be read (review findings 26, 28): a journal alone (the record stays), an index (written again from the record), or the
    // record with its journal; a record that reads is set aside with its journal only when nothing else is wrong (another install's record). No new
    // record is written after the record went: the state is then lost, so rule L and Rebuild apply.
    private static ActionResult SetAside()
    {
        (DeployedRecord? record, bool recordUnreadable) = ModStoreActions.ReadRecord();
        bool journalUnreadable = ModStoreActions.ReadJournal().Unreadable;
        bool indexUnreadable = ModStoreActions.ReadIndex().Unreadable;
        string stamp = DataFolderConnection.UniqueStamp();
        string folder = $"{ModBackupConnection.RecordsRelative}/{stamp}";
        bool keepRecord = record is not null && (journalUnreadable || indexUnreadable);
        if (indexUnreadable && !SetIndexAside(keepRecord ? record : null, stamp))
        {
            return ActionResult.Failure(ErrorCode.Internal, WriteMessage);
        }
        bool journalMoved = !FileSystemConnection.Exists(ModRecordConnection.JournalPath) || (keepRecord && !journalUnreadable)
            || ModBackupConnection.SetAsideRecord(ModRecordConnection.JournalPath, stamp);
        bool recordMoved = keepRecord || !FileSystemConnection.Exists(ModRecordConnection.RecordPath) || ModBackupConnection.SetAsideRecord(ModRecordConnection.RecordPath, stamp);
        if (!journalMoved || !recordMoved)
        {
            return ActionResult.Failure(ErrorCode.Internal, WriteMessage);
        }
        string warning = !keepRecord ? SetAsideRecordWarning : journalUnreadable ? SetAsideJournalWarning : SetAsideIndexWarning;
        DataFolderConnection.AppendLogLine($"ModRecordActions.SetAside: {folder}: record {(keepRecord ? "kept" : "set aside")}, journal {(journalUnreadable ? "set aside" : "as it was")}, index {(indexUnreadable ? "written again" : "as it was")}");
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [ChoiceKey] = ModRecordChoice.SetAside, [ModApplyActions.DeployedKey] = keepRecord ? record : null,
            [SetAsideKey] = folder, [WarningKey] = string.Format(warning, folder),
        });
    }

    // The unreadable index moved aside and written again from the originals the record (or, without one, deployed.json.previous) names.
    private static bool SetIndexAside(DeployedRecord? record, string stamp)
    {
        if (!ModBackupConnection.SetAsideRecord(ModBackupConnection.IndexPath, stamp))
        {
            return false;
        }
        DeployedRecord? source = record ?? ModStoreActions.ReadPreviousRecord();
        return ModBackupConnection.WriteIndex(IndexOf(source?.Files ?? []));
    }

    // Rebuild (only a lost record): each path the index, deployed.json.previous or an installed mod names, read live (ModRecordRules.RebuiltEntry);
    // refused while a path cannot be told or a kept original maps to no path. The index then names every original the new record uses.
    private static ActionResult Rebuild(ModRun run)
    {
        (ModPlanActions.ModState? state, ActionResult? failure) = ModPlanActions.StateOf(run.Install, null);
        if (state is null || !state.RecordLost)
        {
            return failure ?? ActionResult.Failure(ErrorCode.InvalidArgument, RebuildNotLostMessage);
        }
        IReadOnlyList<DeployedFile> previous = ModStoreActions.ReadPreviousRecord()?.Files ?? [];
        Dictionary<string, List<string>> originals = OriginalsOf(state.Index, previous);
        string? unmapped = ModBackupConnection.BlobHashes().FirstOrDefault(hash => !originals.Values.Any(known => known.Contains(hash, StringComparer.OrdinalIgnoreCase)));
        if (unmapped is not null)
        {
            return ActionResult.Failure(ErrorCode.ModRecordInvalid, string.Format(UnmappedMessage, unmapped));
        }
        var files = new List<DeployedFile>();
        IEnumerable<string> all = originals.Keys.Concat(previous.Select(file => file.Path)).Concat(WindowsStorePaths(state.Installed));
        foreach (string path in all.Distinct(ModRules.PathComparer).OrderBy(path => path, ModRules.PathComparer))
        {
            List<DeployedOriginal> known = (originals.GetValueOrDefault(path) ?? []).Select(OriginalOf).ToList();
            bool knownAbsent = previous.Any(file => ModRules.SameSlot(file.Path, path) && !file.Original.Present);
            (DeployedFile? entry, bool understood) = ModRecordRules.RebuiltEntry(path, ModPlanActions.LiveOf(run.Install, path), known, knownAbsent, state.Installed);
            if (!understood)
            {
                return ActionResult.Failure(ErrorCode.ModRecordInvalid, string.Format(RebuildMessage, path));
            }
            files.AddRange(entry is null ? [] : [entry]);
        }
        var record = new DeployedRecord(ModRecordRules.Schema, run.Install, null, null, files);
        return ModBackupConnection.WriteIndex(Merged(state.Index, IndexOf(files))) ? Written(record, ModRecordChoice.Rebuild) : ActionResult.Failure(ErrorCode.Internal, WriteMessage);
    }

    // game path -> the kept originals known for it: the index lines and deployed.json.previous's originals, each only while its blob is there.
    private static IEnumerable<string> WindowsStorePaths(IReadOnlyList<InstalledMod> installed) =>
        installed.SelectMany(mod => mod.Store.Files.Select(file => file.Path)).Where(path => !AndroidModRules.IsPayload(path));

    private static Dictionary<string, List<string>> OriginalsOf(IReadOnlyDictionary<string, IReadOnlyList<string>> index, IReadOnlyList<DeployedFile> previous)
    {
        IEnumerable<(string Hash, string Path)> lines = index.SelectMany(pair => pair.Value.Select(path => (pair.Key, path)))
            .Concat(previous.Where(file => file.Original is { Present: true, Sha256: not null }).Select(file => (file.Original.Sha256!, file.Path)));
        var originals = new Dictionary<string, List<string>>(ModRules.PathComparer);
        foreach ((string hash, string path) in lines.Where(line => ModBackupConnection.BlobExists(line.Hash)))
        {
            List<string> known = originals.TryGetValue(path, out List<string>? found) ? found : originals[path] = [];
            if (!known.Contains(hash, StringComparer.OrdinalIgnoreCase))
            {
                known.Add(hash.ToUpperInvariant());
            }
        }
        return originals;
    }

    private static DeployedOriginal OriginalOf(string hash) => new(true, hash, ModBackupConnection.BlobSize(hash), ModBackupConnection.BlobRelative(hash));

    // The index lines of the originals some entries name (hash -> their paths).
    private static IReadOnlyDictionary<string, IReadOnlyList<string>> IndexOf(IEnumerable<DeployedFile> files)
    {
        return files.Where(file => file.Original is { Present: true, Sha256: not null })
            .GroupBy(file => file.Original.Sha256!.ToUpperInvariant())
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.Select(file => file.Path).ToList(), StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Merged(IReadOnlyDictionary<string, IReadOnlyList<string>> first, IReadOnlyDictionary<string, IReadOnlyList<string>> second)
    {
        return first.Concat(second).GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.SelectMany(pair => pair.Value).Distinct(ModRules.PathComparer).ToList(), StringComparer.OrdinalIgnoreCase);
    }

    private static ActionResult Written(DeployedRecord record, ModRecordChoice choice)
    {
        if (!ModRecordConnection.WriteRecord(record))
        {
            return ActionResult.Failure(ErrorCode.Internal, WriteMessage);
        }
        DataFolderConnection.AppendLogLine($"ModRecordActions.Resolve: {choice}: {record.Files.Count} files, install {record.InstallFolder}");
        return ActionResult.Success(new Dictionary<string, object?> { [ChoiceKey] = choice, [ModApplyActions.DeployedKey] = record });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Mods screen, by the app)
}
