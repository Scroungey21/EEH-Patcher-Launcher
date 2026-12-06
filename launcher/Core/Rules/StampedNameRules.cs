// FILE: launcher/Core/Rules/StampedNameRules.cs
// WHAT: Pure decisions about the restoration folder's time-stamped folder names (runs\<yyyyMMdd>_<HHmmss>_verify_build, backups\baseline_<yyyyMMdd>_<HHmmss>): which one is the newest, ignoring names that are not real times or lie in the future.
// ROLE: Rules
// TALKS TO: nothing
// EDIT HERE: how far ahead of "now" a stamp may lie is FutureAllowance (the stamps are local times of the machine that wrote them, the time zone is not recorded).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;

namespace EEH.Core.Rules;

public static class StampedNameRules
{
    private const string StampFormat = "yyyyMMdd_HHmmss";
    private static readonly TimeSpan FutureAllowance = TimeSpan.FromDays(1);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The newest name that matches the pattern (whose group "stamp" holds yyyyMMdd_HHmmss), is a real date and time, and is not later than now plus a day;
    // null when there is none. A folder dated in the future (a forged or mistyped name) never wins "newest". now is the local wall-clock time, passed in.
    public static string? Newest(IEnumerable<string> names, Regex pattern, DateTime now)
    {
        DateTime latest = now + FutureAllowance;
        return names
            .Select(name => (Name: name, Stamp: StampOf(name, pattern)))
            .Where(pair => pair.Stamp is DateTime stamp && stamp <= latest)
            .OrderBy(pair => pair.Stamp)
            .ThenBy(pair => pair.Name, StringComparer.Ordinal)
            .Select(pair => pair.Name)
            .LastOrDefault();
    }

    private static DateTime? StampOf(string name, Regex pattern)
    {
        Match match = pattern.Match(name);
        return match.Success && DateTime.TryParseExact(match.Groups["stamp"].Value, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime stamp)
            ? stamp
            : null;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/PatchStateRules.cs and launcher/Core/Rules/FileCheckRules.cs)
}
