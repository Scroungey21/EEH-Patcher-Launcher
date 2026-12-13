// FILE: launcher/Core/Rules/HashRules.cs
// WHAT: The one hash comparison of the rules and actions: two SHA-256 hex strings name the same bytes when both are present and equal, case ignored (the core writes upper case, reports and Python write lower case); and its Phase 6 form for the mods, where null stands for an absent file.
// ROLE: Rules
// TALKS TO: nothing
// EDIT HERE: Connections may not import Rules, so launcher/Core/Connections/GameBackupConnection.cs keeps its own copy of Same.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Rules;

public static class HashRules
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // True only when both hashes are present and equal ignoring case; a missing hash never equals anything, not even another missing one.
    public static bool Same(string? first, string? second)
    {
        return first is not null && second is not null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    // Phase 6: the mods' comparison, where a null hash means the file is absent: two absent files are the same state, and a present file never equals
    // an absent one; otherwise as Same.
    public static bool SameOrBothAbsent(string? first, string? second)
    {
        return first is null ? second is null : Same(first, second);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the other rules and by launcher/Core/Actions/PatchWriteActions.cs and the mod actions)
}
