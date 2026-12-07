// FILE: launcher/Core/Rules/SaveLocationRules.cs
// WHAT: Pure decisions about where the save is (launcher/ARCHITECTURE.md section 7, Phase 3 save location): the real key, the key and folder forms the overrides EEH_SAVE_KEY and EEH_SAVE_FOLDER must have, the two names of a key (HKCU\... for reg.exe, HKEY_CURRENT_USER\... inside a .reg file), when two keys or folders are the same or overlap, and the location a run uses; a set but unusable override is refused, never replaced by the real save, and an override pair that names only half of the real save is refused.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/SaveLocation.cs
// EDIT HERE: the allowed key prefix is SoftwarePrefix in SETUP; the folder checks are FolderProblem (no file system: the strings only; the caller resolves junctions and links with FileSystemConnection.FinalPath and passes both forms in).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class SaveLocationRules
{
    public const string RealKey = @"HKCU\Software\Zadzen Games\Elements: Epic Heroes";
    private const string ShortHive = @"HKCU\";
    private const string LongHive = @"HKEY_CURRENT_USER\";
    private const string SoftwarePrefix = @"HKCU\Software\";
    private const string BothOrNeitherMessage = "EEH_SAVE_KEY and EEH_SAVE_FOLDER must be set together (or neither), so a scratch key is never paired with the real eeh_local.db or the reverse. Nothing was changed.";
    private const string MixedMessage = "EEH_SAVE_KEY and EEH_SAVE_FOLDER must both name the real save or both name another place, but the {0} names the real save and the {1} does not: a write would change half of the real save. Nothing was changed.";
    private const string KeyOverlapMessage = "The save key \"{0}\" lies inside or above the real save key {1}; a save write would delete or mix into it. Nothing was changed.";
    private const string FolderOverlapMessage = "The save folder \"{0}\" lies inside or above the real save folder {1}. Nothing was changed.";
    private const string DataOverlapMessage = "The save folder \"{0}\" overlaps the launcher data folder {1} (a save copy would copy the backups into themselves). Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // HKEY_CURRENT_USER\ becomes HKCU\ (case ignored), surrounding spaces go; nothing else changes (a trailing backslash stays, so KeyProblem sees it).
    public static string NormalizedKey(string key)
    {
        string trimmed = key.Trim();
        return trimmed.StartsWith(LongHive, StringComparison.OrdinalIgnoreCase) ? ShortHive + trimmed[LongHive.Length..] : trimmed;
    }

    // The name a .reg file uses: HKCU\... becomes HKEY_CURRENT_USER\....
    public static string FullKeyName(string key)
    {
        string normalized = NormalizedKey(key);
        return normalized.StartsWith(ShortHive, StringComparison.OrdinalIgnoreCase) ? LongHive + normalized[ShortHive.Length..] : normalized;
    }

    // True when the two name the same registry key (normalised, case ignored, as Windows compares key names).
    public static bool SameKey(string first, string second) => string.Equals(NormalizedKey(first), NormalizedKey(second), StringComparison.OrdinalIgnoreCase);

    // True when the two folders are the same written path (forward slashes, a trailing backslash and case ignored).
    public static bool SameFolder(string first, string second) => string.Equals(Trimmed(first), Trimmed(second), StringComparison.OrdinalIgnoreCase);

    // Why a key cannot hold the save, or null: it must lie below HKCU\Software\ (normalised first), hold no "[" or "]" or control character, and
    // have no empty, "." or ".." part and no trailing backslash.
    public static string? KeyProblem(string? key)
    {
        string normalized = NormalizedKey(key ?? string.Empty);
        if (!normalized.StartsWith(SoftwarePrefix, StringComparison.OrdinalIgnoreCase) || normalized.Length == SoftwarePrefix.Length)
        {
            return $"The save key \"{key}\" does not lie below {SoftwarePrefix}.";
        }
        if (normalized.IndexOfAny(['[', ']']) >= 0 || normalized.Any(char.IsControl))
        {
            return $"The save key \"{key}\" holds a bracket or a control character.";
        }
        bool badPart = normalized.Split('\\').Any(part => part.Length == 0 || part == "." || part == "..");
        return badPart ? $"The save key \"{key}\" has an empty, \".\" or \"..\" part or ends with a backslash." : null;
    }

    // Why a folder cannot be the LocalLow save folder, or null: it must be a full drive path (X:\...; LocalLow is always on a drive, so no \\server,
    // \\?\ or \\.\ form, which would hide which folder it is), not a drive root, with no "." or ".." part.
    public static string? FolderProblem(string? folder)
    {
        string trimmed = Trimmed(folder ?? string.Empty);
        if (trimmed.Length == 0)
        {
            return "The save folder is empty.";
        }
        bool drivePath = trimmed.Length >= 3 && char.IsAsciiLetter(trimmed[0]) && trimmed[1] == ':' && trimmed[2] == '\\';
        if (!drivePath)
        {
            return $"The save folder \"{folder}\" is not a full drive path such as C:\\...; network, \\\\?\\ and relative forms are refused.";
        }
        if (trimmed.Length == 3)
        {
            return $"The save folder \"{folder}\" is a drive root.";
        }
        return trimmed.Split('\\').Skip(1).Any(part => part.Length == 0 || part == "." || part == "..")
            ? $"The save folder \"{folder}\" has an empty, \".\" or \"..\" part."
            : null;
    }

    // The location this run uses: the overrides when set (both, or neither), else the real key and folder. Each folder comes as written (Given) and
    // with its junctions and links resolved (Final). Both overrides naming the real save (the restoration harness names it outright) is the real save
    // with no override. A set override with a problem is refused with the problem as the message; it never falls back to the real save.
    public static (SaveLocation? Location, string? Problem) Choose(string? requestedKey, (string Given, string Final)? requestedFolder,
        (string Given, string Final) realFolder, (string Given, string Final) dataFolder)
    {
        bool keySet = !string.IsNullOrWhiteSpace(requestedKey);
        bool folderSet = requestedFolder is { } given && !string.IsNullOrWhiteSpace(given.Given);
        if (keySet != folderSet)
        {
            return (null, BothOrNeitherMessage);
        }
        bool bothReal = keySet && SameKey(requestedKey!, RealKey) && NamesFolder(requestedFolder!.Value, realFolder);
        var location = keySet && !bothReal
            ? new SaveLocation(NormalizedKey(requestedKey!), Trimmed(requestedFolder!.Value.Given), true, true)
            : new SaveLocation(RealKey, realFolder.Given, false, false);
        string? problem = Problem(location, keySet && !bothReal ? requestedFolder!.Value.Final : realFolder.Final, realFolder, dataFolder);
        return problem is null ? (location, null) : (null, problem);
    }

    // The checks Choose makes, also for a location handed in directly (the test seam): the key and folder forms, then the real save (all of it or
    // none of it, never inside or above it), then the data folder. folderFinal is the location's folder resolved.
    public static string? Problem(SaveLocation location, string folderFinal, (string Given, string Final) realFolder, (string Given, string Final) dataFolder)
    {
        return KeyProblem(location.Key) ?? FolderProblem(location.PersistentFolder)
            ?? RealSaveProblem(location, folderFinal, realFolder)
            ?? (FolderOverlaps((location.PersistentFolder, folderFinal), dataFolder) ? string.Format(DataOverlapMessage, location.PersistentFolder, dataFolder.Given) : null);
    }

    private static string? RealSaveProblem(SaveLocation location, string folderFinal, (string Given, string Final) realFolder)
    {
        bool keyReal = SameKey(location.Key, RealKey);
        bool folderReal = NamesFolder((location.PersistentFolder, folderFinal), realFolder);
        if (keyReal != folderReal)
        {
            return keyReal ? string.Format(MixedMessage, "save key", "save folder") : string.Format(MixedMessage, "save folder", "save key");
        }
        if (keyReal)
        {
            return null;
        }
        string key = NormalizedKey(location.Key);
        if (key.StartsWith(RealKey + "\\", StringComparison.OrdinalIgnoreCase) || RealKey.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase))
        {
            return string.Format(KeyOverlapMessage, location.Key, RealKey);
        }
        return FolderOverlaps((location.PersistentFolder, folderFinal), realFolder) ? string.Format(FolderOverlapMessage, location.PersistentFolder, realFolder.Given) : null;
    }

    // The same folder as written or as resolved.
    private static bool NamesFolder((string Given, string Final) folder, (string Given, string Final) other)
    {
        return SameFolder(folder.Given, other.Given) || SameFolder(folder.Final, other.Final);
    }

    // One inside the other (or the same), as written or as resolved.
    private static bool FolderOverlaps((string Given, string Final) folder, (string Given, string Final) other)
    {
        return Overlap(Trimmed(folder.Given), Trimmed(other.Given)) || Overlap(Trimmed(folder.Final), Trimmed(other.Final));
    }

    private static string Trimmed(string folder)
    {
        string forward = folder.Trim().Replace('/', '\\');
        return forward.Length > 3 ? forward.TrimEnd('\\') : forward;
    }

    // True when either path is the other or below it (backslash boundary, case ignored).
    private static bool Overlap(string first, string second)
    {
        return first.Length > 0 && second.Length > 0 && (IsInside(first, second) || IsInside(second, first));
    }

    private static bool IsInside(string inner, string outer)
    {
        return string.Equals(inner, outer, StringComparison.OrdinalIgnoreCase) || inner.StartsWith(outer.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Rules/SaveBackupRules.cs, launcher/Core/Rules/RecoveryRules.cs and launcher/Tests/Rules/SaveLocationRulesTests.cs)
}
