// FILE: launcher/App/Screens/ModsWording.cs
// WHAT: Every sentence of the Mods screen's Installed view (BUILD_PROMPT 5.4, Phase 6), as constants and pure functions: the view hints, a row's badges (kind, platforms, the BUILD_PROMPT 5.5 class) and its controls' names, the keyboard move line, the load-order toast, the session help, the Apply group's titles, lines, steps and results, the damaged and set-aside rows, the record questions (critique C2), install from ZIP and uninstall.
// ROLE: Screens
// TALKS TO: launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModClass.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModListState.cs, launcher/Core/Shapes/ModOperationResult.cs, launcher/Core/Shapes/DisplacedGroup.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Actions/ModsActions.cs, launcher/Core/Actions/ModResolveActions.cs, launcher/Core/Shapes/ModRecordChoice.cs, launcher/Core/Shapes/ModResolveChoice.cs
// EDIT HERE: the concept's texts (launcher/concept/launcher-concept.html, #screen-mods and renderMods) and plan D.7's are the constants; the Browse view's sentences are launcher/App/Screens/ModsBrowseWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class ModsWording
{
    public const string InstalledKey = "installed";
    public const string BrowseKey = "browse";
    public const string InstalledHint = "Applied at the next Play and kept until switched off. Later mods win; drag to reorder.";
    public const string BrowseHint = "Mods listed by the repository indexes you add";
    public const string NothingTitle = "No mods installed";
    public const string UnreadTitle = "The mods could not be read";
    public const string NothingLine = "Drop a mod ZIP below or choose a file. A new mod starts switched off.";
    public const string NoInstallLine = "Choose the game folder in Game files to see your mods.";
    public const string OrderSavedToast = "Load order saved";
    public const string SessionHelp = "The game is running: switches, order and Remove wait until it closes.";
    public const string NoResult = "The mods action returned no result.";
    public const string RemoveLabel = "Remove";
    // The Apply group (plan D.7).
    public const string AppliedTitle = "Applied in the game folder";
    public const string StaleTitle = "Changes wait for the next Play";
    public const string NoneTitle = "No mods applied";
    public const string NoneLine = "The game folder holds its own files. Enabled mods are applied at the next Play.";
    public const string StaleLine = "Play applies them before the game starts, or apply them now.";
    public const string ApplyLabel = "Apply now";
    public const string ApplyName = "Apply mods now";
    public const string AppliedToast = "Mods applied";
    public const string DamagedLine = "Changed outside the launcher; Play waits until you choose";
    public const string RedeployLabel = "Redeploy";
    public const string KeepLabel = "Keep";
    public const string GameOwnPurgeNote = " Some of them were the game's own files, so this may be their only copy.";
    public const string UnfinishedLine = "An earlier mod operation did not finish; Apply now finishes it first.";
    public const string SetAsideTitle = "Set-aside files";
    public const string RestoreLabel = "Restore";
    public const string PurgeLabel = "Remove for good";
    public const string PurgeConfirm = "Remove for good";
    public const string RestoredLine = "The set-aside files are back in the game folder; what they replaced is set aside in turn.";
    public const string RestoredToast = "Files restored";
    public const string PurgedToast = "Set-aside files removed";
    // The record questions (critique C2).
    public const string MismatchTitle = "The mods record belongs to another game folder";
    public const string InvalidTitle = "The mods record cannot be read";
    public const string AdoptLabel = "Use it here";
    public const string SetAsideLabel = "Set it aside";
    public const string RebuildLabel = "Rebuild";
    public const string AdoptBody = "The record is bound to this game folder, which works only when every file it names here is the mod's or its original.";
    public const string SetAsideBody = "The record and the originals it names are kept in the data folder; the mods start again from this folder's files.";
    public const string RebuildBody = "A new record is made from this folder's files: a file holding an installed mod's bytes is that mod's again.";
    public const string RecordDoneLine = "The mods record is settled.";
    // Install from ZIP and uninstall.
    public const string DropLead = "Drop a mod ZIP here";
    public const string DropOr = " or ";
    public const string ChooseLabel = "choose a file";
    public const string ChooseName = "Choose a mod ZIP file";
    public const string NotZipLine = "Only a .zip file can be installed.";
    public const string CheckingManifestLine = "Checking eeh-mod.json";
    public const string CheckingRulesLine = "Checking dependencies and conflicts";
    public const string InstalledLine = "Installed, switched off until you enable it";
    public const string ReplaceConfirm = "Replace";
    public const string ReplaceBody = "The installed version leaves the mod store; its place in the order and its switch stay.";
    public const string UninstallBody = "Its files leave the mod store and every profile's list. Game files it placed go back to their originals at the next Play or Apply now.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string KindText(ModKind? kind) => kind switch
    {
        ModKind.Textures => "Textures",
        ModKind.Assets => "Assets",
        ModKind.ReshadePreset => "ReShade preset",
        ModKind.Config => "Config",
        ModKind.IlPatch => "Code",
        _ => "Unknown kind",
    };

    public static string PlatformText(ModPlatform platform) => platform == ModPlatform.Android ? "Android" : "Windows";

    // BUILD_PROMPT 5.5's words for the three classes (critique M1).
    public static string ClassText(ModClass? kind) => kind switch
    {
        ModClass.GameplayModification => "Gameplay change",
        ModClass.Comfort => "Comfort",
        ModClass.OptionalEnhancement => "Enhancement",
        _ => string.Empty,
    };

    public static string GripName(string name) => $"Reorder {name}. Use arrow keys";

    public static string SwitchName(string name) => $"Enable {name}";

    public static string RemoveName(string name) => $"Remove {name}";

    public static string MovedLine(string name, int position, int total) => string.Create(CultureInfo.InvariantCulture, $"{name} moved to position {position} of {total}");

    public static string StateTitle(ModListState state, int damaged) => state switch
    {
        ModListState.Applied => AppliedTitle,
        ModListState.Stale => StaleTitle,
        ModListState.Damaged => string.Create(CultureInfo.InvariantCulture, $"{damaged} game {(damaged == 1 ? "file" : "files")} changed outside the launcher"),
        _ => NoneTitle,
    };

    // owned: the record's files holding a mod's bytes; kept: the files the user chose to keep as changed (Keep), which the mods no longer own.
    public static string StateLine(ModListState state, int owned, int kept = 0) => state switch
    {
        ModListState.Applied when owned == 0 && kept > 0 => string.Create(CultureInfo.InvariantCulture,
            $"No game file is the mods' own; {kept} {(kept == 1 ? "is kept as you changed it and its original stays" : "are kept as you changed them and their originals stay")} backed up."),
        ModListState.Applied when kept > 0 => string.Create(CultureInfo.InvariantCulture,
            $"{owned} game {(owned == 1 ? "file is" : "files are")} the mods' own and {kept} {(kept == 1 ? "is" : "are")} kept as you changed {(kept == 1 ? "it" : "them")}; the files they replaced are backed up."),
        ModListState.Applied => string.Create(CultureInfo.InvariantCulture, $"{owned} game {(owned == 1 ? "file is" : "files are")} the mods' own; the files they replaced are backed up."),
        ModListState.Stale => StaleLine,
        ModListState.Damaged => "Choose Redeploy or Keep for each file below; Play and Apply now wait until then.",
        _ => NoneLine,
    };

    // The Apply group's progress line for each step of mod-apply (the step names are ModApplyActions' copies of the core's).
    public static string StepSentence(ProgressLine line) => line.Step switch
    {
        ModApplyActions.CheckingModsStep => "Checking your mods",
        ModApplyActions.ApplyingModsStep when line.Total > 0 => string.Create(CultureInfo.InvariantCulture, $"Applying your mods ({line.Done} of {line.Total} files)"),
        ModApplyActions.ApplyingModsStep => "Applying your mods",
        ModsActions.ReadingStep => CheckingManifestLine,
        ModsActions.ExtractingStep => "Unpacking into the mod store",
        _ => "Working",
    };

    public static string AppliedLine(int mods, int files, ModOperationResult operation) => operation.Complete
        ? string.Create(CultureInfo.InvariantCulture, $"Applied: {mods} {(mods == 1 ? "mod" : "mods")}, {files} game {(files == 1 ? "file" : "files")}. The replaced files are backed up.")
        : string.Create(CultureInfo.InvariantCulture, $"Applied, except {operation.Damaged.Count} {(operation.Damaged.Count == 1 ? "file" : "files")} changed outside the launcher: choose Redeploy or Keep for each.");

    public static string DamagedOwnerLine(string name, string version) => $"{name} {version}. {DamagedLine}";

    public static string RedeployName(string path) => $"Redeploy {path}";

    public static string KeepName(string path) => $"Keep {path} as it is";

    public static string ResolvedLine(string path, ModResolveChoice choice) => choice == ModResolveChoice.Redeploy
        ? $"{path} holds the mod's file again; the changed copy is set aside."
        : $"{path} stays as it is now; the mods no longer own it.";

    public static string GroupTitle(DisplacedGroup group) => $"Set aside {group.Stamp}";

    public static string GroupLine(DisplacedGroup group) => group.Files.Count == 0
        ? "Its list cannot be read."
        : string.Create(CultureInfo.InvariantCulture, $"{group.Files.Count} {(group.Files.Count == 1 ? "file" : "files")}: {string.Join(", ", group.Files.Take(2).Select(file => file.Path))}{(group.Files.Count > 2 ? ", ..." : string.Empty)}");

    public static string PurgeTitle(DisplacedGroup group) => $"Remove the files set aside {group.Stamp} for good?";

    // A group holding bytes that were the game's own (set aside by a restore over a path no mod owned, review finding 36) says it may be their only copy.
    public static string PurgeBody(DisplacedGroup group) => string.Create(CultureInfo.InvariantCulture,
        $"The {group.Files.Count} {(group.Files.Count == 1 ? "file" : "files")} set aside then are deleted from the launcher's data folder. This cannot be undone.")
        + (group.Files.Any(file => file.Reason == ModResolveActions.GameOwnReason) ? GameOwnPurgeNote : string.Empty);

    public static string RecordTitle(ErrorCode code) => code == ErrorCode.ModInstallMismatch ? MismatchTitle : InvalidTitle;

    public static (string Title, string Body) RecordQuestion(ModRecordChoice choice) => choice switch
    {
        ModRecordChoice.Adopt => ("Use the mods record for this game folder?", AdoptBody),
        ModRecordChoice.SetAside => ("Set the mods record aside?", SetAsideBody),
        _ => ("Rebuild the mods record from this game folder?", RebuildBody),
    };

    public static string ReadingLine(string file) => $"Reading {file}";

    public static string InstalledToast(string name) => $"{name} installed";

    public static string ReplaceTitle(string name, string? old, string version) => $"Replace {name} {old} with {version}?";

    public static string UninstallTitle(string name) => $"Remove {name}?";

    public static string RemovedToast(string name) => $"{name} removed";

    public static string StoppedSentence(string problem) => $"The operation stopped: {problem}";

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the Mods screen and its sections call these)
}
