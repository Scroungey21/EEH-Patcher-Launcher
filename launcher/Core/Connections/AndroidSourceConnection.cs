// FILE: launcher/Core/Connections/AndroidSourceConnection.cs
// WHAT: The user's Android source files and folders, read only (BUILD_PROMPT 5.1 sources 1, 3, 4): a chosen path made absolute, whether a chosen file or folder exists, the scan of a folder (its top level and Android\obb\<package>\ only) for .apk and .obb files with their sizes, and the one streamed transfer every source uses: 1 MiB blocks into a file the import folder does not yet hold, SHA-256 computed while writing, the length checked, a cancel between blocks, a full disk and a file another program holds open told apart, and the partial file deleted on anything but success.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the block size and the disk-full error codes are the constants in SETUP. Source files are opened for reading with sharing and never written, moved or deleted.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Security.Cryptography;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class AndroidSourceConnection
{
    private const int BlockBytes = 1024 * 1024;
    private const FileShare SharedRead = FileShare.ReadWrite | FileShare.Delete;
    private const int DiskFullResult = unchecked((int)0x80070070);
    private const int HandleDiskFullResult = unchecked((int)0x80070027);
    private const string ApkPattern = "*.apk";
    private const string ObbPattern = "*.obb";
    private const int SharingViolationResult = unchecked((int)0x80070020);
    private const int LockViolationResult = unchecked((int)0x80070021);

    // Why a source could not be read when another program holds it open (a browser still writing the download): never "damaged".
    public const string InUse = "it is open in another program (perhaps still downloading); close it or wait until it has finished, then try again";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // A chosen path made absolute (trimmed; relative to the working folder); null when it is not a valid path. Also the adb connection's (a given adb.exe).
    public static string? FullPathOf(string path)
    {
        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch (Exception problem) when (problem is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static bool FileExists(string path) => File.Exists(path);

    public static bool FolderExists(string folder) => Directory.Exists(folder);

    // The folder that holds a file (where an APK import looks for its OBB and splits); null for a root.
    public static string? FolderOf(string path) => Path.GetDirectoryName(path);

    // The .apk and .obb files at the folder's top level and the .obb files in <folder>\Android\obb\<obbFolder>\ (no other recursion), as (full path,
    // file name, size); null when the folder does not exist or cannot be listed.
    public static IReadOnlyList<(string Path, string Name, long Size)>? ScanFolder(string folder, string obbFolder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return null;
            }
            var top = new DirectoryInfo(folder);
            var obbs = new DirectoryInfo(Path.Combine(folder, "Android", "obb", obbFolder));
            IEnumerable<FileInfo> files = top.GetFiles(ApkPattern).Concat(top.GetFiles(ObbPattern)).Concat(obbs.Exists ? obbs.GetFiles(ObbPattern) : []);
            List<(string, string, long)> found = files.Select(file => (file.FullName, file.Name, file.Length)).ToList();
            DataFolderConnection.AppendLogLine($"AndroidSourceConnection.ScanFolder: {found.Count} APK and OBB files in {folder}");
            return found;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"AndroidSourceConnection.ScanFolder: could not list {folder}: {problem.Message}");
            return null;
        }
    }

    // Streams a source file (opened for reading with sharing) into destination, which must not exist yet.
    public static TransferOutcome TransferFile(string source, string destination, Action<long>? copied, CancellationToken cancellation)
    {
        try
        {
            using var from = new FileStream(source, FileMode.Open, FileAccess.Read, SharedRead, BlockBytes, FileOptions.SequentialScan);
            TransferOutcome outcome = TransferStream(from, from.Length, destination, copied, cancellation);
            DataFolderConnection.AppendLogLine($"AndroidSourceConnection.TransferFile: {source} to {destination}: {(outcome.Ok ? $"{outcome.Size} bytes, {outcome.Sha256}" : outcome.Problem ?? "stopped")}");
            return outcome;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"AndroidSourceConnection.TransferFile: could not read {source}: {problem.Message}");
            return new TransferOutcome(false, 0, null, Problem: ReadProblemOf(problem, problem.Message));
        }
    }

    // Streams from into destination (FileMode.CreateNew) in 1 MiB blocks, hashing while writing; expectedLength must be met exactly. observe sees each
    // block (the archive connection's CRC check). On a cancel, a full disk, a short or long stream or any read or write error the partial file is deleted;
    // a destination that already exists is refused and left as it is.
    public static TransferOutcome TransferStream(Stream from, long expectedLength, string destination, Action<long>? copied, CancellationToken cancellation, Action<byte[], int>? observe = null)
    {
        FileStream to;
        try
        {
            to = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, BlockBytes, FileOptions.SequentialScan);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return new TransferOutcome(false, 0, null, DiskFull: IsDiskFull(problem), Problem: problem.Message);
        }
        TransferOutcome outcome;
        using (to)
        {
            try
            {
                outcome = Pump(from, expectedLength, to, copied, cancellation, observe);
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                outcome = new TransferOutcome(false, 0, null, DiskFull: IsDiskFull(problem), Problem: ReadProblemOf(problem, problem.Message));
            }
        }
        if (!outcome.Ok)
        {
            FileSystemConnection.DeleteQuietly(destination);
        }
        return outcome;
    }

    private static bool IsDiskFull(Exception problem) => problem.HResult is DiskFullResult or HandleDiskFullResult;

    // InUse for a sharing or lock violation (another program holds the file), otherwise the caller's own sentence.
    public static string ReadProblemOf(Exception problem, string otherwise) => problem.HResult is SharingViolationResult or LockViolationResult ? InUse : otherwise;

    private static TransferOutcome Pump(Stream from, long expectedLength, FileStream to, Action<long>? copied, CancellationToken cancellation, Action<byte[], int>? observe)
    {
        byte[] block = new byte[BlockBytes];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        copied?.Invoke(0);
        for (int read = 0; ; total += read)
        {
            if (cancellation.IsCancellationRequested)
            {
                return new TransferOutcome(false, total, null, Cancelled: true);
            }
            read = from.Read(block, 0, block.Length);
            if (read == 0 || total + read > expectedLength)
            {
                return read == 0 && total == expectedLength ? new TransferOutcome(true, total, Convert.ToHexString(hash.GetHashAndReset()))
                    : new TransferOutcome(false, total, null, Problem: $"it holds {(read == 0 ? total : total + read)}{(read == 0 ? "" : " or more")} bytes, not the {expectedLength} it declares");
            }
            to.Write(block, 0, read);
            hash.AppendData(block, 0, read);
            observe?.Invoke(block, read);
            copied?.Invoke(total + read);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidSourceActions.cs, launcher/Core/Connections/AndroidArchiveConnection.cs and launcher/Core/Connections/AndroidDebugBridgeConnection.cs)
}
