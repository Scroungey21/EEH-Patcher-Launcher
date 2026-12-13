// FILE: launcher/Core/Connections/FileSystemConnection.cs
// WHAT: Generic file access: SHA-256 of a file, whether it exists, the name in its .NET assembly metadata, its size, its first bytes, its whole text or only its end with shared reading, child folder names, the files of a folder with their sizes, a byte-for-byte comparison, last write times, and a path with its junctions and links resolved; plus the one atomic byte write and its text form (through .writing and a move) the data-folder, save-folder and switch-file connections share and the quiet delete of a left .writing file; and (Phase 6) the durable write with a kept .previous, the streamed hashed and flushed file write, the link test and the free space of a drive. It writes nothing else.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: every open uses SharedRead in SETUP, so a file another program holds open (the game's log while it runs) can still be read; every text read of the launcher goes through ReadSharedText or ReadEnd.
//            FinalPath must never log: DataFolderConnection calls it while it decides where the log lives.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace EEH.Core.Connections;

public static class FileSystemConnection
{
    private const FileShare SharedRead = FileShare.ReadWrite | FileShare.Delete;
    private const int MarkLength = 4;                       // the longest byte-order mark
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;       // lets CreateFile open a folder
    private const int FinalPathCapacity = 32768;
    private const string LongPrefix = @"\\?\";
    private const string LongUncPrefix = @"\\?\UNC\";
    private const string WritingSuffix = ".writing";
    private const string PreviousSuffix = ".previous";
    public const string InUseReason = "it is in use by another program";
    private const int HashBlockBytes = 1024 * 1024;
    private const int SharingViolationResult = unchecked((int)0x80070020);
    private const int LockViolationResult = unchecked((int)0x80070021);
    private static readonly System.Text.Encoding Utf8WithoutMark = new System.Text.UTF8Encoding(false);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Upper-case hex SHA-256 of the whole file; null when it is missing or cannot be read (Exists tells the two apart). The caller writes the log line (one per batch, not per file).
    public static string? Sha256OfFile(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, SharedRead);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FileSystemConnection.Sha256OfFile: could not read {path}: {problem.Message}");
            return null;
        }
    }

    public static bool Exists(string path) => File.Exists(path);

    // The name in a file's .NET assembly metadata (Assembly-CSharp for the game DLL); null when the file is missing, cannot be read, or is not a whole
    // .NET assembly (a truncated copy fails here). Reads the headers and the metadata only, with shared reading; the caller logs.
    public static string? AssemblyNameOf(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, SharedRead);
            using var reader = new PEReader(stream, PEStreamOptions.PrefetchEntireImage);
            if (!reader.HasMetadata)
            {
                return null;
            }
            MetadataReader metadata = reader.GetMetadataReader();
            return metadata.IsAssembly ? metadata.GetString(metadata.GetAssemblyDefinition().Name) : null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            return null;
        }
    }

    public static long? SizeOf(string path)
    {
        var information = new FileInfo(path);
        return information.Exists ? information.Length : null;
    }

    // The last write time in UTC; null when the file is missing.
    public static DateTimeOffset? WrittenUtc(string path)
    {
        var information = new FileInfo(path);
        return information.Exists ? new DateTimeOffset(information.LastWriteTimeUtc, TimeSpan.Zero) : null;
    }

    // Up to count bytes from the start of the file; empty when it is missing or unreadable.
    public static byte[] ReadStart(string path, int count)
    {
        if (!File.Exists(path))
        {
            return [];
        }
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, SharedRead);
            byte[] buffer = new byte[count];
            int read = stream.ReadAtLeast(buffer, count, throwOnEndOfStream: false);
            return buffer[..read];
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FileSystemConnection.ReadStart: could not read {path}: {problem.Message}");
            return [];
        }
    }

    // The whole text of a small file (a manifest, a settings or Steam file), with a byte-order mark detected and removed; null when missing or unreadable.
    public static string? ReadSharedText(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, SharedRead);
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FileSystemConnection.ReadSharedText: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // The raw end of a file of any size: its first bytes (for the byte-order mark) and at most maximumBytes from its end, starting at an even offset so
    // UTF-16 text stays aligned. Whole is true when the end starts at the beginning of the file. Null when missing or unreadable. Decoding is LogRules.Decode.
    public static (byte[] Head, byte[] Tail, bool Whole)? ReadEnd(string path, int maximumBytes)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, SharedRead);
            byte[] head = new byte[MarkLength];
            head = head[..stream.ReadAtLeast(head, MarkLength, throwOnEndOfStream: false)];
            long start = Math.Max(0, stream.Length - maximumBytes);
            start -= start % 2;
            stream.Position = start;
            byte[] tail = new byte[stream.Length - start];
            return (head, tail[..stream.ReadAtLeast(tail, tail.Length, throwOnEndOfStream: false)], start == 0);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FileSystemConnection.ReadEnd: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // Names (not paths) of the child folders; empty when the folder is missing or cannot be listed.
    public static IReadOnlyList<string> FolderNames(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? Directory.GetDirectories(folder).Select(Path.GetFileName).OfType<string>().ToList() : [];
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FileSystemConnection.FolderNames: could not list {folder}: {problem.Message}");
            return [];
        }
    }

    // (name, size) of every file directly in the folder; empty when the folder is missing or cannot be listed.
    public static IReadOnlyList<(string Name, long Size)> FileSizes(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? new DirectoryInfo(folder).GetFiles().Select(file => (file.Name, file.Length)).ToList() : [];
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FileSystemConnection.FileSizes: could not list {folder}: {problem.Message}");
            return [];
        }
    }

    // True only when both files exist and hold the same bytes.
    public static bool SameBytes(string first, string second)
    {
        if (SizeOf(first) is not long size || SizeOf(second) != size)
        {
            return false;
        }
        string? firstHash = Sha256OfFile(first);
        return firstHash is not null && firstHash == Sha256OfFile(second);
    }

    // The one atomic text write of the launcher's small files (settings.json, the journal, active.json, session.sentinel): UTF-8 without a byte order
    // mark (File.WriteAllText's own default), through WriteBytesAtomic.
    public static void WriteTextAtomic(string path, string text) => WriteBytesAtomic(path, Utf8WithoutMark.GetBytes(text));

    // The one atomic byte write (the text write above, the save folder's files, eeh_flags.json and its kept copies): the folder made, <path>.writing
    // written, then moved over path, so a crash never leaves half a file. Throws IOException or UnauthorizedAccessException (the caller logs with its
    // own name and answers false); the .writing file a failure left is removed first.
    public static void WriteBytesAtomic(string path, byte[] bytes)
    {
        string writing = path + WritingSuffix;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(writing, bytes);
            File.Move(writing, path, overwrite: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DeleteQuietly(writing);
            throw;
        }
    }

    // Phase 6 (critique C1): the durable form of WriteBytesAtomic for the mods record, the mods journal and the originals index: <path>.writing written
    // and flushed to the disk (Flush(true)), then moved over path; with keepPrevious the file it replaces is kept as <path>.previous (File.Replace).
    // Throws IOException or UnauthorizedAccessException like WriteBytesAtomic (the .writing file removed first).
    public static void WriteBytesDurable(string path, byte[] bytes, bool keepPrevious)
    {
        string writing = path + WritingSuffix;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = new FileStream(writing, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (keepPrevious && File.Exists(path))
            {
                File.Replace(writing, path, path + PreviousSuffix, ignoreMetadataErrors: true);
                return;
            }
            File.Move(writing, path, overwrite: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DeleteQuietly(writing);
            throw;
        }
    }

    // Phase 6: streams source (shared reading) into destination, hashing while writing, then flushes it to the disk. The upper-case SHA-256 and the
    // size, or the plain reason (InUseReason for a sharing or lock violation); a failed write leaves no destination file. destination is always a
    // launcher-owned working name (.eeh-writing, blob.writing, a fresh set-aside copy): whatever is there is removed first (deleting a planted hard
    // link removes only the link) and the file is made new, so a write never goes through a link into another file (review finding 30).
    public static (string? Sha256, long Size, string? Problem) WriteHashedFrom(string source, string destination)
    {
        try
        {
            using var from = new FileStream(source, FileMode.Open, FileAccess.Read, SharedRead, HashBlockBytes, FileOptions.SequentialScan);
            DeleteQuietly(destination);
            using var to = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, HashBlockBytes);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] block = new byte[HashBlockBytes];
            long total = 0;
            for (int read = from.Read(block, 0, block.Length); read > 0; read = from.Read(block, 0, block.Length))
            {
                to.Write(block, 0, read);
                hash.AppendData(block, 0, read);
                total += read;
            }
            to.Flush(flushToDisk: true);
            return (Convert.ToHexString(hash.GetHashAndReset()), total, null);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DeleteQuietly(destination);
            return (null, 0, IsInUse(problem) ? InUseReason : problem.Message);
        }
    }

    // A sharing or lock violation: another program holds the file open.
    public static bool IsInUse(Exception problem) => problem.HResult is SharingViolationResult or LockViolationResult;

    // Whether the file or folder at path is a link (a reparse point: symbolic link, junction, mount point); false when nothing is there.
    public static bool IsLink(string path)
    {
        try
        {
            var information = new FileInfo(path);
            FileAttributes attributes = information.Exists ? information.Attributes : Directory.Exists(path) ? new DirectoryInfo(path).Attributes : 0;
            return attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Whether a folder is there (not a file).
    public static bool FolderExists(string path) => Directory.Exists(path);

    // Free bytes on the drive holding path; null when Windows cannot say.
    public static long? FreeBytesAt(string path)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)) ?? path).AvailableFreeSpace;
        }
        catch (Exception problem) when (problem is IOException or ArgumentException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FileSystemConnection.FreeBytesAt: could not read the free space for {path}: {problem.Message}");
            return null;
        }
    }

    // Deletes a left-over file (a .writing file of a write that failed or was killed) when it is there; never throws and never logs.
    public static bool DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The full path with every junction, symbolic link and subst drive resolved, for the deepest part of it that exists (the rest is appended as written);
    // the full path as given when nothing of it exists or Windows cannot say. Opens that folder or file with no access rights, so it reads and writes nothing. Never logs.
    public static string FinalPath(string path)
    {
        string full = Path.GetFullPath(path);
        string existing = full;
        var rest = new Stack<string>();
        while (!Directory.Exists(existing) && !File.Exists(existing))
        {
            string? parent = Path.GetDirectoryName(existing);
            if (parent is null)
            {
                return full;
            }
            rest.Push(Path.GetFileName(existing));
            existing = parent;
        }
        string? resolved = OperatingSystem.IsWindows() ? ResolveExisting(existing) : null;
        return resolved is null ? full : Path.Combine([resolved, .. rest]);
    }

    private static string? ResolveExisting(string path)
    {
        using SafeFileHandle handle = CreateFile(path, 0, (uint)SharedRead, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return null;
        }
        char[] buffer = new char[FinalPathCapacity];
        uint length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length)
        {
            return null;
        }
        string resolved = new(buffer, 0, (int)length);
        return resolved.StartsWith(LongUncPrefix, StringComparison.Ordinal) ? @"\\" + resolved[LongUncPrefix.Length..]
            : resolved.StartsWith(LongPrefix, StringComparison.Ordinal) ? resolved[LongPrefix.Length..]
            : resolved;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the other connections, FileSizes by launcher/Core/Actions/ToolsActions.cs and FinalPath by ToolsActions and DataFolderConnection)
}
