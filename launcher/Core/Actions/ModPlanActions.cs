// FILE: launcher/Core/Actions/ModPlanActions.cs
// WHAT: Gathers what the reconcile plan needs (Phase 6, BUILD_PROMPT 5.4, critique C1): the mods record (unreadable: MOD_RECORD_INVALID, never pruned over), the originals index (lines whose blob is gone ignored), the installed mods, whether the record was lost, the install-folder check, the desired files of a profile, the live readings of every path (hashed for Apply and Play, size and time first for mod-list, critique L3), the plan itself, the checks before any write (full path length, free space on both drives) and the remembered readings mod-list uses. Every file is read through the checked readers of launcher/Core/Actions/ModStoreActions.cs; recovery is launcher/Core/Actions/ModRecoveryActions.cs.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ModBackupConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/ModOrderRules.cs, launcher/Core/Rules/ModPathRules.cs, launcher/Core/Rules/ModPlanRules.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/ModDesiredFile.cs, launcher/Core/Shapes/ModJournal.cs, launcher/Core/Shapes/ModLiveFile.cs, launcher/Core/Shapes/ModLiveReading.cs, launcher/Core/Shapes/ModPlan.cs, launcher/Core/Shapes/ModPlanAction.cs, launcher/Core/Shapes/ModPlanInput.cs, launcher/Core/Shapes/ModPlanStep.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProgressLine.cs
// EDIT HERE: the sentences and the progress step are the constants in SETUP; the plan's decisions are launcher/Core/Rules/ModPlanRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class ModPlanActions
{
    public const string CheckingStep = "checking-mods";
    private const string RecordMessage = "The launcher's record of deployed mods ({0}) cannot be read. Nothing was changed. In Mods, set it aside, then rebuild it (the old file stays in backups/mods/records).";
    private const string JournalMessage = "The journal of an unfinished mod operation ({0}) cannot be read. Nothing was changed. In Mods, set it aside: only the journal moves to backups/mods/records, the record stays.";
    private const string IndexMessage = "The index of kept originals (backups/mods/originals/index.json) cannot be read. Nothing was changed. In Mods, set it aside: it moves to backups/mods/records and is written again from the record.";
    private const string SpaceMessage = "There is not enough free space for the mods: {0} needs {1} more bytes. Nothing was changed.";

    // What one reconcile starts from: the install as detected and resolved, the record (null: absent), whether it was lost (absent while the store, the originals folder or
    // the originals index has something), the installed mods, the originals index, the profile (null for a revert of every mod) and the mismatch problem.
    internal sealed record ModState(string Install, string InstallFinal, DeployedRecord? Record, bool RecordLost, IReadOnlyList<InstalledMod> Installed,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Index, Profile? Profile, ModProblem? Mismatch);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The state, or MOD_RECORD_INVALID when deployed.json, operation.json or the originals index is there but does not read.
    internal static (ModState? State, ActionResult? Failure) StateOf(string install, Profile? profile)
    {
        (DeployedRecord? record, bool unreadable) = ModStoreActions.ReadRecord();
        (ModJournal? _, bool journalUnreadable) = ModStoreActions.ReadJournal();
        (IReadOnlyDictionary<string, IReadOnlyList<string>>? index, bool indexUnreadable) = ModStoreActions.ReadIndex();
        IReadOnlyList<InstalledMod> installed = ModStoreActions.Installed();
        // An entry on a path its installed owner's kind may not change is as unusable as one that does not parse (review finding 29).
        string? kind = record is null ? null : ModRecordRules.OwnerKindProblem(record, installed);
        string? sentence = unreadable || kind is not null ? Format(RecordMessage, ModRecordConnection.RecordPath)
            : journalUnreadable ? Format(JournalMessage, ModRecordConnection.JournalPath) : indexUnreadable ? IndexMessage : null;
        if (sentence is not null)
        {
            DataFolderConnection.AppendLogLine($"ModPlanActions.StateOf: refused: {kind ?? sentence}");
            return (null, ActionResult.Failure(ErrorCode.ModRecordInvalid, sentence));
        }
        string final = FileSystemConnection.FinalPath(install);
        string recordFinal = record?.InstallFolder is { } folder ? FileSystemConnection.FinalPath(folder) : final;
        // Only index lines whose blob is still there count (a crash between a blob's deletion and its line's removal leaves a line behind).
        IReadOnlyDictionary<string, IReadOnlyList<string>> kept = index!.Where(pair => ModBackupConnection.BlobExists(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        bool lost = Lost(record, installed, kept);
        return (new ModState(install, final, record, lost, installed, kept, profile, ModRecordRules.MismatchProblem(record, recordFinal, final)), null);
    }

    // Whether the record is lost (rule L then guards every path): none while the store has a mod, the index a line or the originals folder a blob
    // (set aside, deleted); or one that owns nothing while the index still names kept originals (review finding 26: an empty record never lets an
    // Apply take a mod's bytes for an original).
    private static bool Lost(DeployedRecord? record, IReadOnlyList<InstalledMod> installed, IReadOnlyDictionary<string, IReadOnlyList<string>> kept)
    {
        return record is null ? installed.Count > 0 || kept.Count > 0 || ModBackupConnection.BlobHashes().Count > 0 : record.Files.Count == 0 && kept.Count > 0;
    }

    // The desired files of the profile's enabled mods (none for a revert of every mod or without a profile).
    internal static IReadOnlyList<ModDesiredFile> DesiredOf(ModState state, bool revertAll)
    {
        if (revertAll || state.Profile is null)
        {
            return [];
        }
        IReadOnlyList<string> known = state.Record?.Files.Select(file => file.Path).ToList() ?? [];
        return ModPlanRules.DesiredOf(ModOrderRules.EnabledOf(state.Profile.Mods, state.Installed), known);
    }

    // MOD_BLOCKED for a stored list that breaks a rule (reached without mod-set); null for a revert or a valid list.
    internal static ModProblem? BlockedOf(ModState state, bool revertAll)
    {
        return revertAll || state.Profile is null ? null : ModOrderRules.BlockedProblem(state.Profile.Mods, state.Installed, ModRules.RestorationVersion(), ModPlatform.Windows);
    }

    // The plan over every path of the desired files and the record (with a lost record also every path the store and the index name), each path read
    // with read (reported as checking-mods n of total).
    internal static ModPlan PlanOf(ModState state, bool revertAll, Func<string, ModLiveFile> read, IProgress<ProgressLine>? progress)
    {
        IReadOnlyList<ModDesiredFile> desired = DesiredOf(state, revertAll);
        IEnumerable<string> lost = state.RecordLost
            ? state.Installed.SelectMany(mod => mod.Manifest.Files.Select(file => file.Path)).Where(path => !AndroidModRules.IsPayload(path))
                .Concat(state.Index.Values.SelectMany(paths => paths)) : [];
        List<string> paths = (state.Record?.Files.Select(file => file.Path) ?? []).Concat(desired.Select(file => file.Path)).Concat(lost)
            .Distinct(ModRules.PathComparer).ToList();
        var live = new Dictionary<string, ModLiveFile>(ModRules.PathComparer);
        for (int index = 0; index < paths.Count; index++)
        {
            progress?.Report(new ProgressLine(CheckingStep, index, paths.Count));
            live[paths[index]] = read(paths[index]);
        }
        progress?.Report(new ProgressLine(CheckingStep, paths.Count, paths.Count));
        return ModPlanRules.Plan(new ModPlanInput(desired, state.Record, state.RecordLost, live, state.Installed, state.Index, revertAll));
    }

    // One hashed reading of a game path (Apply, Play, resolve).
    internal static ModLiveFile LiveOf(string install, string path)
    {
        (bool present, string? sha256, long? size, bool readable, bool link) = ModGameFileConnection.Read(install, path);
        return new ModLiveFile(present, sha256, size, readable, link);
    }

    // mod-list's reading (critique L3): a remembered reading whose size and time still match is used without hashing; otherwise the file is hashed.
    internal static Func<string, ModLiveFile> CheapReader(string install)
    {
        Dictionary<string, ModLiveReading> remembered = ModRecordConnection.ReadReadings().GroupBy(reading => reading.Path, ModRules.PathComparer)
            .ToDictionary(group => group.Key, group => group.First(), ModRules.PathComparer);
        return path =>
        {
            (long Size, DateTimeOffset WrittenUtc)? stamp = ModGameFileConnection.Stamp(install, path);
            bool same = stamp is { } now && remembered.TryGetValue(path, out ModLiveReading? known) && known.Size == now.Size && known.WrittenUtc == now.WrittenUtc;
            return same && !FileSystemConnection.IsLink(ModGameFileConnection.FullPathOf(install, path)) ? new ModLiveFile(true, remembered[path].Sha256, stamp!.Value.Size) : LiveOf(install, path);
        };
    }

    // Remembers size, time and hash of every deployed file after an Apply or a Play (only a hint for mod-list); a path the plan found damaged is left
    // out, since its live bytes are not the recorded ones.
    internal static void RememberReadings(string install, DeployedRecord record, ModPlan plan)
    {
        var readings = new List<ModLiveReading>();
        HashSet<string> damaged = plan.Steps.Where(step => step.Action == ModPlanAction.Damaged).Select(step => step.Path).ToHashSet(ModRules.PathComparer);
        foreach (DeployedFile file in record.Files.Where(file => file.State == DeployedState.Deployed && file.Sha256 is not null && !damaged.Contains(file.Path)))
        {
            if (ModGameFileConnection.Stamp(install, file.Path) is { } stamp)
            {
                readings.Add(new ModLiveReading(file.Path, stamp.Size, stamp.WrittenUtc, file.Sha256!));
            }
        }
        ModRecordConnection.WriteReadings(readings);
    }

    // The checks before the first write: every game path a step writes (and every set-aside copy) under 260 characters (MOD_BLOCKED), then the free
    // space on the data folder's drive and the game's drive (DISK_FULL). Null when the plan may run.
    internal static ActionResult? PreflightOf(ModState state, ModPlan plan)
    {
        IEnumerable<ModPlanStep> running = plan.Steps.Where(step => step.Action is not (ModPlanAction.Damaged or ModPlanAction.Blocked));
        string? tooLong = running.Select(step => ModPathRules.FullPathProblem(ModGameFileConnection.FullPathOf(state.Install, step.Path))
            ?? (step.Displace is null ? null : ModPathRules.FullPathProblem(ModBackupConnection.DisplacedPathOf(DataFolderConnection.UniqueStamp(), step.Path))))
            .FirstOrDefault(problem => problem is not null);
        if (tooLong is not null)
        {
            return ActionResult.Failure(ErrorCode.ModBlocked, $"The mods cannot be applied: {tooLong} Nothing was changed.");
        }
        (long data, long game) = ModRecordRules.SpaceOf(plan);
        if (ModBackupConnection.FreeBytes() is long dataFree && dataFree < data)
        {
            return ActionResult.Failure(ErrorCode.DiskFull, Format(SpaceMessage, DataFolderConnection.Root, data - dataFree));
        }
        return ModGameFileConnection.FreeBytes(state.Install) is long gameFree && gameFree < game
            ? ActionResult.Failure(ErrorCode.DiskFull, Format(SpaceMessage, state.Install, game - gameFree)) : null;
    }

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Actions/ModListActions.cs and launcher/Core/Actions/ModResolveActions.cs)
}
