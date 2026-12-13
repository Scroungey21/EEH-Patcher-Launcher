// FILE: launcher/Core/Actions/ModStoreActions.cs
// WHAT: What the mod actions share about the store (Phase 6): the installed mods read back from mods/<id>/ (installed.json, store.json and the stored eeh-mod.json checked again; a mod that does not read is skipped and logged), the current version of each id for the sweep, whether the launcher has any mod state at all (the Phase 4 Play keeps its exact steps without it), the profile a mod command means, and one mod's row; and (fix stage, review finding 27) the one checked reading of deployed.json, deployed.json.previous, operation.json, the originals index and displaced.json, so a file that parses but cannot be used is refused like one that does not parse.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/ModEntry.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModStoreRecord.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileMod.cs, launcher/Core/Rules/ModManifestRules.cs, launcher/Core/Rules/ModOrderRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Connections/ModStoreConnection.cs, launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/ModJournal.cs, launcher/Core/Shapes/DisplacedEntry.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Connections/ModBackupConnection.cs
// EDIT HERE: the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class ModStoreActions
{
    public const string ModsBusyMessage = "Another mod operation is running (mods/operation.lock is held). Wait for it to finish. Nothing was changed.";
    private const string ProfileMessage = "There is no profile {0}. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Every installed mod whose installed.json, store.json and stored eeh-mod.json read and agree; oldest install first.
    internal static IReadOnlyList<InstalledMod> Installed()
    {
        var installed = new List<InstalledMod>();
        foreach ((string id, string version) in CurrentVersions())
        {
            ModStoreRecord? record = ModStoreConnection.ReadStoreRecord(id, version);
            byte[]? bytes = ModStoreConnection.ReadManifestBytes(id, version);
            ModManifest? manifest = bytes is null ? null : ModManifestRules.Check(bytes).Manifest;
            if (record is null || manifest is null || manifest.Id != id || !ModRules.SameVersionFolder(manifest.Version, version))
            {
                DataFolderConnection.AppendLogLine($"ModStoreActions.Installed: {id} {version} does not read (store.json or eeh-mod.json); skipped");
                continue;
            }
            installed.Add(new InstalledMod(manifest, record));
        }
        return installed.OrderBy(mod => mod.Store.InstalledUtc).ThenBy(mod => mod.Manifest.Id, StringComparer.Ordinal).ToList();
    }

    // id -> the version installed.json names, for every mods/<id>/ folder that can be an id and whose installed.json reads.
    internal static IReadOnlyDictionary<string, string> CurrentVersions()
    {
        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string id in ModStoreConnection.FolderNames().Where(IsStoreId))
        {
            if (ModStoreConnection.ReadInstalled(id) is { } record)
            {
                versions[id] = record.Version;
            }
        }
        return versions;
    }

    // A folder name of mods/ that can hold a mod: a valid id that is none of the folder's own names.
    internal static bool IsStoreId(string name) => ModManifestRules.IdProblem(name) is null && !ModRules.IsReservedId(name);

    // Whether the launcher has any mod state: an installed mod folder, a deployed.json that is there (owning files or unreadable), or a journal.
    internal static bool HasModState()
    {
        if (ModStoreConnection.FolderNames().Any(IsStoreId))
        {
            return true;
        }
        (DeployedRecord? record, bool unreadable) = ReadRecord();
        (ModJournal? journal, bool journalUnreadable) = ReadJournal();
        // A kept original with no record that reads (set aside, deleted) is mod state too: the Play gate then refuses with the lost-record sentence.
        return unreadable || journalUnreadable || journal is not null || record is { Files.Count: > 0 } || (record is null && ModBackupConnection.BlobHashes().Count > 0);
    }

    // deployed.json read and checked (ModRecordRules.RecordProblem): (record, false) when it can be used, (null, false) when it is missing,
    // (null, true) when it is there but does not parse or cannot be used. Every action reads the record through here, never raw (review finding 27).
    internal static (DeployedRecord? Record, bool Unreadable) ReadRecord()
    {
        (DeployedRecord? record, bool unreadable) = ModRecordConnection.ReadRecord();
        return record is null ? (null, unreadable) : Checked(record, ModRecordRules.RecordProblem(record), "deployed.json");
    }

    // deployed.json.previous read and checked the same way (the rebuild of a lost record).
    internal static DeployedRecord? ReadPreviousRecord()
    {
        DeployedRecord? record = ModRecordConnection.ReadPreviousRecord().Record;
        return record is null ? null : Checked(record, ModRecordRules.RecordProblem(record), "deployed.json.previous").Value;
    }

    // operation.json read and checked (ModRecordRules.JournalProblem), as ReadRecord.
    internal static (ModJournal? Journal, bool Unreadable) ReadJournal()
    {
        (ModJournal? journal, bool unreadable) = ModRecordConnection.ReadJournal();
        return journal is null ? (null, unreadable) : Checked(journal, ModRecordRules.JournalProblem(journal), "operation.json");
    }

    // backups/mods/originals/index.json read and checked (ModRecordRules.IndexProblem): the map (empty when missing), or (null, true).
    internal static (IReadOnlyDictionary<string, IReadOnlyList<string>>? Index, bool Unreadable) ReadIndex()
    {
        (IReadOnlyDictionary<string, IReadOnlyList<string>>? index, bool unreadable) = ModBackupConnection.ReadIndex();
        return index is null ? (null, unreadable) : Checked(index, ModRecordRules.IndexProblem(index), "index.json");
    }

    // One displaced.json read and checked (ModRecordRules.DisplacedProblem); null when missing, unreadable or unusable.
    internal static IReadOnlyList<DisplacedEntry>? ReadDisplacedList(string stamp)
    {
        IReadOnlyList<DisplacedEntry>? entries = ModBackupConnection.ReadDisplacedList(stamp);
        return entries is null ? null : Checked(entries, ModRecordRules.DisplacedProblem(entries), $"displaced.json of {stamp}").Value;
    }

    private static (T? Value, bool Unreadable) Checked<T>(T value, string? problem, string name) where T : class
    {
        if (problem is null)
        {
            return (value, false);
        }
        DataFolderConnection.AppendLogLine($"ModStoreActions.Checked: {name} cannot be used: {problem}");
        return (null, true);
    }

    // The profile a mod command means: the one named, else the active one; the PROFILE_NOT_FOUND failure otherwise.
    internal static (Profile? Profile, ActionResult? Failure) ProfileOf(string? profileId)
    {
        IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
        if (profileId is null)
        {
            Profile? active = ProfileStoreActions.Find(profiles, ProfileStoreActions.ActiveId(profiles));
            return active is null ? (null, ProfileStoreActions.NoActiveProfileFailure()) : (active, null);
        }
        Profile? named = ProfileStoreActions.Find(profiles, profileId);
        return named is null ? (null, ActionResult.Failure(ErrorCode.ProfileNotFound, string.Format(ProfileMessage, profileId))) : (named, null);
    }

    // The row of one id as a profile's list shows it (its stored row, or an installed mod the profile does not list); null when it is neither.
    internal static ModEntry? EntryOf(string id, IReadOnlyList<ProfileMod> list, IReadOnlyList<InstalledMod> installed)
    {
        return ModOrderRules.EntriesOf(list, installed, ModRules.RestorationVersion()).FirstOrDefault(entry => entry.Id == id);
    }

    internal static ActionResult BusyFailure() => ActionResult.Failure(ErrorCode.OperationInProgress, ModsBusyMessage);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the other mod actions and launcher/Core/Actions/LaunchOptionsActions.cs)
}
