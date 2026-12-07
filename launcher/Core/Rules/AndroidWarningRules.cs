// FILE: launcher/Core/Rules/AndroidWarningRules.cs
// WHAT: The plain sentences of the Android import's warnings (BUILD_PROMPT 5.1.1 "each shown in plain words"): no main OBB, an OBB of another version code, an OBB folder adb could not read, and files a scan left out. Warnings are kept in build.json; they never refuse an import. Pure.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/AndroidWarningKind.cs, launcher/Core/Rules/ExpansionFileRules.cs
// EDIT HERE: the sentences and the cap on named files are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class AndroidWarningRules
{
    public const int NamedFilesCap = 10;
    private const string MainMissing = "There is no main OBB ({0}): the game cannot load its data without it.";
    private const string VersionMismatch = "{0} is for version code {1}, the APK is {2}; the game may not find it.";
    private const string Unreadable = "The phone did not let adb read /sdcard/Android/obb/com.gamevil.elements/ ({0}); add the OBB file another way.";
    private const string Ignored = "Left out: {0} (not part of this build).";
    private const string AndMore = "{0} and {1} more";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static AndroidWarning MainObbMissing(int versionCode, string package)
    {
        return new AndroidWarning(AndroidWarningKind.MainObbMissing, Format(MainMissing, ExpansionFileRules.ExpectedMainName(versionCode, package)));
    }

    public static AndroidWarning ObbVersionMismatch(string obbName, int obbVersionCode, int apkVersionCode)
    {
        return new AndroidWarning(AndroidWarningKind.ObbVersionMismatch, Format(VersionMismatch, obbName, obbVersionCode, apkVersionCode));
    }

    public static AndroidWarning ObbUnreadable(string reason)
    {
        return new AndroidWarning(AndroidWarningKind.ObbUnreadable, Format(Unreadable, reason));
    }

    // The left-out files by name, sorted, at most NamedFilesCap named, then "and N more".
    public static AndroidWarning FilesIgnored(IEnumerable<string> names)
    {
        return new AndroidWarning(AndroidWarningKind.FilesIgnored, Format(Ignored, NameList(names)));
    }

    public static string NameList(IEnumerable<string> names)
    {
        List<string> sorted = names.Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ToList();
        string shown = string.Join(", ", sorted.Take(NamedFilesCap));
        return sorted.Count > NamedFilesCap ? Format(AndMore, shown, sorted.Count - NamedFilesCap) : shown;
    }

    private static string Format(string template, params object[] values) => string.Format(CultureInfo.InvariantCulture, template, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/AndroidPairingRules.cs)
}
