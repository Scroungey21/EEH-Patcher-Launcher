// FILE: launcher/Core/Connections/ModGameFileConnection.cs
// WHAT: The one gate through which mods (and, since 2026-12-13, the optional ReShade add-on's install, update and remove) touch the game folder (Phase 6, BUILD_PROMPT 5.4, 6.2, critique C1 and M5): reads a game file for the reconcile (present, hash, size, link, readable after a short retry), writes one file from the mod store, an original blob or a set-aside copy through <file>.eeh-writing (streamed, hashed, flushed, the hash compared BEFORE the move, the move retried while the file is in use), deletes an added file, and removes a left .eeh-writing file. Every call re-checks the path: game-relative, under 260 characters, never a link, and its deepest existing folder inside the install once junctions are resolved; the temporary file is always made new (never written through a planted link), the target is re-read just before the move or delete, and an existing file is written under its own on-disk spelling (fix stage, review findings 30-32). Whether a mod may write the path at all (the syntax and the deny list of launcher/Core/Rules/ModPathRules.cs) is checked by its caller before every write (WriteOne in launcher/Core/Actions/ModReconcileActions.cs) and for every record entry (review finding 29): a Connection imports Shapes only. The second write gate of the launcher, beside the patch gate in launcher/Core/Connections/GameFolderConnection.cs.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the retry count and wait are the constants in SETUP; the path rules themselves are launcher/Core/Rules/ModPathRules.cs, checked by the caller (ModReconcileActions.WriteOne, before every write and delete) and again here by GameFolderConnection.LocalPath.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;

namespace EEH.Core.Connections;

public static class ModGameFileConnection
{
    public const string TemporarySuffix = GameFolderConnection.TemporarySuffix;
    private const int Attempts = 3;
    private static readonly TimeSpan RetryWait = TimeSpan.FromMilliseconds(250);
    private const string OutsideMessage = "{0} leads outside the game folder (a junction or link on the way)";
    private const string LinkMessage = "{0} is a link (a reparse point); the launcher never writes through links";
    private const string HashMessage = "the bytes written for {0} are not the expected ones ({1}), so the game file was not touched";
    private const string ChangedMessage = "{0} changed while it was being written (another program wrote it), so the game file was not touched";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The real path of a game path, or the reason it may not be touched (outside the install through a junction, a link at the target). The syntax and
    // deny list were checked by the caller (ModPathRules); LocalPath still refuses rooted paths, ".." and the secret file.
    public static (string? Target, string? Problem) TargetOf(string install, string gamePath)
    {
        (string? target, string? refused) = PathOf(install, gamePath);
        if (target is null)
        {
            return (null, refused);
        }
        if (FileSystemConnection.IsLink(target))
        {
            return (null, string.Format(LinkMessage, gamePath));
        }
        string installFinal = FileSystemConnection.FinalPath(install).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string targetFinal = FileSystemConnection.FinalPath(target);
        bool inside = targetFinal.StartsWith(installFinal, StringComparison.OrdinalIgnoreCase);
        return inside ? (OnDiskSpelling(target), null) : (null, string.Format(OutsideMessage, gamePath));
    }

    // An existing file's own name as Windows stores it (a record path that differs only in case then writes that file, never renames it; review
    // finding 32); the path as given when nothing is there.
    private static string OnDiskSpelling(string target)
    {
        try
        {
            string? folder = Path.GetDirectoryName(target);
            return folder is not null && File.Exists(target) ? Directory.EnumerateFiles(folder, Path.GetFileName(target)).FirstOrDefault() ?? target : target;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return target;
        }
    }

    // Whether the target still holds the bytes the caller checked before its write (null: absent), read again just before the move or delete (review
    // finding 31); a file that cannot be read does not match.
    private static bool StillHolds(string install, string gamePath, string? previousSha256)
    {
        (bool present, string? hash, _, bool readable, bool link) = Read(install, gamePath);
        return readable && !link && (present ? previousSha256 is not null && string.Equals(hash, previousSha256, StringComparison.OrdinalIgnoreCase) : previousSha256 is null);
    }

    // One reading: absent, a link, unreadable after the retries (in use, or a path the gate refuses), or present with its hash and size.
    public static (bool Present, string? Sha256, long? Size, bool Readable, bool Link) Read(string install, string gamePath)
    {
        (string? path, _) = PathOf(install, gamePath);
        if (path is null)
        {
            return (true, null, null, false, false);
        }
        if (FileSystemConnection.IsLink(path))
        {
            return (true, null, FileSystemConnection.SizeOf(path), true, true);
        }
        if (!FileSystemConnection.Exists(path))
        {
            return FileSystemConnection.FolderExists(path) ? (true, null, null, false, false) : (false, null, null, true, false);
        }
        for (int attempt = 1; attempt <= Attempts; attempt++)
        {
            if (FileSystemConnection.Sha256OfFile(path) is { } hash)
            {
                return (true, hash, FileSystemConnection.SizeOf(path), true, false);
            }
            Thread.Sleep(RetryWait);
        }
        return (true, null, FileSystemConnection.SizeOf(path), false, false);
    }

    // GameFolderConnection.LocalPath without the exception: the path, or the reason it is refused.
    private static (string? Path, string? Problem) PathOf(string install, string gamePath)
    {
        try
        {
            return (GameFolderConnection.LocalPath(install, gamePath), null);
        }
        catch (ArgumentException problem)
        {
            return (null, problem.Message);
        }
    }

    // Size and last write time only (mod-list's cheap reading); null when absent or refused.
    public static (long Size, DateTimeOffset WrittenUtc)? Stamp(string install, string gamePath)
    {
        string? path = PathOf(install, gamePath).Path;
        return path is not null && FileSystemConnection.SizeOf(path) is long size && FileSystemConnection.WrittenUtc(path) is { } written ? (size, written) : null;
    }

    // Writes one game file from sourceFile: the folders made, <target>.eeh-writing streamed and flushed, its hash compared with expectedSha256, then
    // beforeMove (a test seam that may throw to stand for a crash), the target re-read against previousSha256 (null: absent), then moved over the
    // target with retries while it is in use. Null when done, else the plain reason; on a failure the temporary file is removed and the target is as it was.
    public static string? Write(string install, string gamePath, string sourceFile, string expectedSha256, string? previousSha256, Action? beforeMove)
    {
        (string? target, string? problem) = TargetOf(install, gamePath);
        if (target is null)
        {
            return problem;
        }
        string temporary = target + TemporarySuffix;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return failure.Message;
        }
        (string? hash, _, string? copyProblem) = FileSystemConnection.WriteHashedFrom(sourceFile, temporary);
        if (hash is null || !string.Equals(hash, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            FileSystemConnection.DeleteQuietly(temporary);
            return copyProblem ?? string.Format(HashMessage, gamePath, hash);
        }
        beforeMove?.Invoke();
        string? moved = StillHolds(install, gamePath, previousSha256) ? Retried(() => File.Move(temporary, target, overwrite: true)) : string.Format(ChangedMessage, gamePath);
        FileSystemConnection.DeleteQuietly(temporary);
        DataFolderConnection.AppendLogLine($"ModGameFileConnection.Write: {target} from {sourceFile}: {moved ?? "written"}");
        return moved;
    }

    // Deletes one game file (an added file going away) with retries, once it was re-read against previousSha256, then the empty folders above it up to
    // the install; null when it is gone.
    public static string? Delete(string install, string gamePath, string? previousSha256)
    {
        (string? target, string? problem) = TargetOf(install, gamePath);
        if (target is null)
        {
            return problem;
        }
        if (!StillHolds(install, gamePath, previousSha256))
        {
            return string.Format(ChangedMessage, gamePath);
        }
        string? deleted = Retried(() => File.Delete(target));
        DataFolderConnection.AppendLogLine($"ModGameFileConnection.Delete: {target}: {deleted ?? "removed"}");
        if (deleted is null)
        {
            RemoveEmptyFolders(install, Path.GetDirectoryName(target)!);
        }
        return deleted;
    }

    // Removes the .eeh-writing file a killed write left next to a game path (true when none is left).
    public static bool RemoveTemporary(string install, string gamePath)
    {
        string? path = PathOf(install, gamePath).Path;
        string? temporary = path is null ? null : path + TemporarySuffix;
        return temporary is null || !FileSystemConnection.Exists(temporary) || FileSystemConnection.DeleteQuietly(temporary);
    }

    // The game-relative name of a path's temporary file (the journal's pending.temporaryPath).
    public static string TemporaryPathOf(string gamePath) => gamePath + TemporarySuffix;

    // Free bytes on the install's drive; null when Windows cannot say.
    public static long? FreeBytes(string install) => FileSystemConnection.FreeBytesAt(install);

    // The full path a game path has (for the 259-character check).
    public static string FullPathOf(string install, string gamePath) => PathOf(install, gamePath).Path ?? Path.Combine(install, gamePath);

    // Runs one file operation, retrying a sharing or lock violation; null when it worked, else the reason.
    private static string? Retried(Action operation)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                operation();
                return null;
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                if (attempt >= Attempts || !FileSystemConnection.IsInUse(problem))
                {
                    return FileSystemConnection.IsInUse(problem) ? FileSystemConnection.InUseReason : problem.Message;
                }
                Thread.Sleep(RetryWait);
            }
        }
    }

    private static void RemoveEmptyFolders(string install, string folder)
    {
        string root = Path.GetFullPath(install).TrimEnd(Path.DirectorySeparatorChar);
        for (string? current = folder; current is not null && current.Length > root.Length && current.StartsWith(root, StringComparison.OrdinalIgnoreCase); current = Path.GetDirectoryName(current))
        {
            try
            {
                if (Directory.EnumerateFileSystemEntries(current).Any())
                {
                    return;
                }
                Directory.Delete(current);
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                return;
            }
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod actions)
}
