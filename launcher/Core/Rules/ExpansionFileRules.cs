// FILE: launcher/Core/Rules/ExpansionFileRules.cs
// WHAT: OBB (APK expansion file) names (BUILD_PROMPT 5.1.1): takes "(main|patch).<version code>.<package>.obb" apart, rebuilds the canonical stored name from the parts, and names the main OBB a build expects. Pure: names only.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ExpansionFileName.cs, launcher/Core/Shapes/AndroidFileRole.cs
// EDIT HERE: the name pattern is the constant in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ExpansionFileRules
{
    private const string MainPrefix = "main";
    private const string PatchPrefix = "patch";
    private const string Extension = ".obb";
    private static readonly Regex NamePattern = new(
        @"^(?<kind>main|patch)\.(?<code>[0-9]{1,10})\.(?<package>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)+)\.obb$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The parts of an OBB file name (no folder), or null when it does not have the form. "main", "patch" and ".obb" are matched with case ignored;
    // the package is kept as written; the version code must be a whole number above 0 that fits an int.
    public static ExpansionFileName? Parse(string fileName)
    {
        string lowered = LowerFixedParts(fileName);
        Match match = NamePattern.Match(lowered);
        if (!match.Success || !int.TryParse(match.Groups["code"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int code) || code <= 0)
        {
            return null;
        }
        AndroidFileRole role = match.Groups["kind"].Value == MainPrefix ? AndroidFileRole.MainObb : AndroidFileRole.PatchObb;
        return new ExpansionFileName(role, code, match.Groups["package"].Value);
    }

    // "main." / "patch." at the start and ".obb" at the end in lower case, the middle untouched, so the package keeps its case.
    private static string LowerFixedParts(string fileName)
    {
        string name = fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? fileName[..^Extension.Length] + Extension : fileName;
        foreach (string prefix in new[] { MainPrefix, PatchPrefix })
        {
            if (name.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase))
            {
                return prefix + name[prefix.Length..];
            }
        }
        return name;
    }

    // The canonical stored name: main.<version code>.<package>.obb or patch.<version code>.<package>.obb.
    public static string StoredName(ExpansionFileName name)
    {
        string prefix = name.Role == AndroidFileRole.PatchObb ? PatchPrefix : MainPrefix;
        return string.Create(CultureInfo.InvariantCulture, $"{prefix}.{name.VersionCode}.{name.Package}{Extension}");
    }

    // The main OBB name a build of that version code and package expects (for the main_obb_missing sentence).
    public static string ExpectedMainName(int versionCode, string package)
    {
        return StoredName(new ExpansionFileName(AndroidFileRole.MainObb, versionCode, package));
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/AndroidPairingRules.cs and the Android actions)
}
