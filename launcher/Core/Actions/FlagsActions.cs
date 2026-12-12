// FILE: launcher/Core/Actions/FlagsActions.cs
// WHAT: The runtime-switch action group (Phase 5, BUILD_PROMPT 7.7; CLI flag-file and flags-write): whether a game folder's patch can switch (the capability guard) and the refusal while it cannot, the exact eeh_flags.json content of a profile or a preset (read only), and the active profile's file written into a game folder on request (the harness's deploy write, under the save guards and the install's lock). The catalogue read and the file's write and delete are the low half, launcher/Core/Actions/FlagFileActions.cs.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/FlagFileArguments.cs, launcher/Core/Shapes/FlagFileContent.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstallArguments.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Rules/FlagFileRules.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Actions/FlagFileActions.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/PatchWriteActions.cs, launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Actions/SaveWriteActions.cs
// EDIT HERE: the sentences are the constants in SETUP; the write itself is FlagFileActions.WriteFile.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class FlagsActions
{
    public const string FlagFileKey = "flagFile";
    public const string UnlockAllKey = FlagFileRules.UnlockAllKey;
    public const string SkipTutorialKey = FlagFileRules.SkipTutorialKey;
    private const string ProfileSource = "profile:";
    private const string PresetSource = "preset:";
    private const string NoCatalogueMessage = "This launcher ships no switch catalogue (Patcher\\flags.json), so it has no switch file to give.";
    private const string NotFoundMessage = "There is no profile with the id {0}.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The capability guard for a game folder now: null when the switches work, else why not.
    internal static string? SupportProblemOf(Install install, FlagCatalogue? catalogue) => FlagFileRules.SupportProblem(catalogue, PatchActions.StatusOf(install));

    // gameplay-set's and flags-write's refusal while the game folder's patch cannot switch (FLAGS_UNSUPPORTED with the guard's reason); null when it can.
    internal static ActionResult? RefusalOf(Install install, FlagCatalogue? catalogue)
    {
        if (SupportProblemOf(install, catalogue) is not { } problem)
        {
            return null;
        }
        var refused = FlagFileRules.SwitchRefusal(problem);
        return ActionResult.Failure(refused.Code, refused.Message);
    }

    // flag-file: {"flagFile": FlagFileContent} for a profile (its id, or the active one with neither argument) or a preset. Reads only (adoption of "Main"
    // as launch-options does). INVALID_ARGUMENT, PROFILE_NOT_FOUND, FLAGS_UNSUPPORTED without a catalogue.
    public static ActionResult ReadContent(FlagFileArguments arguments)
    {
        if (FlagFileRules.FlagFileArgumentProblem(arguments.ProfileId, arguments.Preset) is { } problem)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, problem);
        }
        if (FlagFileActions.Catalogue() is not { } catalogue)
        {
            return ActionResult.Failure(ErrorCode.FlagsUnsupported, NoCatalogueMessage);
        }
        if (arguments.Preset is { } preset)
        {
            return FlagFileRules.Preset(preset, catalogue) is { } flags
                ? ContentResult(PresetSource + preset, flags, catalogue)
                : ActionResult.Failure(ErrorCode.InvalidArgument, FlagFileRules.UnknownPreset(preset));
        }
        ProfileStoreActions.TryAdopt();
        (Profile? profile, ActionResult? failure) = ProfileOf(arguments.ProfileId);
        return profile is null ? failure! : ContentResult(ProfileSource + profile.Id, FlagFileRules.Effective(profile.Flags, catalogue), catalogue);
    }

    // A profile by id, or the active one when id is null; or PROFILE_NOT_FOUND.
    internal static (Profile? Profile, ActionResult? Failure) ProfileOf(string? id)
    {
        IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
        Profile? profile = ProfileStoreActions.Find(profiles, id ?? ProfileStoreActions.ActiveId(profiles));
        if (profile is not null)
        {
            return (profile, null);
        }
        return (null, id is null ? ProfileStoreActions.NoActiveProfileFailure() : ActionResult.Failure(ErrorCode.ProfileNotFound, string.Format(NotFoundMessage, id)));
    }

    private static ActionResult ContentResult(string source, IReadOnlyDictionary<string, bool> flags, FlagCatalogue catalogue)
    {
        string text = FlagFileRules.TextOf(flags, catalogue);
        var content = new FlagFileContent(source, flags, text, FlagFileRules.Sha256Of(FlagFileRules.BytesOf(text)));
        return ActionResult.Success(new Dictionary<string, object?> { [FlagFileKey] = content });
    }

    // flags-write: the active profile's eeh_flags.json written into the game folder now, exactly as Play writes it (the harness's deploy write:
    // the real deploy ends with Main's all-on file). Under the save guards (OPERATION_IN_PROGRESS while a Play session or a save write runs), then GAME_RUNNING for that folder, the install's lock,
    // FLAGS_UNSUPPORTED while the patch cannot switch, FLAGS_WRITE_FAILED. {"flagFile": FlagFileContent} of what is in the file.
    public static ActionResult WriteActive(InstallArguments arguments, SaveLocation? location = null, Func<string, bool>? gameRunningFrom = null)
    {
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, () => false, null, null);
        Func<string, bool> running = gameRunningFrom ?? (folder => GameProcessConnection.IsRunningFrom(folder));
        return context is null ? failure! : SaveWriteActions.Guarded(context, false, false, "flags-write", _ => WriteLocked(install, running));
    }

    private static ActionResult WriteLocked(Install install, Func<string, bool> gameRunningFrom)
    {
        if (gameRunningFrom(install.Folder))
        {
            return PatchWriteActions.GameRunningFailure(install);
        }
        using IDisposable? held = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(install.Folder));
        if (held is null)
        {
            return ActionResult.Failure(ErrorCode.OperationInProgress, PatchWriteActions.InstallBusyMessage);
        }
        FlagCatalogue? catalogue = FlagFileActions.Catalogue();
        if (RefusalOf(install, catalogue) is { } refused)
        {
            return refused;
        }
        (Profile? profile, ActionResult? failure) = ProfileOf(null);
        if (profile is null)
        {
            return failure!;
        }
        IReadOnlyDictionary<string, bool> flags = FlagFileRules.Effective(profile.Flags, catalogue!);
        string? writeProblem = FlagFileActions.WriteFile(install.Folder, flags, catalogue!);
        return writeProblem is null ? ContentResult(ProfileSource + profile.Id, flags, catalogue!) : ActionResult.Failure(ErrorCode.FlagsWriteFailed, writeProblem);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and launcher/Core/Actions/LaunchOptionsActions.cs; its key constants by launcher/App/Screens/GameplayScreen.axaml.cs)
}
