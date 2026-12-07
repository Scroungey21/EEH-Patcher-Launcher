// FILE: launcher/App/Screens/GameplayWording.cs
// WHAT: The pure sentences of the Gameplay and graphics screen (BUILD_PROMPT 5.5): the mode words and lines, the ISS-005 note, each row's line (built in, optional), the ReShade line per state, the Display texts (sizes, window modes, the launch arguments) and the result lines of a graphics change.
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
    public const string LockedLead = "Some changes are still built into the patch.";
    public const string LockedText = "The ones marked locked cannot be turned off yet, so faithful mode is not fully faithful today. Tracked as ISS-005.";
    public const string LockedBadge = "Locked on";
    public const string OptionalHelp = "Switch arrives with runtime flags (ISS-005)";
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
    public static string ModeWords(GameplayMode mode) => mode == GameplayMode.Faithful ? FaithfulWords : CustomWords;

    public static string ModeLine(GameplayMode mode) => mode == GameplayMode.Faithful ? FaithfulLine : CustomLine;

    // The concept's row line: "<patch>, built in" for a locked change, "<patch>, optional" for one the profile may switch (ISS-005 until Phase 5).
    public static string EntryLine(GameplayEntry entry) => entry.Locked ? $"{entry.Patch}, built in" : $"{entry.Patch}, optional. {OptionalHelp}";

    public static string ReshadeLine(ReshadeState state) => state switch
    {
        ReshadeState.NotInstalled => NotInstalledLine,
        ReshadeState.Conflict => ConflictLine,
        _ => ReshadeHelp,
    };

    public static string SizeText(DisplayResolution size) => string.Create(CultureInfo.InvariantCulture, $"{size.Width} x {size.Height}");

    public static string ArgumentsLine(IReadOnlyList<string> arguments) => string.Format(CultureInfo.InvariantCulture, ArgumentsText, string.Join(' ', arguments));

    // The status line after a change: the ReShade sentence for a switch, the saved sentence for a display change, the refusal's own message otherwise.
    public static string Outcome(ActionResult result, bool? reshade) =>
        !result.Ok ? result.Error?.Message ?? NoResult : reshade is bool on ? on ? ReshadeOnLine : ReshadeOffLine : SavedLine;

    public static string StoppedSentence(string problem) => $"The change stopped: {problem}";

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/GameplayScreen.axaml.cs and the stage, launcher/App/MainWindow.axaml.cs, call these)
}
