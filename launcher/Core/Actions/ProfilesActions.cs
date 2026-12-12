// FILE: launcher/Core/Actions/ProfilesActions.cs
// WHAT: The Profiles action group (BUILD_PROMPT 5.3, 7.1, 7.3): profile-list (profiles, the active one, the deleted ones), profile-create (a first launch, not active; FLAGS_UNSUPPORTED without the switch catalogue), profile-rename, profile-duplicate (its save copied and checked), profile-switch (the live save stored as the old profile's slot and the new profile's slot written into the live save, under the sentinel), profile-delete (a final backup written and read back before the profile goes), profile-restore (a deleted profile back from its kept backup) and profile-purge (a kept backup removed for good). Also the app's start (Phase 5): adoption, the migration of profiles from before Phase 5 and the once-only Faithful seed.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ActiveProfileRecord.cs, launcher/Core/Shapes/DeletedProfileArguments.cs, launcher/Core/Shapes/DeletedProfileEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupManifest.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveSource.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SaveOperationResult.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Rules/FlagFileRules.cs, launcher/Core/Rules/ProfileRules.cs, launcher/Core/Rules/SaveBackupRules.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/SaveBackupConnection.cs, launcher/Core/Connections/SaveFolderConnection.cs, launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Actions/SaveExportActions.cs, launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Actions/FlagFileActions.cs
// EDIT HERE: the refusal orders are at the top of each action (launcher/ARCHITECTURE.md section 7); the sentences are the constants in SETUP; the shared write sequence is launcher/Core/Actions/SaveWriteActions.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ProfilesActions
{
    public const string ProfilesKey = "profiles";
    public const string ActiveProfileKey = SavesActions.ActiveProfileKey;
    public const string DeletedKey = "deleted";
    public const string ProfileKey = SavesActions.ProfileKey;
    public const string OperationKey = SavesActions.OperationKey;
    public const string PurgedKey = "purged";
    // The bundled profile's name (Phase 5), for the Saves screen's row line (Screens may not import Rules).
    public const string FaithfulName = ProfileRules.FaithfulName;
    private const string NeedsIdMessage = "Name the profile by its id (\"profile\"). Nothing was changed.";
    private const string CreateTakesNoIdMessage = "profile-create makes a new profile and takes no \"profile\". Nothing was changed.";
    private const string NotFoundMessage = "There is no profile {0}. Nothing was changed.";
    private const string WriteMessage = "The profile could not be written in {0} ({1}). Nothing was changed.";
    private const string NeedsBackupMessage = "Name the deleted profile's backup as \"<profile id>/<id>\" (\"backup\"). Nothing was changed.";
    private const string BackupNotFoundMessage = "There is no deleted profile's backup {0}. Nothing was changed.";
    private const string DamagedMessage = "The deleted profile's backup {0} cannot be restored: {1} Nothing was changed.";
    private const string FinalBackupMessage = "The final backup of \"{0}\" could not be written, or did not read back with the right hashes ({1}). The profile was not deleted.";
    private const string RemoveMessage = "\"{0}\" could not be removed from {1}; its final backup {2} is kept. Nothing else was changed.";
    private const string SlotDamagedMessage = "The stored save of \"{0}\" cannot be used: {1} Nothing was changed.";
    private const string ActiveMessage = "The active profile could not be named in active.json.";
    // The longest profile name (a copy of ProfileRules, for the Saves screen's name field; Screens may not import Rules).
    public const int MaximumNameLength = ProfileRules.MaximumNameLength;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The name profile-duplicate gives when none is named ("<name> (2)", then (3)...), so the screen's Duplicate sheet starts from the same one.
    public static string DuplicateNameFor(string name, IReadOnlyList<string> names) => ProfileRules.DuplicateName(name, names);

    // The app's start (no CLI command, so an eeh-core run never seeds and the harness's commands leave the store as they find it): under session.lock
    // when it is free (a running Play or save write keeps it; the next start does it), adoption of "Main" first, then ProfileStoreActions.EnsureBundled
    // (profiles from before Phase 5 written with every switch on, the bundled Faithful profile seeded once).
    public static void PrepareStore()
    {
        using IDisposable? held = SessionConnection.LockSession();
        if (held is null)
        {
            return;
        }
        ProfileStoreActions.EnsureAdopted(DateTime.Now);
        ProfileStoreActions.EnsureBundled(DateTime.Now);
    }

    // profile-list: every profile (oldest first) with the active one, and every deleted profile's kept backup (newest first). Reads only.
    public static ActionResult List()
    {
        ProfileStoreActions.TryAdopt();
        IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
        string? active = ProfileStoreActions.ActiveId(profiles);
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [ProfilesKey] = profiles.Select(profile => ProfileStoreActions.EntryOf(profile, active)).ToList(),
            [ActiveProfileKey] = active,
            [DeletedKey] = SaveExportActions.DeletedEntries(),
        });
    }

    // profile-create: "Profile N" or the given name; a first launch (no stored save until it is first switched away from), not active; every switch of
    // the shipped catalogue written off (Phase 5: the game as shipped). FLAGS_UNSUPPORTED without the catalogue (a broken launcher install): an empty
    // map would later read as a profile from before Phase 5, every switch on.
    public static ActionResult Create(ProfileNameArguments arguments, IProgress<ProgressLine>? progress = null, SaveLocation? location = null, Func<bool>? gameRunning = null, SavesActions.SaveTestHooks? hooks = null)
    {
        if (arguments.ProfileId is not null)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, CreateTakesNoIdMessage);
        }
        FlagCatalogue? catalogue = FlagFileActions.Catalogue();
        if (FlagFileRules.NewProfileRefusal(catalogue) is { } noCatalogue)
        {
            return ActionResult.Failure(noCatalogue.Code, noCatalogue.Message);
        }
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, gameRunning, progress, hooks);
        return context is null ? failure! : SaveWriteActions.Guarded(context, false, true, "profile-create", work =>
        {
            IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
            (string? name, ActionResult? refused) = NameFor(arguments.Name, profiles, null, ProfileRules.DefaultName);
            return name is null ? refused! : WriteNewProfile(work, ProfileRules.NewProfile(NewProfileId(), name, DateTimeOffset.Now, catalogue), null);
        });
    }

    // The checked name: the given one (PROFILE_NAME_INVALID, PROFILE_NAME_TAKEN), or fallback's choice from the live names when none is given.
    private static (string? Name, ActionResult? Refused) NameFor(string? requested, IReadOnlyList<Profile> profiles, string? renamingId, Func<IReadOnlyList<string>, string> fallback)
    {
        if (requested is null)
        {
            return (fallback(profiles.Select(profile => profile.Name).ToList()), null);
        }
        (string? name, ErrorCode? code, string? message) = ProfileRules.CheckName(requested, profiles.Select(profile => (profile.Id, profile.Name)), renamingId);
        return name is null ? (null, ActionResult.Failure(code!.Value, message!)) : (name, null);
    }

    private static string NewProfileId() => ProfileRules.NewId(ProfileStoreConnection.TakenIds(), DateTime.Now);

    // Writes a new profile through profiles\<id>.writing: profile.json, then (slotFrom) its stored save copied and checked, then the rename.
    private static ActionResult WriteNewProfile(SaveWriteActions.SaveContext context, Profile profile, Func<string, string?>? slotFrom)
    {
        string? writing = ProfileStoreConnection.BeginProfile(profile.Id);
        string? problem = writing is null ? "the folder exists or cannot be made"
            : !SaveFolderConnection.WriteProfile(writing, profile) ? "profile.json could not be written"
            : slotFrom?.Invoke(ProfileStoreConnection.SlotFolderIn(writing));
        if (problem is null && ProfileStoreConnection.FinishProfile(writing!, profile.Id))
        {
            return ProfileResult(ProfileStoreActions.EntryOf(profile, ProfileStoreActions.ActiveId(ProfileStoreActions.Profiles())));
        }
        if (writing is not null)
        {
            ProfileStoreConnection.RemoveWriting(writing);
        }
        return ActionResult.Failure(ErrorCode.Internal, string.Format(WriteMessage, ProfileStoreConnection.Root, problem ?? "the rename failed"));
    }

    private static ActionResult ProfileResult(ProfileEntry entry) => ActionResult.Success(new Dictionary<string, object?> { [ProfileKey] = entry });

    // profile-rename: profile.json rewritten with the checked name (its own name in another case is allowed).
    public static ActionResult Rename(ProfileNameArguments arguments, IProgress<ProgressLine>? progress = null, SaveLocation? location = null, Func<bool>? gameRunning = null, SavesActions.SaveTestHooks? hooks = null)
    {
        (Profile? found, SaveWriteActions.SaveContext? context, ActionResult? failure) = Prepare(arguments.ProfileId, location, gameRunning, progress, hooks);
        if (found is null)
        {
            return failure!;
        }
        return SaveWriteActions.Guarded(context!, false, true, "profile-rename", work =>
        {
            IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
            (string? name, ActionResult? refused) = NameFor(arguments.Name ?? string.Empty, profiles, found.Id, ProfileRules.DefaultName);
            Profile? current = ProfileStoreActions.Find(profiles, found.Id);
            if (name is null || current is null)
            {
                return refused ?? NotFound(found.Id);
            }
            Profile renamed = current with { Name = name };
            return ProfileStoreConnection.WriteProfile(renamed)
                ? ProfileResult(ProfileStoreActions.EntryOf(renamed, ProfileStoreActions.ActiveId(profiles)))
                : ActionResult.Failure(ErrorCode.Internal, string.Format(WriteMessage, ProfileStoreConnection.ProfileFolder(found.Id), "profile.json could not be written"));
        });
    }

    // The common start of the actions on one profile: INVALID_ARGUMENT (no id), SAVE_LOCATION_INVALID, PROFILE_NOT_FOUND.
    private static (Profile? Found, SaveWriteActions.SaveContext? Context, ActionResult? Failure) Prepare(
        string? id, SaveLocation? location, Func<bool>? gameRunning, IProgress<ProgressLine>? progress, SavesActions.SaveTestHooks? hooks)
    {
        if (string.IsNullOrEmpty(id))
        {
            return (null, null, ActionResult.Failure(ErrorCode.InvalidArgument, NeedsIdMessage));
        }
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, gameRunning, progress, hooks);
        if (context is null)
        {
            return (null, null, failure);
        }
        ProfileStoreActions.TryAdopt();
        Profile? found = ProfileStoreActions.Find(ProfileStoreActions.Profiles(), id);
        return found is null ? (null, null, NotFound(id)) : (found, context, null);
    }

    private static ActionResult NotFound(string id) => ActionResult.Failure(ErrorCode.ProfileNotFound, string.Format(NotFoundMessage, id));

    // profile-duplicate: a new profile with the copied settings and save ("<name> (2)" unless named): the live save when the source is active (refused
    // while epic.exe runs), else its stored slot; each copy read back and compared. Not made active.
    public static ActionResult Duplicate(ProfileNameArguments arguments, IProgress<ProgressLine>? progress = null, SaveLocation? location = null, Func<bool>? gameRunning = null, SavesActions.SaveTestHooks? hooks = null)
    {
        (Profile? found, SaveWriteActions.SaveContext? context, ActionResult? failure) = Prepare(arguments.ProfileId, location, gameRunning, progress, hooks);
        if (found is null)
        {
            return failure!;
        }
        bool fromLive = found.Id == ProfileStoreActions.ActiveId(ProfileStoreActions.Profiles());
        ActionResult? damaged = fromLive ? null : SlotRefusal(found);
        return damaged ?? SaveWriteActions.Guarded(context!, fromLive, true, "profile-duplicate", work =>
        {
            IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
            (string? name, ActionResult? refused) = NameFor(arguments.Name, profiles, null, names => ProfileRules.DuplicateName(found.Name, names));
            if (name is null)
            {
                return refused!;
            }
            Profile copy = found with { Id = NewProfileId(), Name = name, Created = DateTimeOffset.Now };
            SaveSource source = SaveBackupRules.CopySourceOf(found.Id == ProfileStoreActions.ActiveId(profiles), ProfileStoreConnection.HasSlot(found.Id));
            return WriteNewProfile(work, copy, source == SaveSource.FirstLaunch ? null : slot => SaveExportActions.StoreCopy(
                work, source, ProfileStoreConnection.SlotFolder(found.Id), slot, SaveBackupRules.NewId([], DateTime.Now), copy.Id, SaveBackupReason.Manual, null).Problem);
        });
    }

    // profile-switch (refusals in order: INVALID_ARGUMENT, SAVE_LOCATION_INVALID, PROFILE_NOT_FOUND, PROFILE_ACTIVE, BACKUP_DAMAGED for a damaged slot,
    // GAME_RUNNING, OPERATION_IN_PROGRESS, RECOVERY_PENDING): a checked before_switch backup of the live save, the sentinel, the live save stored as the
    // old profile's slot, the target's slot (or a first launch) written into the live save and checked, active.json; after the sentinel is removed the
    // target's slot moves into its backups (switched_to) and both profiles are pruned. A failure puts the backup back and keeps the old profile active.
    public static ActionResult Switch(ProfileArguments arguments, IProgress<ProgressLine>? progress = null, SaveLocation? location = null, Func<bool>? gameRunning = null, SavesActions.SaveTestHooks? hooks = null)
    {
        (Profile? target, SaveWriteActions.SaveContext? context, ActionResult? failure) = Prepare(arguments.ProfileId, location, gameRunning, progress, hooks);
        if (target is null)
        {
            return failure!;
        }
        var refusal = ProfileRules.SwitchRefusal(target, ProfileStoreActions.ActiveId(ProfileStoreActions.Profiles()));
        if (refusal is not null)
        {
            return ActionResult.Failure(refusal.Value.Code, refusal.Value.Message);
        }
        return SlotRefusal(target, context!.Location) ?? SaveWriteActions.Guarded(context!, true, true, "profile-switch", work => SwitchWork(work, target));
    }

    // BACKUP_DAMAGED when the profile's stored slot no longer matches its backup.json or could not be imported back (and, location given, when it was
    // taken from another save location: it is about to be written into this one); null without a slot (a first launch).
    private static ActionResult? SlotRefusal(Profile profile, SaveLocation? location = null)
    {
        string? problem = ProfileStoreConnection.HasSlot(profile.Id) ? SaveExportActions.FolderProblem(ProfileStoreConnection.SlotFolder(profile.Id), null, location) : null;
        return problem is null ? null : ActionResult.Failure(ErrorCode.BackupDamaged, string.Format(SlotDamagedMessage, profile.Name, problem));
    }

    private static ActionResult SwitchWork(SaveWriteActions.SaveContext context, Profile target)
    {
        string left = ProfileStoreActions.ActiveId(ProfileStoreActions.Profiles())!;
        if (left == target.Id)
        {
            return ActionResult.Failure(ErrorCode.ProfileActive, ProfileRules.SwitchRefusal(target, left)!.Value.Message);
        }
        (SaveBackupEntry? backup, ActionResult? failure) = SaveExportActions.TakeBackup(context, left, SaveBackupReason.BeforeSwitch);
        if (backup is null)
        {
            return failure!;
        }
        string? source = ProfileStoreConnection.HasSlot(target.Id) ? ProfileStoreConnection.SlotFolder(target.Id) : null;
        SaveFingerprint expected = source is null ? SaveRules.FirstLaunch : SaveExportActions.FolderFingerprint(source);
        SaveFingerprint? after = null;
        ActionResult switched = SaveWriteActions.WithSentinel(context, SaveOperation.ProfileSwitch, left, target.Id, backup, () =>
        {
            (after, ActionResult? stepFailure) = SwitchSteps(context, left, target.Id, backup, source, expected);
            return stepFailure ?? ActionResult.Success(new Dictionary<string, object?>());
        });
        if (!switched.Ok)
        {
            return switched;
        }
        string? moved = source is null ? null : MoveSlotToBackups(target.Id);
        IReadOnlyList<string> pruned = [.. SaveWriteActions.Prune(left, [backup.Id]), .. SaveWriteActions.Prune(target.Id, moved is null ? [] : [moved])];
        var operation = new SaveOperationResult(SaveOperation.ProfileSwitch, left, backup, backup.Fingerprint!, after!, null, pruned);
        return ActionResult.Success(new Dictionary<string, object?> { [OperationKey] = operation, [ProfileKey] = ProfileStoreActions.EntryOf(target, target.Id) });
    }

    // Inside the sentinel: the left profile's slot (a copy of the checked backup), the live write and its check, active.json. On a failure the slot made
    // here is removed again (the caller puts the backup back into the live save).
    private static (SaveFingerprint? After, ActionResult? Failure) SwitchSteps(SaveWriteActions.SaveContext context, string left, string target, SaveBackupEntry backup, string? source, SaveFingerprint expected)
    {
        SaveWriteActions.Report(context, SaveRules.StoringSlot, 0);
        string? stale = ProfileStoreConnection.HasSlot(left) ? MoveSlotToBackups(left) : null;
        string? writing = ProfileStoreConnection.BeginSlot(left);
        string? problem = writing is null ? "the slot folder cannot be made"
            : SaveExportActions.StoreCopy(context, SaveSource.Folder, backup.Folder, writing, backup.Id, left, SaveBackupReason.BeforeSwitch, null, SaveRules.StoringSlot).Problem
            ?? (ProfileStoreConnection.FinishSlot(left) ? null : "the slot could not be renamed");
        if (problem is not null)
        {
            ProfileStoreConnection.RemoveSlot(left);
            return (null, ActionResult.Failure(ErrorCode.SaveBackupFailed, $"The save of the profile left could not be stored ({problem}){(stale is null ? string.Empty : $"; its older stored save is backup {stale}")}."));
        }
        (SaveFingerprint? after, ActionResult? failure) = SaveWriteActions.WriteLive(context, source, expected, SaveRules.WritingSave);
        if (after is null || !ProfileStoreConnection.WriteActive(new ActiveProfileRecord(target, DateTimeOffset.UtcNow)))
        {
            ProfileStoreConnection.RemoveSlot(left);
            return (null, failure ?? ActionResult.Failure(ErrorCode.Internal, ActiveMessage));
        }
        return (after, null);
    }

    // Moves profiles\<id>\save into backups\saves\<id>\<new id>\ with its backup.json renamed and its reason switched_to; returns the new id (null when
    // the move failed: the slot then stays where it was).
    private static string? MoveSlotToBackups(string profileId)
    {
        string slot = ProfileStoreConnection.SlotFolder(profileId);
        string id = SaveBackupRules.NewId(SaveBackupConnection.TakenIds(profileId), DateTime.Now);
        SaveBackupManifest? manifest = SaveFolderConnection.ReadManifest(slot);
        bool renamed = manifest is not null && SaveFolderConnection.WriteManifest(slot, manifest with { Id = id, ProfileId = profileId, Reason = SaveBackupReason.SwitchedTo });
        return renamed && SaveBackupConnection.MoveInto(slot, SaveBackupConnection.FolderOf(profileId, id)) ? id : null;
    }

    // profile-delete (refusals in order: INVALID_ARGUMENT, SAVE_LOCATION_INVALID, PROFILE_NOT_FOUND, PROFILE_ACTIVE, PROFILE_LAST, BACKUP_DAMAGED for a
    // damaged slot, GAME_RUNNING, OPERATION_IN_PROGRESS, RECOVERY_PENDING): the final backup (its slot or a first launch, profile.json, backup.json)
    // written into backups\deleted-profiles\<id>\<stamp>.writing, read back and compared with backup.json and with the slot, renamed; only then is the
    // profile removed. A profile whose slot is damaged cannot be deleted (its final backup would keep a save that cannot be put back).
    public static ActionResult Delete(ProfileArguments arguments, IProgress<ProgressLine>? progress = null, SaveLocation? location = null, Func<bool>? gameRunning = null, SavesActions.SaveTestHooks? hooks = null)
    {
        (Profile? found, SaveWriteActions.SaveContext? context, ActionResult? failure) = Prepare(arguments.ProfileId, location, gameRunning, progress, hooks);
        if (found is null)
        {
            return failure!;
        }
        ActionResult? refused = DeleteRefusal(found) ?? SlotRefusal(found);
        return refused ?? SaveWriteActions.Guarded(context!, true, true, "profile-delete", work => DeleteRefusal(found) ?? SlotRefusal(found) ?? DeleteWork(work, found));
    }

    private static ActionResult? DeleteRefusal(Profile profile)
    {
        IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
        var refusal = ProfileRules.DeleteRefusal(profile, ProfileStoreActions.ActiveId(profiles), profiles.Count);
        return refusal is null ? null : ActionResult.Failure(refusal.Value.Code, refusal.Value.Message);
    }

    private static ActionResult DeleteWork(SaveWriteActions.SaveContext context, Profile profile)
    {
        SaveWriteActions.Report(context, SaveRules.BackingUp, 0);
        string id = SaveBackupRules.NewId(SaveBackupConnection.DeletedTakenIds(profile.Id), DateTime.Now);
        string folder = SaveBackupConnection.DeletedFolderOf(profile.Id, id);
        SaveSource source = SaveBackupRules.CopySourceOf(false, ProfileStoreConnection.HasSlot(profile.Id));
        string? slot = source == SaveSource.Folder ? ProfileStoreConnection.SlotFolder(profile.Id) : null;
        (SaveBackupManifest? manifest, string? problem) = SaveExportActions.WriteCheckedBackup(folder,
            writing => SaveExportActions.StoreCopy(context, source, slot, writing, id, profile.Id, SaveBackupReason.ProfileDeleted, profile));
        if (manifest is null)
        {
            return ActionResult.Failure(ErrorCode.SaveBackupFailed, string.Format(FinalBackupMessage, profile.Name, problem));
        }
        if (!ProfileStoreConnection.RemoveProfile(profile.Id))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(RemoveMessage, profile.Name, ProfileStoreConnection.Root, id));
        }
        SaveWriteActions.Report(context, SaveRules.BackingUp, 2);
        return ActionResult.Success(new Dictionary<string, object?> { [DeletedKey] = SaveExportActions.DeletedEntry(profile.Id, id) });
    }

    // profile-restore: a deleted profile back from its kept backup (BACKUP_NOT_FOUND, BACKUP_DAMAGED): its old id when free (else a new one), its old
    // name or "<name> (restored)"; the save copied into its slot and checked; then the kept backup is removed. Not made active; allowed while epic.exe runs.
    public static ActionResult RestoreDeleted(DeletedProfileArguments arguments, IProgress<ProgressLine>? progress = null, SaveLocation? location = null, Func<bool>? gameRunning = null, SavesActions.SaveTestHooks? hooks = null)
    {
        (string? folder, string? profileId, string? id, ActionResult? failure) = DeletedSource(arguments.Backup);
        (SaveWriteActions.SaveContext? context, ActionResult? locationFailure) = folder is null ? (null, failure) : SaveWriteActions.ContextOf(location, gameRunning, progress, hooks);
        if (context is null)
        {
            return locationFailure!;
        }
        return SaveWriteActions.Guarded(context, false, true, "profile-restore", work =>
        {
            DeletedProfileEntry entry = SaveExportActions.DeletedEntry(profileId!, id!);
            Profile? kept = SaveFolderConnection.ReadProfile(folder!);
            if (!entry.Intact || kept is null)
            {
                return ActionResult.Failure(ErrorCode.BackupDamaged, string.Format(DamagedMessage, entry.Backup, entry.Problem ?? "Its profile.json cannot be read."));
            }
            IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
            string newId = ProfileRules.RestoredId(kept, profileId!, ProfileStoreConnection.TakenIds(), NewProfileId());
            Profile restored = kept with { Id = newId, Name = ProfileRules.RestoredName(kept.Name, profiles.Select(profile => profile.Name).ToList()) };
            ActionResult written = WriteNewProfile(work, restored, slot => SaveExportActions.StoreCopy(work, SaveSource.Folder, folder, slot, id!, newId, SaveBackupReason.ProfileDeleted, null).Problem);
            return written.Ok && !SaveBackupConnection.Remove(folder!) ? ActionResult.Failure(ErrorCode.Internal, $"{entry.Backup} was restored but could not be removed.") : written;
        });
    }

    // The kept backup a "<profile id>/<id>" names: INVALID_ARGUMENT (none), BACKUP_NOT_FOUND (not such a name, or no such folder).
    private static (string? Folder, string? ProfileId, string? Id, ActionResult? Failure) DeletedSource(string? backup)
    {
        if (string.IsNullOrEmpty(backup))
        {
            return (null, null, null, ActionResult.Failure(ErrorCode.InvalidArgument, NeedsBackupMessage));
        }
        var parsed = SaveBackupRules.ParseDeletedBackup(backup);
        string? folder = parsed is null ? null : SaveBackupConnection.DeletedFolderOf(parsed.Value.ProfileId, parsed.Value.Id);
        return folder is not null && SaveFolderConnection.Exists(folder)
            ? (folder, parsed!.Value.ProfileId, parsed.Value.Id, null)
            : (null, null, null, ActionResult.Failure(ErrorCode.BackupNotFound, string.Format(BackupNotFoundMessage, backup)));
    }

    // profile-purge: a deleted profile's kept backup removed for good (the screen asks first with its own sheet). Allowed while a recovery is pending
    // and while epic.exe runs: it never touches the live save or a backup a sentinel names.
    public static ActionResult Purge(DeletedProfileArguments arguments, IProgress<ProgressLine>? progress = null, SaveLocation? location = null, Func<bool>? gameRunning = null, SavesActions.SaveTestHooks? hooks = null)
    {
        (string? folder, _, _, ActionResult? failure) = DeletedSource(arguments.Backup);
        (SaveWriteActions.SaveContext? context, ActionResult? locationFailure) = folder is null ? (null, failure) : SaveWriteActions.ContextOf(location, gameRunning, progress, hooks);
        if (context is null)
        {
            return locationFailure!;
        }
        return SaveWriteActions.Guarded(context, false, false, "profile-purge", work => SaveBackupConnection.Remove(folder!)
            ? ActionResult.Success(new Dictionary<string, object?> { [PurgedKey] = arguments.Backup })
            : ActionResult.Failure(ErrorCode.Internal, $"{folder} could not be removed."));
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and the Saves screen)
}
