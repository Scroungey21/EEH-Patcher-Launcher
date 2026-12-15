// FILE: launcher/Core/Actions/ModListActions.cs
// WHAT: mod-list (Phase 6, BUILD_PROMPT 5.4, 7.2): everything the Mods screen shows for one install and one profile, read only: the installed mods in the profile's load order with their problems, the record, the plan the next Apply would run (files read by size and time first, hashed only when they changed, critique L3), the state (applied, stale, none, damaged), the damaged paths, the set-aside groups, the stray originals and whether a mod operation was left unfinished. It never writes, never takes a lock and never finishes a crashed operation.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/DisplacedGroup.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ModJournal.cs, launcher/Core/Shapes/ModListArguments.cs, launcher/Core/Shapes/ModPlan.cs, launcher/Core/Shapes/ModPlanAction.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Rules/ModOrderRules.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/SemanticVersionRules.cs, launcher/Core/Connections/ModBackupConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/ModPlanActions.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Shapes/ModPlatform.cs
// EDIT HERE: the result keys are the constants in SETUP; the state is ModRecordRules.StateOf.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ModListActions
{
    public const string RestorationBuildKey = "restorationBuild";
    public const string ProfileKey = "profile";
    public const string ModsKey = "mods";
    public const string DeployedKey = "deployed";
    public const string PlanKey = "plan";
    public const string StateKey = "state";
    public const string DamagedKey = "damaged";
    public const string DisplacedKey = "displaced";
    public const string StrayOriginalsKey = "strayOriginals";
    public const string UnfinishedKey = "unfinished";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // mod-list: the keys above plus "install". Refusals: INSTALL_NOT_FOUND, PROFILE_NOT_FOUND, MOD_RECORD_INVALID (deployed.json, operation.json or the
    // originals index does not read). A record of another install is not a failure here: the plan carries MOD_INSTALL_MISMATCH as its refusal.
    public static ActionResult List(ModListArguments arguments)
    {
        if (arguments.Platform == ModPlatform.Android) return AndroidListing(arguments.ProfileId);
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        (Profile? profile, ActionResult? noProfile) = ModStoreActions.ProfileOf(arguments.ProfileId);
        if (profile is null)
        {
            return noProfile!;
        }
        (ModPlanActions.ModState? state, ActionResult? failure) = ModPlanActions.StateOf(install.Folder, profile);
        if (state is null)
        {
            return failure!;
        }
        ModPlan plan = state.Mismatch is null ? ModPlanActions.PlanOf(state, false, ModPlanActions.CheapReader(install.Folder), null) : new ModPlan([], 0, state.Mismatch);
        return ActionResult.Success(Listing(install, profile, state, plan));
    }

    private static ActionResult AndroidListing(string? profileId)
    {
        var (profile, failure) = ModStoreActions.ProfileOf(profileId);
        if (profile is null) return failure!;
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [RestorationBuildKey] = ModRules.RestorationBuild,
            [ProfileKey] = profile.Id,
            [ModsKey] = ModOrderRules.EntriesOf(profile.Mods, ModStoreActions.Installed(), ModRules.RestorationVersion()),
        });
    }

    private static Dictionary<string, object?> Listing(Install install, Profile profile, ModPlanActions.ModState state, ModPlan plan)
    {
        (ModJournal? journal, _) = ModStoreActions.ReadJournal();
        bool unfinished = journal is not null || state.Record?.Files.Any(file => file.State == DeployedState.Writing) == true;
        return new Dictionary<string, object?>
        {
            [InstallActions.InstallKey] = install,
            [RestorationBuildKey] = SemanticVersionRules.TextOf(ModRules.RestorationVersion()),
            [ProfileKey] = profile.Id,
            [ModsKey] = ModOrderRules.EntriesOf(profile.Mods, state.Installed, ModRules.RestorationVersion()),
            [DeployedKey] = state.Record,
            [PlanKey] = plan,
            [StateKey] = ModRecordRules.StateOf(plan, state.Record),
            [DamagedKey] = plan.Steps.Where(step => step.Action == ModPlanAction.Damaged).Select(step => step.Path).ToList(),
            [DisplacedKey] = DisplacedGroups(),
            [StrayOriginalsKey] = ModRecordRules.StrayOriginals(ModBackupConnection.BlobHashes(), state.Record),
            [UnfinishedKey] = unfinished,
        };
    }

    // Every set-aside group with its files, oldest first (a group whose list does not read or cannot be used shows with no files).
    public static IReadOnlyList<DisplacedGroup> DisplacedGroups()
    {
        return ModBackupConnection.DisplacedStamps().Select(stamp => new DisplacedGroup(stamp, ModStoreActions.ReadDisplacedList(stamp) ?? [])).ToList();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Mods screen, by the app)
}
