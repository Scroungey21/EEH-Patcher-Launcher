// FILE: launcher/Core/Actions/ProfileStoreActions.cs
// WHAT: The profile store as the save and profile actions read it (BUILD_PROMPT 7.3), internal with no CLI command of its own: the live profiles, the active one, a profile's list row, and adoption: the first save or profile command on a data folder without profiles makes "Main" for the live save (writing nothing in the save), and a missing or wrong active.json is written again from the profiles. A profile whose profile.json cannot be read is never replaced: no "Main" is adopted over it and an active.json naming it is not rewritten; the caller answers PROFILE_NOT_FOUND naming it.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActiveProfileRecord.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Rules/ProfileRules.cs, launcher/Core/Rules/SaveBackupRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/SaveBackupConnection.cs, launcher/Core/Connections/SaveFolderConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs
// EDIT HERE: adoption is EnsureAdopted (called under session.lock by every write, and by TryAdopt for reads).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class ProfileStoreActions
{
    private const string NoActiveMessage = "There is no active profile. Nothing was changed.";
    private const string UnreadableMessage = "The profile {0} in {1} could not be read (its profile.json is missing or does not read), so the launcher does not choose another profile for the live save. Put its profile.json right. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The live profiles: folders with a valid id whose profile.json reads and names that id, oldest first.
    internal static IReadOnlyList<Profile> Profiles()
    {
        return ProfileRules.OldestFirst(ProfileStoreConnection.ProfileIds()
            .Where(ProfileRules.IsId)
            .Select(id => (Id: id, Profile: ProfileStoreConnection.ReadProfile(id)))
            .Where(pair => pair.Profile?.Id == pair.Id)
            .Select(pair => pair.Profile!));
    }

    // The active profile's id; null when active.json names a profile folder whose profile.json does not read (never another profile in its place, so a
    // Play or a write never files the live save under the wrong profile).
    internal static string? ActiveId(IReadOnlyList<Profile> profiles)
    {
        ActiveProfileRecord? record = ProfileStoreConnection.ReadActive();
        if (record is not null && UnreadableIds(profiles).Contains(record.ProfileId, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }
        var slotIds = profiles.Select(profile => profile.Id).Where(ProfileStoreConnection.HasSlot).ToHashSet(StringComparer.Ordinal);
        return ProfileRules.ActiveOf(record, profiles, slotIds);
    }

    // The profile folders with a valid id that are not live profiles (their profile.json is missing, does not read or names another id).
    internal static IReadOnlyList<string> UnreadableIds(IReadOnlyList<Profile> profiles)
    {
        return ProfileStoreConnection.ProfileIds().Where(ProfileRules.IsId).Where(id => profiles.All(profile => profile.Id != id)).ToList();
    }

    // PROFILE_NOT_FOUND for Play and the launch options when there is no active profile, naming the profile folders that do not read when there are any.
    internal static ActionResult NoActiveProfileFailure()
    {
        IReadOnlyList<string> unreadable = UnreadableIds(Profiles());
        string message = unreadable.Count == 0 ? NoActiveMessage : string.Format(UnreadableMessage, string.Join(", ", unreadable), ProfileStoreConnection.Root);
        return ActionResult.Failure(ErrorCode.ProfileNotFound, message);
    }

    internal static Profile? Find(IReadOnlyList<Profile> profiles, string? id) => profiles.FirstOrDefault(profile => profile.Id == id);

    // A profile-list row: active, a stored slot (never for the active profile), the number of its save backups.
    internal static ProfileEntry EntryOf(Profile profile, string? activeId)
    {
        bool active = profile.Id == activeId;
        int count = SaveBackupRules.NewestFirst(SaveBackupConnection.BackupIds(profile.Id)).Count;
        return new ProfileEntry(profile.Id, profile.Name, profile.Created, active, !active && ProfileStoreConnection.HasSlot(profile.Id), count);
    }

    // Under session.lock: with no profile, "Main" is written for the live save (profiles\<id>.writing, profile.json, rename) and named in active.json;
    // with profiles but active.json missing or naming none of them, active.json is written for ProfileRules.ActiveOf's choice. The save is never written.
    // A profile folder that exists but does not read blocks both: no "Main" is adopted over it and active.json is not moved away from it (logged).
    internal static void EnsureAdopted(DateTime now)
    {
        IReadOnlyList<Profile> profiles = Profiles();
        IReadOnlyList<string> unreadable = UnreadableIds(profiles);
        if (profiles.Count > 0 || unreadable.Count > 0)
        {
            RepairActive(profiles, unreadable);
            return;
        }
        string id = ProfileRules.NewId(ProfileStoreConnection.TakenIds(), now);
        string? writing = ProfileStoreConnection.BeginProfile(id);
        Profile profile = ProfileRules.NewProfile(id, ProfileRules.AdoptedName, new DateTimeOffset(now));
        bool written = writing is not null && SaveFolderConnection.WriteProfile(writing, profile) && ProfileStoreConnection.FinishProfile(writing, id);
        if (written && ProfileStoreConnection.WriteActive(new ActiveProfileRecord(id, DateTimeOffset.UtcNow)))
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreActions.EnsureAdopted: the live save is now the profile \"{ProfileRules.AdoptedName}\" ({id})");
            return;
        }
        DataFolderConnection.AppendLogLine($"ProfileStoreActions.EnsureAdopted: \"{ProfileRules.AdoptedName}\" could not be written ({id})");
    }

    private static void RepairActive(IReadOnlyList<Profile> profiles, IReadOnlyList<string> unreadable)
    {
        ActiveProfileRecord? record = ProfileStoreConnection.ReadActive();
        if (record is not null && profiles.Any(profile => profile.Id == record.ProfileId))
        {
            return;
        }
        if (profiles.Count == 0 || (record is not null && unreadable.Contains(record.ProfileId, StringComparer.OrdinalIgnoreCase)))
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreActions.EnsureAdopted: the profile folder(s) {string.Join(", ", unreadable)} do not read; nothing adopted and active.json left as it is");
            return;
        }
        string? active = ActiveId(profiles);
        if (active is not null && ProfileStoreConnection.WriteActive(new ActiveProfileRecord(active, DateTimeOffset.UtcNow)))
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreActions.EnsureAdopted: active.json was missing or wrong; it now names {active}");
        }
    }

    // For read commands: adoption under session.lock when it is free; when another process holds it, nothing is written (the caller answers from
    // what is on disk).
    internal static void TryAdopt()
    {
        using IDisposable? held = SessionConnection.LockSession();
        if (held is not null)
        {
            EnsureAdopted(DateTime.Now);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Actions/SavesActions.cs and launcher/Core/Actions/ProfilesActions.cs)
}
