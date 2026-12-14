// FILE: launcher/Core/Rules/LauncherVersionRules.cs
// WHAT: The launcher's own version rule (2026-12-13, the user's syntax <full>.<major stable>.<minor><bugfix letter>): reads "0.0.3a", "v0.0.3a" (a GitHub tag) or "0.1" (0.1.0), writes it back, orders it (0.0.3 < 0.0.3a < 0.0.3b < 0.0.4 < 0.1.0: the letter is a bugfix after its minor number, unlike semver where a suffix comes before), and gives its numeric twin for .NET (the letter's place in the alphabet as a fourth number: 0.0.3a is 0.0.3.1). Pure.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/LauncherVersion.cs
// EDIT HERE: the accepted text is the pattern in SETUP; the version itself lives in launcher/Directory.Build.props.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class LauncherVersionRules
{
    public const string TagPrefix = "v";
    // Up to four digits per number; a bugfix letter only after a third number; an optional "v" (GitHub tags); "0.1" reads as 0.1.0.
    private static readonly Regex Pattern = new(@"^[vV]?(\d{1,4})\.(\d{1,4})(?:\.(\d{1,4})([a-z])?)?$", RegexOptions.CultureInvariant);
    private const string BadMessage = "\"{0}\" is not a launcher version (for example 0.0.3, 0.0.3a or v0.1.0).";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The version written in text (surrounding spaces ignored), or the sentence.
    public static (LauncherVersion? Version, string? Problem) Parse(string? text)
    {
        Match match = Pattern.Match((text ?? string.Empty).Trim());
        if (!match.Success)
        {
            return (null, string.Format(CultureInfo.InvariantCulture, BadMessage, text));
        }
        int Number(int group) => match.Groups[group].Success ? int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture) : 0;
        return (new LauncherVersion(Number(1), Number(2), Number(3), match.Groups[4].Value), null);
    }

    // Negative when first comes before second: full, then major stable, then minor, then the bugfix letter ("" before "a" before "b").
    public static int Compare(LauncherVersion first, LauncherVersion second)
    {
        int order = first.Full.CompareTo(second.Full);
        order = order != 0 ? order : first.Stable.CompareTo(second.Stable);
        order = order != 0 ? order : first.Minor.CompareTo(second.Minor);
        return order != 0 ? order : string.CompareOrdinal(first.Bugfix, second.Bugfix);
    }

    // True when candidate is a later version than current; false when either does not read.
    public static bool IsLater(string? candidate, string? current)
    {
        (LauncherVersion? later, _) = Parse(candidate);
        (LauncherVersion? now, _) = Parse(current);
        return later is not null && now is not null && Compare(later, now) > 0;
    }

    // "0.0.3a" (always three numbers).
    public static string TextOf(LauncherVersion version) => $"{version.Full}.{version.Stable}.{version.Minor}{version.Bugfix}";

    // GitHub's tag for a version: "v0.0.3a".
    public static string TagOf(LauncherVersion version) => TagPrefix + TextOf(version);

    // The numeric twin .NET stamps as AssemblyVersion and FileVersion: the letter as a fourth number (none 0, a 1, b 2 ...).
    public static string NumericOf(LauncherVersion version)
    {
        int bugfix = version.Bugfix.Length == 0 ? 0 : version.Bugfix[0] - 'a' + 1;
        return $"{version.Full}.{version.Stable}.{version.Minor}.{bugfix}";
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/LauncherReleaseRules.cs, the launcher update actions and launcher/Tests/Rules/LauncherVersionRulesTests.cs)
}
