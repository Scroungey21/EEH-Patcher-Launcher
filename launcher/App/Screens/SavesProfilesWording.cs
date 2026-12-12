// FILE: launcher/App/Screens/SavesProfilesWording.cs
// WHAT: Every sentence of the Saves screen's profiles section, as constants and pure functions of the action results: the row lines and button names, the help of the Delete that is off, the deleted profiles' lines, the sheet texts of Rename, Duplicate, Delete and Remove for good, and the status line and toast of each profile operation.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/SavesWording.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/DeletedProfileEntry.cs
// EDIT HERE: the concept's words (launcher/concept/launcher-concept.html renderSaves, deleteProfile, restoreProfile) are kept as written; Rename, Duplicate and Remove for good are not in the concept (BUILD_PROMPT 5.3 asks for them) and use its vocabulary. Every function is pure (the headless tests call them directly).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class SavesProfilesWording
{
    public const string ActiveLine = "Active";
    public const string OtherLine = "Mods and settings of its own";
    // Phase 5: the bundled "Faithful" profile (seeded once with every switch off and no stored save, so its first Play is a first launch).
    public const string FaithfulLine = "The bundled faithful restoration, with a save of its own";
    public const string ActiveBadge = "Active";
    public const string SwitchFirstHelp = "Switch to another profile first";
    public const string LastProfileHelp = "The last profile cannot be deleted";
    public const string DeleteBody = "A final backup of its save, mods and settings is kept under Deleted profiles, where you can bring it back. Installed mods stay.";
    public const string DeleteConfirm = "Delete profile";
    public const string PurgeBody = "This deletes the kept backup of its save, mods and settings. It cannot be undone.";
    public const string PurgeConfirm = "Remove backup";
    public const string RenameBody = "The new name shows here and on Home. Its save, mods and settings stay as they are.";
    public const string RenameConfirm = "Rename";
    public const string DuplicateBody = "The copy gets this profile's save, mods and settings. It is not made active.";
    public const string DuplicateConfirm = "Duplicate";
    public const string NameField = "Profile name";
    public const string CreatedToast = "Profile created with a first-launch save";
    public const string DamagedHelp = "This final backup is damaged, so it cannot be restored. It can still be removed for good.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The concept's row line: "Active" for the active profile, "Mods and settings of its own" for the others; the bundled Faithful profile (found by
    // name, as the core's seed finds it) says what it is while it is not active.
    public static string RowLine(ProfileEntry profile) => profile.Active ? ActiveLine : profile.Name == ProfilesActions.FaithfulName ? FaithfulLine : OtherLine;

    // The concept's aria-label of the Delete that is off: "Delete Main: switch to another profile first".
    public static string DeleteActiveName(string name) => $"Delete {name}: switch to another profile first";

    public static string SwitchName(string name) => $"Switch to {name}";

    public static string RenameName(string name) => $"Rename {name}";

    public static string DuplicateName(string name) => $"Duplicate {name}";

    public static string DeleteName(string name) => $"Delete {name}";

    public static string DeleteTitle(string name) => $"Delete {name}?";

    public static string RenameTitle(string name) => $"Rename {name}";

    public static string DuplicateTitle(string name) => $"Duplicate {name}";

    // A deleted profile is named by the name it had (its profile.json); a kept backup whose profile.json cannot be read by its old id.
    public static string DeletedName(DeletedProfileEntry entry) => entry.Name ?? entry.ProfileId;

    // The concept's "Deleted <when>. Final backup kept.", plus why a damaged one cannot be restored.
    public static string DeletedLine(DeletedProfileEntry entry)
    {
        string line = $"Deleted {SavesWording.TimeText(entry.Deleted)}. Final backup kept.";
        return entry.Intact ? line : $"{line} Damaged: {entry.Problem}";
    }

    public static string RestoreDeletedName(string name) => $"Restore {name}";

    public static string PurgeName(string name) => $"Remove for good: the backup of {name}";

    public static string PurgeTitle(string name) => $"Remove the backup of {name} for good?";

    // The status line and toast after a profile operation that succeeded, from its result.
    public static (string Line, string? Toast) Created(ActionResult result) => ProfileOf(result) is ProfileEntry made
        ? ($"{made.Name} was created. It starts like a first launch and is not active.", CreatedToast)
        : (SavesWording.NoResult, null);

    public static (string Line, string? Toast) Renamed(ActionResult result) => ProfileOf(result) is ProfileEntry renamed
        ? ($"Renamed to {renamed.Name}. Its save, mods and settings did not change.", $"Renamed to {renamed.Name}")
        : (SavesWording.NoResult, null);

    public static (string Line, string? Toast) Duplicated(ActionResult result) => ProfileOf(result) is ProfileEntry copy
        ? ($"{copy.Name} was created as a copy, with the save copied and checked. It is not active.", $"{copy.Name} created")
        : (SavesWording.NoResult, null);

    // Switching writes the live save: the line says the profile left kept its save and that a backup was made first.
    public static (string Line, string? Toast) Switched(ActionResult result, string leftName) => ProfileOf(result) is ProfileEntry target
        ? ($"Switched to {target.Name}. The save of {leftName} is kept in its profile, and a backup of it was made first.", $"Switched to {target.Name}")
        : (SavesWording.NoResult, null);

    public static (string Line, string? Toast) Deleted(ActionResult result) =>
        result.Data?.GetValueOrDefault(ProfilesActions.DeletedKey) is DeletedProfileEntry gone
            ? ($"{DeletedName(gone)} was deleted. Its final backup was checked and is kept under Deleted profiles.", $"{DeletedName(gone)} deleted. Final backup kept.")
            : (SavesWording.NoResult, null);

    // The concept's toast "<name> restored", with the name the core chose (" (restored)" when the old one is taken).
    public static (string Line, string? Toast) Restored(ActionResult result) => ProfileOf(result) is ProfileEntry back
        ? ($"{back.Name} is back, with the save from its final backup. It is not active.", $"{back.Name} restored")
        : (SavesWording.NoResult, null);

    public static (string Line, string? Toast) Purged(string name) => ($"The kept backup of {name} was removed for good.", $"Backup of {name} removed");

    private static ProfileEntry? ProfileOf(ActionResult result) => result.Data?.GetValueOrDefault(ProfilesActions.ProfileKey) as ProfileEntry;

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/SavesProfilesSection.axaml.cs and launcher/App/Screens/SavesScreen.axaml.cs call these)
}
