// FILE: launcher/Core/Actions/LaunchOptionsActions.cs
// WHAT: The LaunchOptions action group (BUILD_PROMPT 5.5; CLI launch-options, graphics-set and gameplay-set): what the Gameplay and graphics panel shows (the Gameplay changes and Comfort rows: Phase 5 switches from the shipped catalogue when the patch can switch, else locked on; the mode, the ReShade state of the game folder, the active profile's display and ReShade wish, the sizes the Display select offers, the exact launch arguments), and graphics-set (under the save guards and the install's lock: the active profile's display, window mode and ReShade wish stored first, then the ReShade rename in the game folder, the profile put back when the rename fails), and gameplay-set (Phase 5, under the save guards: one switch or a mode stored in a profile's flags, FLAGS_UNSUPPORTED while the patch cannot switch; Phase 6: an enabled gameplay mod makes the mode Custom, and choosing Faithful switches gameplay mods off, decision H1). Also the ReShade rename Play applies before a start.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/GameplayArguments.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/GraphicsArguments.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/LaunchOptions.cs, launcher/Core/Shapes/PatchClassEntry.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Rules/DisplayRules.cs, launcher/Core/Rules/FlagFileRules.cs, launcher/Core/Rules/GameplayRules.cs, launcher/Core/Rules/PlayRules.cs, launcher/Core/Rules/ReshadeRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/DisplayModeConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/ReshadeConnection.cs, launcher/Core/Connections/RestorationFolderConnection.cs, launcher/Core/Actions/FlagFileActions.cs, launcher/Core/Actions/FlagsActions.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchWriteActions.cs, launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Rules/ModOrderRules.cs, launcher/Core/Shapes/ProfileMod.cs
// EDIT HERE: the sentences are the constants in SETUP; the order of graphics-set is Apply (lock, refusals, profile, rename); the rename with its kept copy and hash check is SwitchReshade; gameplay-set is SetGameplay then ApplyGameplay.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class LaunchOptionsActions
{
    public const string OptionsKey = "options";
    private const string RenameMessage = "ReShade could not be switched: {0} could not be renamed to {1}, or the renamed file did not check (see launcher.log). Nothing was overwritten{2}";
    private const string PutBackDone = " and the profile's ReShade choice was put back.";
    private const string PutBackFailed = "; the profile's ReShade choice could NOT be put back, so the next Play applies the new choice.";
    private const string ProfileMessage = "The profile {0} could not be written. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // launch-options: {"options": LaunchOptions} for the install and the active profile. Reads only (adoption of "Main" when the session lock is free and
    // no profile folder exists, as Phase 3's read commands do; never over a profile folder that does not read).
    public static ActionResult Read(string? path)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        ProfileStoreActions.TryAdopt();
        IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
        Profile? profile = ProfileStoreActions.Find(profiles, ProfileStoreActions.ActiveId(profiles));
        return profile is null
            ? ProfileStoreActions.NoActiveProfileFailure()
            : ActionResult.Success(new Dictionary<string, object?> { [OptionsKey] = OptionsOf((Install)detected.Data![InstallActions.InstallKey]!, profile) });
    }

    // The rows are switches only when the capability guard passes for this game folder now (Phase 5); otherwise they are locked on with the reason.
    private static LaunchOptions OptionsOf(Install install, Profile profile)
    {
        IReadOnlyDictionary<string, PatchClassEntry> classes = ClassesOf(install);
        FlagCatalogue? catalogue = FlagFileActions.Catalogue();
        string? problem = FlagsActions.SupportProblemOf(install, catalogue);
        IReadOnlyDictionary<string, bool> effective = FlagFileRules.Effective(profile.Flags, catalogue);
        IReadOnlyList<GameplayEntry> gameplay = GameplayRules.EntriesOf(catalogue, classes, GameplayRules.GameplayClass, effective, problem is null);
        IReadOnlyList<GameplayEntry> comfort = GameplayRules.EntriesOf(catalogue, classes, GameplayRules.ComfortClass, effective, problem is null);
        var current = new DisplayResolution(profile.Display.Width, profile.Display.Height);
        IReadOnlyList<string> gameplayMods = ModOrderRules.GameplayModificationNames(profile.Mods, ModStoreActions.Installed());
        return new LaunchOptions(profile.Id, GameplayRules.ModeOf(gameplay, gameplayMods.Count > 0), GameplayRules.ModeChoosable(gameplay), gameplay, comfort,
            ReshadeStateOf(install.Folder), profile.Reshade, profile.Display, DisplayRules.Offered(DisplayModeConnection.Modes(), current),
            PlayRules.LaunchArguments(profile.Display), problem is null, problem, gameplayMods);
    }

    // patch_classes.json of the install's restoration folder; empty for a plain Steam install, a missing file or one that does not read (logged).
    private static IReadOnlyDictionary<string, PatchClassEntry> ClassesOf(Install install)
    {
        string? text = install.RestorationFolder is null ? null : RestorationFolderConnection.ReadPatchClassesText(install.RestorationFolder);
        IReadOnlyDictionary<string, PatchClassEntry> classes = text is null ? new Dictionary<string, PatchClassEntry>() : GameplayRules.Parse(text);
        if (text is not null && classes.Count == 0)
        {
            DataFolderConnection.AppendLogLine("LaunchOptionsActions.ClassesOf: patch_classes.json holds no readable entry");
        }
        return classes;
    }

    // graphics-set: DISPLAY_INVALID first; then everything under the save guards (OPERATION_IN_PROGRESS while a Play session or a save write runs), so a
    // refusal there has changed nothing, the game folder included.
    public static ActionResult SetGraphics(GraphicsArguments arguments, SaveLocation? location = null, Func<string, bool>? gameRunningFrom = null)
    {
        if (DisplayRules.Refusal(arguments.Width, arguments.Height) is { } invalid)
        {
            return ActionResult.Failure(invalid.Code, invalid.Message);
        }
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, () => false, null, null);
        Func<string, bool> running = gameRunningFrom ?? (folder => GameProcessConnection.IsRunningFrom(folder));
        return context is null ? failure! : SaveWriteActions.Guarded(context, false, false, "graphics-set", _ => Apply(install, arguments, running));
    }

    // Inside the guards: the active profile; a display change is stored at once; a ReShade wish first needs that install's epic.exe not running
    // (GAME_RUNNING) and the install's lock (OPERATION_IN_PROGRESS).
    private static ActionResult Apply(Install install, GraphicsArguments arguments, Func<string, bool> gameRunningFrom)
    {
        IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
        Profile? profile = ProfileStoreActions.Find(profiles, ProfileStoreActions.ActiveId(profiles));
        if (profile is null)
        {
            return ProfileStoreActions.NoActiveProfileFailure();
        }
        if (arguments.Reshade is not bool wanted)
        {
            return WriteProfile(profile, arguments) is { } changed ? Success(install, changed) : ProfileFailure(profile);
        }
        if (gameRunningFrom(install.Folder))
        {
            return PatchWriteActions.GameRunningFailure(install);
        }
        using IDisposable? held = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(install.Folder));
        return held is null ? ActionResult.Failure(ErrorCode.OperationInProgress, PatchWriteActions.InstallBusyMessage) : SwitchWithProfile(install, profile, arguments, wanted);
    }

    // RESHADE_* first; the profile written (display, window mode, wish) before the rename, so a kill between the two leaves the wish that the next Play
    // applies; a rename that fails puts the profile back. The options are read after the rename.
    private static ActionResult SwitchWithProfile(Install install, Profile profile, GraphicsArguments arguments, bool wanted)
    {
        ReshadeState state = ReshadeStateOf(install.Folder);
        if (ReshadeRules.Refusal(state) is { } refused)
        {
            return ActionResult.Failure(refused.Code, refused.Message);
        }
        if (WriteProfile(profile, arguments) is not { } changed)
        {
            return ProfileFailure(profile);
        }
        bool? switchTo = ReshadeRules.SwitchTo(state, wanted);
        if (switchTo is null || SwitchReshade(install.Folder, switchTo.Value))
        {
            return Success(install, changed);
        }
        bool putBack = ProfileStoreConnection.WriteProfile(profile);
        string from = ReshadeConnection.NameOf(!switchTo.Value), to = ReshadeConnection.NameOf(switchTo.Value);
        return ActionResult.Failure(ErrorCode.ReshadeConflict, string.Format(RenameMessage, from, to, putBack ? PutBackDone : PutBackFailed));
    }

    // The profile with the asked display, window mode and ReShade wish, once it is written; null when it could not be written.
    private static Profile? WriteProfile(Profile profile, GraphicsArguments arguments)
    {
        Profile changed = profile with
        {
            Display = DisplayRules.Changed(profile.Display, arguments.Width, arguments.Height, arguments.Windowed), Reshade = arguments.Reshade ?? profile.Reshade,
        };
        return ProfileStoreConnection.WriteProfile(changed) ? changed : null;
    }

    // gameplay-set: INVALID_ARGUMENT for anything but one switch with its value or one mode; then under the save guards (OPERATION_IN_PROGRESS while a
    // Play session or a save write runs): FLAGS_UNSUPPORTED while the game folder's patch cannot switch, PROFILE_NOT_FOUND, INVALID_ARGUMENT for a key
    // outside the catalogue or an unknown mode. Only the profile's profile.json changes (the full map written); Play writes eeh_flags.json from it.
    // {"options": LaunchOptions} of that profile.
    public static ActionResult SetGameplay(GameplayArguments arguments, SaveLocation? location = null)
    {
        if (FlagFileRules.GameplayArgumentProblem(arguments.Key, arguments.On, arguments.Mode) is { } invalid)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, invalid);
        }
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, () => false, null, null);
        return context is null ? failure! : SaveWriteActions.Guarded(context, false, false, "gameplay-set", _ => ApplyGameplay(install, arguments));
    }

    private static ActionResult ApplyGameplay(Install install, GameplayArguments arguments)
    {
        FlagCatalogue? catalogue = FlagFileActions.Catalogue();
        if (FlagsActions.RefusalOf(install, catalogue) is { } refused)
        {
            return refused;
        }
        (Profile? profile, ActionResult? notFound) = FlagsActions.ProfileOf(arguments.ProfileId);
        if (profile is null)
        {
            return notFound!;
        }
        IReadOnlyDictionary<string, bool> effective = FlagFileRules.Effective(profile.Flags, catalogue!);
        IReadOnlyDictionary<string, bool>? changed = arguments.Mode is { } mode
            ? FlagFileRules.WithMode(effective, catalogue!, mode) : FlagFileRules.WithSwitch(effective, catalogue!, arguments.Key!, arguments.On!.Value);
        if (changed is null)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, FlagFileRules.UnknownSwitch(arguments.Mode ?? arguments.Key!));
        }
        // Phase 6, "Faithful means none" (user, 2026-12-12): choosing Faithful also switches off every enabled gameplay_modification mod.
        IReadOnlyList<ProfileMod> mods = arguments.Mode == FlagFileRules.FaithfulMode ? ModOrderRules.WithoutGameplayModifications(profile.Mods, ModStoreActions.Installed()) : profile.Mods;
        Profile written = profile with { Flags = changed, Mods = mods };
        DataFolderConnection.AppendLogLine($"LaunchOptionsActions.SetGameplay: {profile.Id}: {(arguments.Mode is null ? $"{arguments.Key} {(arguments.On!.Value ? "on" : "off")}" : $"mode {arguments.Mode}")}");
        return ProfileStoreConnection.WriteProfile(written) ? Success(install, written) : ProfileFailure(profile);
    }

    private static ActionResult ProfileFailure(Profile profile) => ActionResult.Failure(ErrorCode.Internal, string.Format(ProfileMessage, profile.Id));

    private static ActionResult Success(Install install, Profile profile)
    {
        return ActionResult.Success(new Dictionary<string, object?> { [OptionsKey] = OptionsOf(install, profile) });
    }
    internal static ReshadeState ReshadeStateOf(string installFolder)
    {
        (bool enabled, bool disabled) = ReshadeConnection.Files(installFolder);
        return ReshadeRules.StateOf(enabled, disabled);
    }

    // Play's ReShade step: the profile's wish applied when ReShade is on or off (never refused: not installed or a conflict stays as it is and is logged);
    // no wish (null, a profile whose switch was never chosen) leaves the folder as found. Returns the state the game starts with. The caller holds the
    // install's lock.
    internal static ReshadeState ApplyReshadeWish(string installFolder, bool? wantOn)
    {
        ReshadeState state = ReshadeStateOf(installFolder);
        bool? switchTo = wantOn is bool wish ? ReshadeRules.SwitchTo(state, wish) : null;
        bool switched = switchTo is not null && SwitchReshade(installFolder, switchTo.Value);
        ReshadeState after = switchTo is null ? state : ReshadeStateOf(installFolder);
        DataFolderConnection.AppendLogLine($"LaunchOptionsActions.ApplyReshadeWish: {installFolder}: {state}, wish {(wantOn is null ? "none (left as found)" : wantOn.Value ? "on" : "off")}: {(switchTo is null ? "nothing to rename" : switched ? "renamed" : "rename FAILED")}, now {after}");
        return after;
    }

    // One rename of the ReShade DLL (toOn: d3d9.dll.eeh-disabled to d3d9.dll): its copy kept first in backups\reshade (no rename without it), the rename
    // (never over a file), the hash checked after.
    private static bool SwitchReshade(string installFolder, bool toOn)
    {
        if (!ReshadeConnection.KeepCopy(installFolder, !toOn, out string? sha256) || !ReshadeConnection.Rename(installFolder, toOn))
        {
            return false;
        }
        string? after = ReshadeConnection.Sha256Of(installFolder, toOn);
        bool same = after is not null && string.Equals(after, sha256, StringComparison.OrdinalIgnoreCase);
        DataFolderConnection.AppendLogLine($"LaunchOptionsActions.SwitchReshade: {ReshadeConnection.NameOf(!toOn)} -> {ReshadeConnection.NameOf(toOn)}: hash {(same ? "checked" : "DIFFERS")}");
        return same;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs, launcher/Core/Actions/PlayActions.cs and the Gameplay and graphics screen)
}
