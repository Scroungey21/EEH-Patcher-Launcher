// FILE: launcher/Core/Rules/ReshadeRules.cs
// WHAT: Pure decisions of the ReShade switch (BUILD_PROMPT 5.5; restoration/tools/eeh/game.py set_reshade): the state from which of d3d9.dll and d3d9.dll.eeh-disabled exist, the one rename a wish needs (never an overwrite; as a direction, the file names live only in launcher/Core/Connections/ReshadeConnection.cs), and the refusal of an explicit switch when ReShade is not installed or both files exist.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ReshadeState.cs
// EDIT HERE: the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ReshadeRules
{
    private const string NotInstalledMessage = "ReShade is not installed in this game folder (there is neither d3d9.dll nor d3d9.dll.eeh-disabled). Nothing was changed.";
    private const string ConflictMessage = "The game folder holds both d3d9.dll and d3d9.dll.eeh-disabled, so the launcher renames neither. Remove or move one of them, then try again. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ReshadeState StateOf(bool enabledFileExists, bool disabledFileExists)
    {
        return (enabledFileExists, disabledFileExists) switch
        {
            (true, false) => ReshadeState.On,
            (false, true) => ReshadeState.Off,
            (true, true) => ReshadeState.Conflict,
            _ => ReshadeState.NotInstalled,
        };
    }

    // The rename that makes state match the wish: true renames d3d9.dll.eeh-disabled to d3d9.dll (on), false d3d9.dll to d3d9.dll.eeh-disabled (off);
    // null when nothing is to be done (already so, not installed, or a conflict).
    public static bool? SwitchTo(ReshadeState state, bool wantOn)
    {
        return (state, wantOn) switch
        {
            (ReshadeState.On, false) => false,
            (ReshadeState.Off, true) => true,
            _ => null,
        };
    }

    // The refusal of an explicit switch: RESHADE_NOT_INSTALLED or RESHADE_CONFLICT; null for on and off.
    public static (ErrorCode Code, string Message)? Refusal(ReshadeState state)
    {
        return state switch
        {
            ReshadeState.NotInstalled => (ErrorCode.ReshadeNotInstalled, NotInstalledMessage),
            ReshadeState.Conflict => (ErrorCode.ReshadeConflict, ConflictMessage),
            _ => null,
        };
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/LaunchOptionsActions.cs and launcher/Tests/Rules/ReshadeRulesTests.cs)
}
