// FILE: launcher/Core/Connections/ZipPackageConnection.cs
// WHAT: Write a new local ZIP in an adjacent private file, verify it, then publish without replacing existing files.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.IO.Compression;

namespace EEH.Core.Connections;

internal static class ZipPackageConnection
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // WHY LONG: keep the staged file lifetime, verification, atomic move and cleanup together.
    public static (long Size, string? Sha256, string? Problem) Publish(string output, IEnumerable<(string Name, Func<byte[]> Read)> entries,
        Func<string, string?> verify, CancellationToken cancellation)
    {
        string staging = output + "." + Guid.NewGuid().ToString("N") + ExtractOutputConnection.WritingSuffix;
        bool created = false;
        try
        {
            using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
                WriteEntries(zip, entries, cancellation);
            }
            cancellation.ThrowIfCancellationRequested();
            if (verify(staging) is string problem) throw new FormatException(problem);
            string hash = FileSystemConnection.Sha256OfFile(staging) ?? throw new IOException("The finished ZIP could not be hashed.");
            long size = FileSystemConnection.SizeOf(staging) ?? throw new IOException("The finished ZIP could not be measured.");
            cancellation.ThrowIfCancellationRequested();
            File.Move(staging, output, overwrite: false);
            created = false;
            return (size, hash, null);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return (0, null, problem.Message);
        }
        finally
        {
            if (created) FileSystemConnection.DeleteQuietly(staging);
        }
    }

    private static void WriteEntries(ZipArchive zip, IEnumerable<(string Name, Func<byte[]> Read)> entries,
        CancellationToken cancellation)
    {
        foreach ((string name, Func<byte[]> read) in entries)
        {
            cancellation.ThrowIfCancellationRequested();
            byte[] bytes = read();
            cancellation.ThrowIfCancellationRequested();
            using Stream entry = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
            entry.Write(bytes);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // The package action supplies the checked local entries and archive verification.
}
