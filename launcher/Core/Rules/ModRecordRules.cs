// FILE: launcher/Core/Rules/ModRecordRules.cs
// WHAT: mods/deployed.json around each plan step (BUILD_PROMPT 5.4, 6.5): the entry written (state "writing") before a game write and the entry after it, what an unfinished write means on the next start, the rollback steps of a failed run, the space a plan needs, the Mods state, the install-folder check, the originals still referenced and the Play refusal; and (fix stage) why a deployed.json, operation.json, originals index or displaced.json that parsed still cannot be used (nulls, schema, paths a mod may not write, duplicate paths, an owner's kind), and one path of the rebuild of a lost record.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ModPlan.cs, launcher/Core/Shapes/ModPlanStep.cs, launcher/Core/Shapes/ModPlanAction.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedOriginal.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/ModLiveFile.cs, launcher/Core/Shapes/ModListState.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ModJournal.cs, launcher/Core/Shapes/DisplacedEntry.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/DeployedOwner.cs, launcher/Core/Shapes/ModFileOperation.cs, launcher/Core/Rules/ModPlanRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ModPathRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/BackupRules.cs
// EDIT HERE: the meaning of an unfinished write is Recover; the order of a rollback is RollbackOf.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModRecordRules
{
    public const int Schema = 1;
    private const string MismatchMessage = "Mods are deployed in {0}, not in {1}. Adopt the record for this folder or set it aside in Mods. Nothing was changed.";
    private static readonly DeployedOriginal Absent = new(false, null, null, null);
    private static readonly Regex HexHash = new("^[0-9A-Fa-f]{64}$");

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The entry once a step is proved (null: the path leaves the record). captured is the original stored for a deploy (null: the path was absent).
    public static DeployedFile? EntryAfter(ModPlanStep step, DeployedOriginal? captured)
    {
        return step.Action switch
        {
            ModPlanAction.Deploy => new DeployedFile(step.Path, step.Owner!, step.Sha256, step.Size, false, captured ?? Absent),
            ModPlanAction.Redeploy => step.Entry! with { Owner = step.Owner!, Sha256 = step.Sha256, Size = step.Size, Kept = false, State = DeployedState.Deployed, PreviousSha256 = null },
            ModPlanAction.Update => step.Entry! with { Owner = step.Owner! },
            ModPlanAction.Restore or ModPlanAction.Delete or ModPlanAction.Drop => null,
            _ => step.Entry,
        };
    }

    // The entry flushed before a step's game write (the record is the crash journal): a deploy or redeploy with its target and the hash live before;
    // a restore or delete keeps the owner's values. Null for steps that write no game file.
    public static DeployedFile? WritingEntryOf(ModPlanStep step, DeployedOriginal? captured)
    {
        return step.Action switch
        {
            ModPlanAction.Deploy or ModPlanAction.Redeploy => EntryAfter(step, captured)! with { State = DeployedState.Writing, PreviousSha256 = step.PreviousSha256 },
            ModPlanAction.Restore or ModPlanAction.Delete => step.Entry! with { State = DeployedState.Writing, PreviousSha256 = step.PreviousSha256 },
            _ => null,
        };
    }

    // An unfinished write found on the next start, from the live file: the expected bytes (the write finished: deployed); the original (a restore
    // finished, or a first deploy never started: the entry goes, null); the bytes before (nothing happened: deployed with those bytes, so the next plan
    // redeploys); anything else stays "writing" and shows as damaged.
    public static DeployedFile? Recover(DeployedFile writing, ModLiveFile live)
    {
        string? hash = live.Present ? live.Sha256 : null;
        if (writing.State != DeployedState.Writing || !live.Readable)
        {
            return writing;
        }
        if (HashRules.SameOrBothAbsent(hash, writing.Sha256))
        {
            return writing with { State = DeployedState.Deployed, PreviousSha256 = null };
        }
        if (HashRules.SameOrBothAbsent(hash, writing.Original.Present ? writing.Original.Sha256 : null))
        {
            return null;
        }
        return HashRules.SameOrBothAbsent(hash, writing.PreviousSha256)
            ? writing with { Sha256 = hash, Size = live.Size, Kept = false, State = DeployedState.Deployed, PreviousSha256 = null }
            : writing;
    }

    // The steps that undo a failed run, newest first: each finished step written back to the bytes its path held before (original, a store version, a
    // set-aside copy, or absent), and its record entry put back to Entry. For a step that wrote no game file (Update, Drop) the bytes before equal
    // the live bytes, so its rollback only puts the entry back.
    public static IReadOnlyList<ModPlanStep> RollbackOf(IReadOnlyList<ModPlanStep> finished)
    {
        return finished.Where(step => step.Action is not (ModPlanAction.Damaged or ModPlanAction.Blocked or ModPlanAction.Rollback)).Reverse()
            .Select(step => new ModPlanStep(step.Path, ModPlanAction.Rollback, step.Entry, step.PreviousOwner, step.PreviousSha256, step.PreviousSize,
                step.PreviousSource, step.Sha256, step.Size, step.Source, step.Owner, false, null, null))
            .ToList();
    }

    // Bytes a plan needs before it starts: in the data folder the originals to capture and the copies to set aside; in the game folder the largest
    // file written (its temporary copy sits next to it).
    public static (long DataBytes, long GameBytes) SpaceOf(ModPlan plan)
    {
        IEnumerable<ModPlanStep> running = plan.Steps.Where(step => step.Action is not (ModPlanAction.Damaged or ModPlanAction.Blocked));
        long data = running.Where(step => step.CaptureOriginal || step.Displace is not null).Sum(step => step.PreviousSize ?? 0);
        long game = running.Where(step => step.Action is ModPlanAction.Deploy or ModPlanAction.Redeploy or ModPlanAction.Restore)
            .Select(step => step.Size ?? 0).DefaultIfEmpty(0).Max();
        return (data, game);
    }

    // The Mods state: damaged files first; stale while the plan has work or a refusal; applied while mods own files; none otherwise.
    public static ModListState StateOf(ModPlan plan, DeployedRecord? record)
    {
        if (plan.Steps.Any(step => step.Action == ModPlanAction.Damaged))
        {
            return ModListState.Damaged;
        }
        if (plan.Refusal is not null || plan.Steps.Count > 0)
        {
            return ModListState.Stale;
        }
        return record is { Files.Count: > 0 } ? ModListState.Applied : ModListState.None;
    }

    // Play's refusal before anything is written: the plan's own refusal, else MOD_DAMAGED while any owned file is damaged.
    public static ModProblem? PlayRefusal(ModPlan plan) => plan.Refusal ?? ModPlanRules.DamagedProblem(plan.Steps);

    // MOD_INSTALL_MISMATCH when the record owns files in another folder (both paths resolved by the caller); a record with no files may move.
    public static ModProblem? MismatchProblem(DeployedRecord? record, string recordFinal, string installFinal)
    {
        if (record is not { InstallFolder: not null, Files.Count: > 0 } || BackupRules.SameFolder(recordFinal, installFinal))
        {
            return null;
        }
        return new ModProblem(ErrorCode.ModInstallMismatch, string.Format(CultureInfo.InvariantCulture, MismatchMessage, record.InstallFolder, installFinal));
    }

    // The record with one entry put in, replaced or taken out (entry null), files sorted by path with case ignored.
    public static DeployedRecord WithEntry(DeployedRecord record, string path, DeployedFile? entry)
    {
        IEnumerable<DeployedFile> others = record.Files.Where(file => !ModRules.SameSlot(file.Path, path));
        IEnumerable<DeployedFile> files = entry is null ? others : others.Append(entry);
        return record with { Files = files.OrderBy(file => file.Path, ModRules.PathComparer).ToList() };
    }

    // The original hashes the record still references; a blob outside this set is deleted only after a checked restore of its path, else listed as stray.
    public static IReadOnlySet<string> ReferencedOriginals(DeployedRecord? record)
    {
        IEnumerable<string> hashes = (record?.Files ?? []).Where(file => file.Original.Present && file.Original.Sha256 is not null).Select(file => file.Original.Sha256!);
        return new HashSet<string>(hashes, StringComparer.OrdinalIgnoreCase);
    }

    // The blobs in the originals store that no entry references (strayOriginals of mod-list).
    public static IReadOnlyList<string> StrayOriginals(IEnumerable<string> blobHashes, DeployedRecord? record)
    {
        IReadOnlySet<string> referenced = ReferencedOriginals(record);
        return blobHashes.Where(hash => !referenced.Contains(hash)).OrderBy(hash => hash, StringComparer.Ordinal).ToList();
    }

    // Why a deployed.json that parsed cannot be used (null when it can; the fix stage's review findings): schema 1, a files list, a game folder when it
    // owns files, and per entry a path a mod may write (syntax and deny list), an owner with id and version, an original, 64-hex hashes, and no two
    // paths that differ only in case. A record that fails is MOD_RECORD_INVALID, exactly like one that does not parse.
    public static string? RecordProblem(DeployedRecord record)
    {
        if (record.Schema != Schema)
        {
            return Format("its schema is {0}, not {1}", record.Schema, Schema);
        }
        if (record.Files is null)
        {
            return "it has no list of files";
        }
        if (record.InstallFolder is null && record.Files.Count > 0)
        {
            return "it owns files but names no game folder";
        }
        return record.Files.Select(EntryProblem).FirstOrDefault(problem => problem is not null) ?? DuplicateProblem(record.Files.Select(file => file.Path));
    }

    private static string? EntryProblem(DeployedFile? file)
    {
        if (file?.Path is null)
        {
            return "an entry has no path";
        }
        if ((ModPathRules.SyntaxProblem(file.Path) ?? ModPathRules.DeniedProblem(file.Path)) is { } path)
        {
            return Format("the path \"{0}\" {1}", file.Path, path);
        }
        if (file.Owner is null || string.IsNullOrEmpty(file.Owner.Id) || string.IsNullOrEmpty(file.Owner.Version))
        {
            return Format("{0} names no owning mod", file.Path);
        }
        if (file.Original is null || (file.Original.Present && !IsHash(file.Original.Sha256)))
        {
            return Format("{0} names no usable original", file.Path);
        }
        bool hashes = (file.Sha256 is null || IsHash(file.Sha256)) && (file.PreviousSha256 is null || IsHash(file.PreviousSha256));
        return hashes ? null : Format("{0} holds a hash that is not 64 hex characters", file.Path);
    }

    // Why operation.json cannot be used: no game folder, or a pending write whose path is not one a mod may write or whose capture is not a hash.
    public static string? JournalProblem(ModJournal journal)
    {
        if (string.IsNullOrEmpty(journal.InstallFolder))
        {
            return "it names no game folder";
        }
        if (journal.Freed?.Any(hash => !IsHash(hash)) == true)
        {
            return "it lists a freed original that is not a hash";
        }
        if (journal.Pending is not { } pending)
        {
            return null;
        }
        if (pending.Path is null || (ModPathRules.SyntaxProblem(pending.Path) ?? ModPathRules.DeniedProblem(pending.Path)) is not null)
        {
            return "its pending write names no path a mod may write";
        }
        return (pending.Captured is null || IsHash(pending.Captured)) && (pending.Restores is null || IsHash(pending.Restores)) ? null : "its pending write names an original that is not a hash";
    }

    // Why backups/mods/originals/index.json cannot be used: a key that is not a SHA-256, or a hash whose paths are missing or not game paths.
    public static string? IndexProblem(IReadOnlyDictionary<string, IReadOnlyList<string>> index)
    {
        foreach ((string hash, IReadOnlyList<string> paths) in index)
        {
            if (!IsHash(hash) || paths is null || paths.Any(path => path is null || ModPathRules.SyntaxProblem(path) is not null))
            {
                return Format("the line of \"{0}\" is not a SHA-256 with game paths", hash);
            }
        }
        return null;
    }

    // Why a displaced.json cannot be used: an entry without a path a mod may write, a hash, a reason or a size, or two paths that differ only in case.
    public static string? DisplacedProblem(IReadOnlyList<DisplacedEntry> entries)
    {
        foreach (DisplacedEntry? entry in entries)
        {
            if (entry?.Path is null || (ModPathRules.SyntaxProblem(entry.Path) ?? ModPathRules.DeniedProblem(entry.Path)) is not null
                || !IsHash(entry.Sha256) || entry.Reason is null || entry.Size < 0)
            {
                return Format("an entry ({0}) is not a set-aside game file", entry?.Path ?? "no path");
            }
        }
        return DuplicateProblem(entries.Select(entry => entry.Path));
    }

    // An entry whose owner is installed but whose kind may not change the path (the kind's allow list); null when every such entry fits.
    public static string? OwnerKindProblem(DeployedRecord record, IReadOnlyList<InstalledMod> installed)
    {
        foreach (DeployedFile file in record.Files)
        {
            InstalledMod? owner = installed.FirstOrDefault(mod => mod.Manifest.Id == file.Owner.Id);
            if (owner is not null && ModPathRules.KindProblem(owner.Manifest.Kind, file.Path) is { } problem)
            {
                return Format("the path \"{0}\" {1}", file.Path, problem);
            }
        }
        return null;
    }

    private static string? DuplicateProblem(IEnumerable<string> paths)
    {
        string? twice = paths.GroupBy(path => path, ModRules.PathComparer).FirstOrDefault(group => group.Count() > 1)?.Key;
        return twice is null ? null : Format("it names {0} twice (paths compare with case ignored)", twice);
    }

    // One path of the rebuild of a lost record, from its live reading, the originals known for it (index lines and deployed.json.previous, each a kept
    // blob) and whether deployed.json.previous recorded it as absent before mods: (null, true) when the path holds its original or nothing a mod owns;
    // (entry, true) when it holds an installed mod's bytes and its original is known (an absent one only for a mod that adds the file, or one the
    // previous record knew absent); (null, false) when it cannot be told (unreadable, two originals, gone while an original is known, a mod's bytes
    // over an unknown original of a replaced file, or bytes that are neither). Review finding 25: a replaced file is never recorded as added.
    public static (DeployedFile? Entry, bool Known) RebuiltEntry(string path, ModLiveFile live, IReadOnlyList<DeployedOriginal> originals, bool knownAbsent,
        IReadOnlyList<InstalledMod> installed)
    {
        string? hash = live.Present ? live.Sha256 : null;
        if (!live.Readable || live.Link || originals.Count > 1)
        {
            return (null, false);
        }
        if (hash is null || originals.Any(original => HashRules.Same(original.Sha256, hash)))
        {
            return (null, hash is not null || originals.Count == 0);
        }
        InstalledMod? owner = installed.FirstOrDefault(mod => mod.Store.Files.Any(file => ModRules.SameSlot(file.Path, path) && HashRules.Same(file.Sha256, hash)));
        if (owner is null)
        {
            return (null, originals.Count == 0);
        }
        bool replaces = owner.Manifest.Files.Any(file => ModRules.SameSlot(file.Path, path) && file.Operation == ModFileOperation.Replace);
        if (originals.Count == 0 && replaces && !knownAbsent)
        {
            return (null, false);
        }
        DeployedOriginal original = originals.Count == 0 ? Absent : originals[0];
        return (new DeployedFile(path, new DeployedOwner(owner.Store.Id, owner.Store.Version), hash.ToUpperInvariant(), live.Size, false, original), true);
    }

    private static bool IsHash(string? text) => text is not null && HexHash.IsMatch(text);

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod actions and launcher/Tests/Rules/ModRecordRulesTests.cs)
}
