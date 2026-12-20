// FILE: launcher/Core/Connections/WindowsTextureStageConnection.cs
// WHAT: Owns temporary local copies of Windows asset containers and the private mod ZIP used only for installation.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/DataFolderConnection.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.IO.Compression;

namespace EEH.Core.Connections;

internal sealed class WindowsTextureStageConnection : IDisposable
{
    public string Folder { get; }
    public string ZipPath => Path.Combine(Folder, "local-texture-mod.zip");

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private WindowsTextureStageConnection(string folder) => Folder = folder;

    public static WindowsTextureStageConnection? Create()
    {
        try
        {
            return new WindowsTextureStageConnection(Directory.CreateTempSubdirectory("eeh-windows-textures-").FullName);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"WindowsTextureStageConnection.Create: {problem.Message}");
            return null;
        }
    }

    public string ContainerPath(string name) => Path.Combine(Folder, name);

    public (string? Sha256, long Size, string? Problem) CopyContainer(string source, string name) =>
        FileSystemConnection.WriteHashedFrom(source, ContainerPath(name));

    public void WriteImage(string name, long offset, byte[] pixels)
    {
        try
        {
            using var output = new FileStream(ContainerPath(name), FileMode.Open, FileAccess.Write, FileShare.None);
            if (offset < 0 || pixels.LongLength > output.Length - offset)
                throw new FormatException("The texture image is outside the staged Unity container.");
            output.Position = offset;
            output.Write(pixels);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            throw new FormatException($"{name} could not be edited in the private stage: {problem.Message}", problem);
        }
    }

    public string? WriteZip(string manifestName, byte[] manifest, IEnumerable<(string Entry, string Source)> containers,
        CancellationToken cancellation)
    {
        try
        {
            using var file = new FileStream(ZipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var zip = new ZipArchive(file, ZipArchiveMode.Create);
            using (Stream entry = zip.CreateEntry(manifestName, CompressionLevel.NoCompression).Open())
                entry.Write(manifest);
            foreach ((string entryName, string source) in containers)
            {
                cancellation.ThrowIfCancellationRequested();
                using var input = new FileStream(ContainerPath(source), FileMode.Open, FileAccess.Read, FileShare.Read);
                using Stream entry = zip.CreateEntry(entryName, CompressionLevel.NoCompression).Open();
                input.CopyToAsync(entry, cancellation).GetAwaiter().GetResult();
            }
            return null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return problem.Message;
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(Folder, recursive: true); }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"WindowsTextureStageConnection.Dispose: {Folder}: {problem.Message}");
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // WindowsTextureModActions owns the stage for the duration of local preparation and installation.
}
