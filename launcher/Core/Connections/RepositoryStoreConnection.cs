// FILE: launcher/Core/Connections/RepositoryStoreConnection.cs
// WHAT: The repository files in the launcher's data folder (Phase 6, BUILD_PROMPT 5.4 Browse, 7.6): mods/repositories/<cache name>.json, the last index read from each repository (read, written atomically, deleted), and mods/downloads/, where each repository download is streamed into its own <stamp>.zip.writing, renamed to <stamp>.zip once its size and SHA-256 were checked, and deleted after the install either way.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/RepositoryCache.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/JsonFileConnection.cs, launcher/Core/Connections/ModStoreConnection.cs
// EDIT HERE: the folder names, the suffixes and the age after which a left-over download is removed are the constants in SETUP. Never writes outside <data folder>\mods\repositories and <data folder>\mods\downloads.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class RepositoryStoreConnection
{
    private const string CacheFolderName = "repositories";
    private const string DownloadsFolderName = "downloads";
    private const string WritingSuffix = ".zip.writing";
    private const string ZipSuffix = ".zip";
    private const int MaximumCacheBytes = 4 * 1024 * 1024;
    // Downloads run outside the mods lock (critique M7), so a sweep may only remove files no download can still be writing: older than a day.
    private static readonly TimeSpan LeftoverAge = TimeSpan.FromDays(1);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string CacheFolder => Path.Combine(ModStoreConnection.Folder, CacheFolderName);

    public static string DownloadsFolder => Path.Combine(ModStoreConnection.Folder, DownloadsFolderName);

    public static string CachePath(string cacheName) => Path.Combine(CacheFolder, cacheName + ".json");

    // The cached index of one repository; null when it was never read, is too large or does not read (logged).
    public static RepositoryCache? ReadCache(string cacheName)
    {
        string path = CachePath(cacheName);
        return FileSystemConnection.SizeOf(path) <= MaximumCacheBytes ? JsonFileConnection.Read<RepositoryCache>(path, "RepositoryStoreConnection.ReadCache").Value : null;
    }

    // The cache written through <path>.writing and a move; false when it could not be written (logged).
    public static bool WriteCache(string cacheName, RepositoryCache cache)
    {
        string path = CachePath(cacheName);
        try
        {
            FileSystemConnection.WriteBytesAtomic(path, JsonFileConnection.BytesOf(cache));
            DataFolderConnection.AppendLogLine($"RepositoryStoreConnection.WriteCache: wrote {path} for {cache.Address}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"RepositoryStoreConnection.WriteCache: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // The cache of a removed repository deleted (nothing there is fine).
    public static void DeleteCache(string cacheName)
    {
        string path = CachePath(cacheName);
        bool deleted = !File.Exists(path) || FileSystemConnection.DeleteQuietly(path);
        DataFolderConnection.AppendLogLine($"RepositoryStoreConnection.DeleteCache: {(deleted ? "removed" : "could not remove")} {path}");
    }

    // A fresh path mods/downloads/<stamp>.zip.writing for one download (the folder made); null when the folder cannot be made.
    public static string? BeginDownload()
    {
        try
        {
            Directory.CreateDirectory(DownloadsFolder);
            return Path.Combine(DownloadsFolder, DataFolderConnection.UniqueStamp() + WritingSuffix);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"RepositoryStoreConnection.BeginDownload: could not make {DownloadsFolder}: {problem.Message}");
            return null;
        }
    }

    // A checked download renamed from <stamp>.zip.writing to <stamp>.zip; null when the rename fails (the .writing file is then deleted).
    public static string? FinishDownload(string writing)
    {
        string zip = writing[..^WritingSuffix.Length] + ZipSuffix;
        try
        {
            File.Move(writing, zip, overwrite: false);
            return zip;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"RepositoryStoreConnection.FinishDownload: could not rename {writing}: {problem.Message}");
            DeleteDownload(writing);
            return null;
        }
    }

    // One download file deleted (a refused, stopped or installed download); logged when it stays.
    public static void DeleteDownload(string path)
    {
        if (File.Exists(path) && !FileSystemConnection.DeleteQuietly(path))
        {
            DataFolderConnection.AppendLogLine($"RepositoryStoreConnection.DeleteDownload: could not delete {path}; the next download removes it after a day");
        }
    }

    // Download files a killed launcher left: every .zip.writing and .zip in mods/downloads/ last written more than a day ago.
    public static void SweepDownloads(DateTimeOffset now)
    {
        foreach (string name in DownloadNames().Where(name => name.EndsWith(ZipSuffix, StringComparison.OrdinalIgnoreCase) || name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase)))
        {
            string path = Path.Combine(DownloadsFolder, name);
            if (FileSystemConnection.WrittenUtc(path) is { } written && now - written > LeftoverAge)
            {
                DeleteDownload(path);
            }
        }
    }

    // The files now in mods/downloads/ (bare names); empty when the folder is missing or cannot be listed.
    public static IReadOnlyList<string> DownloadNames() => FileSystemConnection.FileSizes(DownloadsFolder).Select(file => file.Name).ToList();

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/RepositoryActions.cs)
}
