// FILE: launcher/Core/Rules/ModRules.cs
// WHAT: The fixed facts every mod rule shares: the restoration build that eeh-mod.json "game" ranges are checked against, the manifest's file name, the names the mods folder keeps for itself, and the comparer for game paths and ids.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/SemanticVersion.cs, launcher/Core/Rules/SemanticVersionRules.cs
// EDIT HERE: bump RestorationBuild's major only when the game data files change (never so far); the reserved names follow the mods folder layout of launcher/ARCHITECTURE.md.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModRules
{
    // The PC game data carries no version, and the launcher's own version changes every phase, so mods name this build instead (2026-12-12 default).
    public const string RestorationBuild = "1.0.0";
    public const string ManifestName = "eeh-mod.json";
    public const string WritingSuffix = ".writing";
    public const string DeletingSuffix = ".deleting";
    // Files and folders of the data folder's mods\ that are not mod ids: an id may be none of them, nor start with one of the files plus a dot
    // (deployed.json.previous), nor end like a folder being written or deleted.
    public static readonly IReadOnlyList<string> ReservedNames = ["deployed.json", "operation.json", "operation.lock", "live.json", "repositories", "downloads"];
    public static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static SemanticVersion RestorationVersion() => SemanticVersionRules.Parse(RestorationBuild).Version!;

    // True when an id would collide with the mods folder's own names.
    public static bool IsReservedId(string id)
    {
        return ReservedNames.Any(name => string.Equals(id, name, StringComparison.OrdinalIgnoreCase) || id.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase))
            || id.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase) || id.EndsWith(DeletingSuffix, StringComparison.OrdinalIgnoreCase);
    }

    // Two game paths are the same slot when they differ only in case.
    public static bool SameSlot(string first, string second) => PathComparer.Equals(first, second);

    // Two installed versions share a store folder when their texts differ only in case (prerelease letters).
    public static bool SameVersionFolder(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the other mod rules)
}
