// FILE: launcher/Core/Connections/SessionConnection.cs
// WHAT: The session files of the save operations (BUILD_PROMPT 6.5, 7.6): <data folder>\session.sentinel (written through FileSystemConnection.WriteTextAtomic, read, deleted), the exclusive <data folder>\session.lock held by every save or profile write, and the per-save lock %TEMP%\EEHRestoration-locks\save-<hash of key and folder>.lock that holds across data folders (the Phase 2 lock pattern), and since the Phase 4 fix the machine-wide %TEMP%\EEHRestoration-locks\game-session.lock that Play holds for a whole session, so two Plays never start two games.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the file names are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class SessionConnection
{
    private const string SentinelFileName = "session.sentinel";
    private const string LockFileName = "session.lock";
    private const string SaveLocksFolderName = "EEHRestoration-locks";
    private const string SaveLockPrefix = "save-";
    private const string GameSessionLockFileName = "game-session.lock";
    private const int SaveLockNameLength = 32;
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string SentinelPath => Path.Combine(DataFolderConnection.Root, SentinelFileName);

    public static bool SentinelExists() => File.Exists(SentinelPath);

    // The sentinel, or null when there is none or it cannot be read (SentinelExists tells the two apart).
    public static SessionSentinel? ReadSentinel()
    {
        string? text = FileSystemConnection.ReadSharedText(SentinelPath);
        try
        {
            return text is null ? null : JsonSerializer.Deserialize<SessionSentinel>(text);
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"SessionConnection.ReadSentinel: could not read {SentinelPath}: {problem.Message}");
            return null;
        }
    }

    public static bool WriteSentinel(SessionSentinel sentinel)
    {
        try
        {
            FileSystemConnection.WriteTextAtomic(SentinelPath, JsonSerializer.Serialize(sentinel, Indented));
            DataFolderConnection.AppendLogLine($"SessionConnection.WriteSentinel: {sentinel.Operation?.ToString() ?? sentinel.Kind.ToString()} of {sentinel.ProfileId}, step {sentinel.Step}, backup {sentinel.BackupId ?? "none"}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SessionConnection.WriteSentinel: could not write {SentinelPath}: {problem.Message}");
            return false;
        }
    }

    public static bool DeleteSentinel()
    {
        try
        {
            File.Delete(SentinelPath);
            DataFolderConnection.AppendLogLine("SessionConnection.DeleteSentinel: removed");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SessionConnection.DeleteSentinel: could not delete {SentinelPath}: {problem.Message}");
            return false;
        }
    }

    // The exclusive session.lock (FileShare.None, deleted on close) for one save or profile write; null when another process holds it.
    public static IDisposable? LockSession()
    {
        return Hold(Path.Combine(DataFolderConnection.Root, LockFileName));
    }

    // True while some process holds session.lock (a sentinel next to a held lock is a running operation, not a crash).
    public static bool IsSessionLocked()
    {
        string path = Path.Combine(DataFolderConnection.Root, LockFileName);
        if (!File.Exists(path))
        {
            return false;
        }
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    // The save's own lock: %TEMP%\EEHRestoration-locks\save-<first 32 hex of SHA-256 of UPPER(key) + "|" + UPPER(final folder path)>.lock, so two
    // data folders cannot write one save at once; null when another process holds it.
    public static IDisposable? LockSave(string key, string folder)
    {
        string text = key.ToUpperInvariant() + "|" + FileSystemConnection.FinalPath(folder).ToUpperInvariant();
        string name = SaveLockPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..SaveLockNameLength] + ".lock";
        return Hold(Path.Combine(Path.GetTempPath(), SaveLocksFolderName, name));
    }

    // The one machine-wide game-session lock %TEMP%\EEHRestoration-locks\game-session.lock, held by Play from before its GAME_RUNNING check to the end
    // of the session, so two Plays (other installs, data folders or saves) cannot both pass the check and start two games; null when another holds it.
    public static IDisposable? LockGameSession()
    {
        return Hold(Path.Combine(Path.GetTempPath(), SaveLocksFolderName, GameSessionLockFileName));
    }

    private static IDisposable? Hold(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            DataFolderConnection.AppendLogLine($"SessionConnection: holding {path}");
            return held;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SessionConnection: could not hold {path}: {problem.Message}");
            return null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Actions/ProfileStoreActions.cs and launcher/Core/Actions/PlayActions.cs)
}
