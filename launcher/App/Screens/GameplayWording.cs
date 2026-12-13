// FILE: launcher/App/Screens/GameplayWording.cs
// WHAT: The pure sentences of the Gameplay and graphics screen (BUILD_PROMPT 5.5, Phase 5): the mode words and lines, what faithful mode still does differently, the note shown while the patch cannot switch, each row's line and switch help (built in, or optional; the unlock-all switch says how the unreleased heroes are earned when it is off, the skip-tutorial switch how it meets the skip_tutorial.flag marker), the ReShade line per state, the Display texts (sizes, window modes, the launch arguments) and the result lines of a graphics or gameplay change.
// ROLE: Screens
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/ReshadeState.cs
// EDIT HERE: the concept's texts are the constants in SETUP (launcher/concept/launcher-concept.html, #screen-tuning and renderTuning).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class GameplayWording
{
    public const string FaithfulKey = "faithful";
    public const string CustomKey = "custom";
    public const string FaithfulWords = "Faithful restoration";
    public const string CustomWords = "Custom";
    public const string FaithfulLine = "The game as it shipped, only made to work offline";
    public const string CustomLine = "Pick the changes you want, per profile";
    public const string LockedLead = "These changes are locked on.";
    public const string LockedHelp = "This patch cannot switch changes; see the note above the lists.";
    public const string LockedBadge = "Locked on";
    public const string SwitchHelp = "Stored in the active profile; Play applies it.";
    // Next to the unlock-all switch (Phase 5): when it is off, the three heroes the game never released (not paid content) are earned in play.
    public const string UnlockAllLine = "Off: the three unreleased heroes are earned in play: the Monk at Desert level 14, the Duelist at Swamp level 23, the Engineer at Winter level 32. On: every hero from the start.";
    // Under the mode in faithful mode: what the faithful restoration still does differently from the original game (restoration/docs/ISSUES.md lists them
    // as known differences). In faithful mode All heroes available is off, so the earn route applies.
    public const string FaithfulNote = "Still not quite the original: the Wizard joins at the start as offline play always gave it, companions get 30% of the leader's real experience (the restored party fix), the three unreleased heroes are earned by clearing areas, and the resource shop buys nothing (the original's real-money purchase is never started).";
    // Next to the skip-tutorial switch: Play always writes it, so the skip_tutorial.flag marker counts only for a start with no switch file.
    public const string SkipTutorialLine = "Play writes this switch into the game folder; the skip_tutorial.flag marker counts only when the game starts without that file.";
    public const string GameplaySavingLine = "Saving the change in the profile";
    // Phase 6, Faithful means none (H1): choosing Faithful while gameplay-changing mods are on asks first, then switches them off in the profile.
    public const string FaithfulModsTitle = "Switch off gameplay mods?";
    public const string FaithfulModsConfirm = "Switch off and use Faithful";
    public const string GameplaySavedLine = "Saved in the active profile. Play writes it into the game folder next time.";
    public const string NothingTitle = "Nothing listed";
    public const string NothingLine = "This game folder has no restoration/data/patch_classes.json entries of this kind.";
    public const string ReshadeHelp = "Can delay quitting while effects compile (ISS-015)";
    public const string NotInstalledLine = "Not installed in this game folder (no d3d9.dll)";
    public const string ConflictLine = "Both d3d9.dll and d3d9.dll.eeh-disabled are in the game folder; remove one by hand";
    public const string Windowed = "Windowed";
    public const string Fullscreen = "Fullscreen";
    public const string NoInstallLine = "Choose the game folder in Game files to see the launch options.";
    public const string SavingLine = "Saving the display options";
    public const string SwitchingLine = "Switching ReShade";
    public const string SavedLine = "Saved in the active profile. Play uses it next time.";
    public const string ReshadeOnLine = "ReShade is on (d3d9.dll is in the game folder).";
    public const string ReshadeOffLine = "ReShade is off (d3d9.dll was renamed to d3d9.dll.eeh-disabled).";
    public const string NoResult = "The change returned no result.";
    private const string ArgumentsText = "Applied as launch arguments: {0}";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Phase 6, Faithful means none (H1): the sheet's body naming the gameplay mods that are switched off.
    public static string FaithfulModsBody(IReadOnlyList<string> names) =>
        $"Faithful restoration means no mod changes the gameplay. {string.Join(", ", names)} {(names.Count == 1 ? "is" : "are")} switched off in this profile; the next Play or Apply now puts the original files back.";

    public static string ModeWords(GameplayMode mode) => mode == GameplayMode.Faithful ? FaithfulWords : CustomWords;

    public static string ModeLine(GameplayMode mode) => mode == GameplayMode.Faithful ? FaithfulLine : CustomLine;

    // The concept's row line: "<patch>, built in" for a locked change, "<patch>, optional" for a switch; the unlock-all switch says the unreleased
    // heroes' route instead and the skip-tutorial switch how it meets the skip_tutorial.flag marker.
    public static string EntryLine(GameplayEntry entry, string unlockAllKey, string skipTutorialKey)
    {
        return entry.Locked ? $"{entry.Patch}, built in" : entry.Patch == unlockAllKey ? UnlockAllLine : entry.Patch == skipTutorialKey ? SkipTutorialLine : $"{entry.Patch}, optional";
    }

    // A switch's help for a screen reader: the row's own line (so the earn route and the marker note reach it too), then where the choice is kept.
    public static string SwitchHelpOf(GameplayEntry entry, string unlockAllKey, string skipTutorialKey) =>
        entry.Locked ? LockedHelp : $"{EntryLine(entry, unlockAllKey, skipTutorialKey)} {SwitchHelp}";

    public static string ReshadeLine(ReshadeState state) => state switch
    {
        ReshadeState.NotInstalled => NotInstalledLine,
        ReshadeState.Conflict => ConflictLine,
        _ => ReshadeHelp,
    };

    public static string SizeText(DisplayResolution size) => string.Create(CultureInfo.InvariantCulture, $"{size.Width} x {size.Height}");

    public static string ArgumentsLine(IReadOnlyList<string> arguments) => string.Format(CultureInfo.InvariantCulture, ArgumentsText, string.Join(' ', arguments));

    // The status line after a gameplay change: the saved sentence, or the refusal's own message.
    public static string GameplayOutcome(ActionResult result) => result.Ok ? GameplaySavedLine : result.Error?.Message ?? NoResult;

    // The status line after a graphics change: the ReShade sentence for a switch, the saved sentence for a display change, the refusal's own message otherwise.
    public static string Outcome(ActionResult result, bool? reshade) =>
        !result.Ok ? result.Error?.Message ?? NoResult : reshade is bool on ? on ? ReshadeOnLine : ReshadeOffLine : SavedLine;

    public static string StoppedSentence(string problem) => $"The change stopped: {problem}";

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/GameplayScreen.axaml.cs and the stage, launcher/App/MainWindow.axaml.cs, call these)
}
