// FILE: launcher/Core/Actions/ModSelectionActions.cs
// WHAT: mod-set (Phase 6, BUILD_PROMPT 5.4 "switching profile marks stale"): stores a profile's whole mods list (load order, each id on or off) in its profile.json under the save guards, refusing only what the change adds (critique M6), and changes no game file; the next Apply or Play reconciles.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ModSelectionArguments.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileMod.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Rules/ModOrderRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Actions/SaveWriteActions.cs
// EDIT HERE: the result keys and sentences are the constants in SETUP; what is refused is ModOrderRules.SelectionProblem.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ModSelectionActions
{
    public const string ProfileKey = "profile";
    public const string ModsKey = "mods";
    private const string NoListMessage = "Give the profile's whole mods list: {\"mods\": [{\"id\": \"<id>\", \"enabled\": true}]}.";
    private const string WriteMessage = "The profile {0} could not be written. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // mod-set: {"profile": id, "mods": [ModEntry]}. Refusals: INVALID_ARGUMENT (no list, an id twice), then under the save guards (OPERATION_IN_PROGRESS,
    // also during a launcher-started game) PROFILE_NOT_FOUND, MOD_NOT_FOUND (a newly enabled id that is not installed), MOD_CONFLICT, MOD_DEPENDENCY,
    // MOD_GAME_VERSION, MOD_UNSUPPORTED (only problems the stored list did not already have).
    public static ActionResult Select(ModSelectionArguments arguments, SaveLocation? location = null)
    {
        if (arguments.Mods is null || arguments.Mods.Any(row => row is null || string.IsNullOrWhiteSpace(row.Id)))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoListMessage);
        }
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, () => false, null, null);
        return context is null ? failure! : SaveWriteActions.Guarded(context, false, false, "mod-set", _ => Store(arguments.ProfileId, arguments.Mods));
    }

    private static ActionResult Store(string? profileId, IReadOnlyList<ProfileMod> requested)
    {
        (Profile? profile, ActionResult? notFound) = ModStoreActions.ProfileOf(profileId);
        if (profile is null)
        {
            return notFound!;
        }
        IReadOnlyList<InstalledMod> installed = ModStoreActions.Installed();
        ModProblem? problem = ModOrderRules.SelectionProblem(profile.Mods, requested, installed, ModRules.RestorationVersion());
        if (problem is not null)
        {
            return ActionResult.Failure(problem.Code, problem.Message);
        }
        if (!ProfileStoreConnection.WriteProfile(profile with { Mods = requested.ToList() }))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(WriteMessage, profile.Id));
        }
        DataFolderConnection.AppendLogLine($"ModSelectionActions.Select: {profile.Id}: {string.Join(", ", requested.Select(row => $"{row.Id} {(row.Enabled ? "on" : "off")}"))}");
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [ProfileKey] = profile.Id, [ModsKey] = ModOrderRules.EntriesOf(requested, installed, ModRules.RestorationVersion()),
        });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Mods screen, by the app)
}
