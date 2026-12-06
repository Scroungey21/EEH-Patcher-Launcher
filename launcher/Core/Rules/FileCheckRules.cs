// FILE: launcher/Core/Rules/FileCheckRules.cs
// WHAT: Pure decisions for check-files (BUILD_PROMPT 5.2): which files the patch owns, which baseline is newest, whether a manifest row is safe to read, and how each difference is classified (expected, volatile or unexpected).
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/StampedNameRules.cs, launcher/Core/Shapes/BaselineEntry.cs, launcher/Core/Shapes/FileCheckResult.cs, launcher/Core/Shapes/FileDifference.cs, launcher/Core/Shapes/FileDifferenceKind.cs, launcher/Core/Shapes/FileOwner.cs
// EDIT HERE: PatchFiles must match FILES in restoration/tools/deploy.py; GameLogFiles are files the game rewrites at every start.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class FileCheckRules
{
    // The two files restoration/tools/deploy.py copies into the game: the only files the offline patch owns.
    public static readonly IReadOnlyList<string> PatchFiles = ["epic_Data/Managed/Assembly-CSharp.dll", "epic_Data/Managed/EEHOffline.dll"];

    // In the baseline, but rewritten by the game at every start (see launcher/DECISIONS.md).
    public static readonly IReadOnlyList<string> GameLogFiles = ["epic_Data/output_log.txt"];

    // Never read, hashed or listed: it holds a secret (launcher/AGENTS.md).
    public const string SecretFileName = "re-agent.yaml";

    private static readonly Regex BaselineName = new(@"^baseline_(?<stamp>\d{8}_\d{6})$");
    private static readonly Regex HexHash = new("^[0-9A-Fa-f]{64}$");

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The newest restoration/backups/baseline_<yyyyMMdd>_<HHmmss> folder name not dated after now (local time, passed in), or null.
    public static string? NewestBaseline(IEnumerable<string> folderNames, DateTime now)
    {
        return StampedNameRules.Newest(folderNames, BaselineName, now);
    }

    // A game-relative path the launcher may read: not empty, not rooted, no "." or ".." segment, not the secret file.
    public static bool IsSafeGamePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith('/') || path.StartsWith('\\') || path.Contains(':'))
        {
            return false;
        }
        string[] segments = path.Split('/', '\\');
        return segments.All(segment => segment.Length > 0 && segment != "." && segment != "..")
            && !string.Equals(segments[^1], SecretFileName, StringComparison.OrdinalIgnoreCase);
    }

    // The first manifest problem in plain words, or null when every row has a safe path, a size and a SHA-256. A null row (JSON null) is a problem too.
    public static string? BaselineProblem(IReadOnlyList<BaselineEntry?> entries)
    {
        if (entries.Count == 0)
        {
            return "The baseline manifest lists no files.";
        }
        for (int index = 0; index < entries.Count; index++)
        {
            BaselineEntry? entry = entries[index];
            if (entry is null || !IsSafeGamePath(entry.Path) || entry.Size < 0 || !HexHash.IsMatch(entry.Sha256 ?? ""))
            {
                return $"The baseline manifest has an unusable row {index + 1}: {(string.IsNullOrEmpty(entry?.Path) ? "(empty)" : entry.Path)}.";
            }
        }
        return null;
    }

    public static FileOwner OwnerOf(string path, IReadOnlySet<string> modFiles)
    {
        string normal = path.Replace('\\', '/');
        if (PatchFiles.Contains(normal, StringComparer.OrdinalIgnoreCase))
        {
            return FileOwner.Patch;
        }
        if (modFiles.Any(file => string.Equals(file.Replace('\\', '/'), normal, StringComparison.OrdinalIgnoreCase)))
        {
            return FileOwner.Mod;
        }
        return GameLogFiles.Contains(normal, StringComparer.OrdinalIgnoreCase) ? FileOwner.GameLog : FileOwner.Unowned;
    }

    // Null when the file is there with the baseline hash; otherwise the difference: missing when the file is absent, unreadable when it is there but
    // gave no hash (locked by another program, access denied), changed otherwise.
    public static FileDifference? Compare(BaselineEntry entry, string? actualSha256, long? actualSize, bool present, FileOwner owner)
    {
        if (actualSha256 is null)
        {
            FileDifferenceKind kind = present ? FileDifferenceKind.Unreadable : FileDifferenceKind.Missing;
            return new FileDifference(entry.Path, kind, owner, entry.Sha256.ToUpperInvariant(), null, entry.Size, present ? actualSize : null);
        }
        if (string.Equals(actualSha256, entry.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return new FileDifference(entry.Path, FileDifferenceKind.Changed, owner, entry.Sha256.ToUpperInvariant(), actualSha256.ToUpperInvariant(), entry.Size, actualSize);
    }

    // A changed patch or mod file is expected (its owner replaced it); a missing or unreadable one is unexpected, because the patched game needs it
    // (a missing EEHOffline.dll breaks it). Game logs are volatile, the rest unexpected; each list keeps the order it was given (manifest order).
    public static FileCheckResult Summarize(string baseline, int checkedCount, IReadOnlyList<FileDifference> differences)
    {
        static bool Owned(FileDifference difference) => difference.Owner is FileOwner.Patch or FileOwner.Mod;
        return new FileCheckResult(
            baseline,
            checkedCount,
            checkedCount - differences.Count,
            differences.Where(difference => Owned(difference) && difference.Kind == FileDifferenceKind.Changed).ToList(),
            differences.Where(difference => difference.Owner == FileOwner.GameLog).ToList(),
            differences.Where(difference => difference.Owner == FileOwner.Unowned || (Owned(difference) && difference.Kind != FileDifferenceKind.Changed)).ToList());
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/InstallActions.cs)
}
