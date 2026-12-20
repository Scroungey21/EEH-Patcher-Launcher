// FILE: launcher/Core/Connections/SdkProbeConnection.cs
// WHAT: Finds installed SDKs using paths, registry values and version metadata without running them.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/FileSystemConnection.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Win32;

namespace EEH.Core.Connections;

internal static class SdkProbeConnection
{
    private const int MaximumMetadata = 64 * 1024;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    [SupportedOSPlatform("windows")]
    public static IEnumerable<string> UnityRegistry()
    {
        const string installer = @"Software\Unity Technologies\Installer\Unity";
        foreach (RegistryView view in Views())
        {
            using RegistryKey? key = Open(RegistryHive.CurrentUser, view, installer);
            foreach (string name in new[] { "Location x64", "Location" })
            {
                if (Value(key, name) is { } path)
                {
                    yield return path;
                }
            }
        }
        foreach (string location in UnityUninstall())
        {
            yield return location;
        }
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> UnityUninstall()
    {
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (RegistryView view in Views())
            {
                foreach (string location in UnityUninstallView(hive, view))
                {
                    yield return location;
                }
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> UnityUninstallView(RegistryHive hive, RegistryView view)
    {
        const string uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        using RegistryKey? root = Open(hive, view, uninstall);
        foreach (string name in Names(root))
        {
            using RegistryKey? entry = Open(hive, view, $@"{uninstall}\{name}");
            if (Value(entry, "DisplayName")?.StartsWith("Unity", StringComparison.OrdinalIgnoreCase) == true &&
                Value(entry, "InstallLocation") is { } path)
            {
                yield return path;
            }
        }
    }

    public static IEnumerable<string> UnityKnownFolders()
    {
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programsX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Join(programs, "Unity", "Editor");
        yield return Join(programsX86, "Unity", "Editor");
        yield return Join(programs, "Unity 4.6.3f1", "Editor");
        foreach (string root in new[] { Join(programs, "Unity", "Hub", "Editor"), UnitySecondaryFolder() })
        {
            foreach (string name in FileSystemConnection.FolderNames(root))
            {
                yield return Join(root, name, "Editor");
            }
        }
    }

    private static string UnitySecondaryFolder()
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string? text = BoundedText(Join(folder, "UnityHub", "secondaryInstallPath.json"));
        try
        {
            return text is null ? "" : JsonSerializer.Deserialize<string>(text) ?? "";
        }
        catch (JsonException)
        {
            return "";
        }
    }

    [SupportedOSPlatform("windows")]
    public static IEnumerable<string> JavaRegistry()
    {
        string[] products = ["JDK", "Java Development Kit", "JRE", "Java Runtime Environment"];
        foreach (RegistryView view in Views())
        {
            foreach (string product in products)
            {
                string path = $@"SOFTWARE\JavaSoft\{product}";
                using RegistryKey? root = Open(RegistryHive.LocalMachine, view, path);
                if (Value(root, "CurrentVersion") is not { } version)
                {
                    continue;
                }
                using RegistryKey? release = Open(RegistryHive.LocalMachine, view, $@"{path}\{version}");
                if (Value(release, "JavaHome") is { } home)
                {
                    yield return home;
                }
            }
        }
    }

    [SupportedOSPlatform("windows")]
    public static IEnumerable<string> AndroidRegistry()
    {
        foreach (RegistryView view in Views())
        {
            using RegistryKey? key = Open(RegistryHive.LocalMachine, view, @"SOFTWARE\Android SDK Tools");
            if (Value(key, "Path") is { } path)
            {
                yield return path;
            }
        }
    }

    public static string AndroidKnownFolder() =>
        Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");

    public static IEnumerable<string> FromEnvironment(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? [value] : [];

    public static IEnumerable<string> OnPath(params string[] names) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(Full).OfType<string>()
        .SelectMany(folder => names.Select(name => Join(folder, name))).Where(File.Exists);

    public static string? Full(string? candidate)
    {
        string? path = candidate?.Trim().Trim('"');
        try
        {
            return string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
        }
        catch (Exception problem) when (problem is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    public static string Join(params string[] parts) => Path.Combine(parts);
    public static string? Parent(string path) => Path.GetDirectoryName(path);
    public static string? Extension(string path) => Path.GetExtension(path);
    public static string Name(string path) => Path.GetFileNameWithoutExtension(path);

    public static string? VersionOf(string program)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(program).ProductVersion;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    public static string? Property(string path, string key)
    {
        string? line = BoundedText(path)?.Split('\n').FirstOrDefault(line => line.TrimStart().StartsWith(key + "=", StringComparison.Ordinal));
        return line?.Split('=', 2)[1].Trim().Trim('"');
    }

    public static string? JarVersion(string path)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(path);
            return JarEntryValue(zip, "apktool.properties", "application.version=", StringComparison.Ordinal)
                ?? JarEntryValue(zip, "META-INF/MANIFEST.MF", "Implementation-Version:", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? JarEntryValue(ZipArchive zip, string entryName, string prefix, StringComparison comparison)
    {
        ZipArchiveEntry? entry = zip.GetEntry(entryName);
        if (entry is null || entry.Length > MaximumMetadata)
        {
            return null;
        }

        int length = (int)entry.Length;
        var bytes = new byte[length + 1];
        using Stream stream = entry.Open();
        if (stream.ReadAtLeast(bytes, bytes.Length, false) != length)
        {
            return null;
        }

        string? line = System.Text.Encoding.UTF8.GetString(bytes, 0, length).TrimStart('\uFEFF').Split('\n')
            .FirstOrDefault(line => line.StartsWith(prefix, comparison));
        return line is not null && line[prefix.Length..].Trim() is { Length: > 0 } value ? value : null;
    }

    private static string? BoundedText(string path) =>
        ExtractOutputConnection.ReadBounded(path, MaximumMetadata) is { } bytes ? System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF') : null;

    [SupportedOSPlatform("windows")]
    private static RegistryView[] Views() => [RegistryView.Registry64, RegistryView.Registry32];

    [SupportedOSPlatform("windows")]
    private static RegistryKey? Open(RegistryHive hive, RegistryView view, string path)
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
            return baseKey.OpenSubKey(path);
        }
        catch (Exception problem) when (problem is IOException or SecurityException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [SupportedOSPlatform("windows")]
    private static string? Value(RegistryKey? key, string name)
    {
        try
        {
            return key?.GetValue(name) as string;
        }
        catch (Exception problem) when (problem is IOException or SecurityException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<string> Names(RegistryKey? key)
    {
        try
        {
            return key?.GetSubKeyNames() ?? [];
        }
        catch (Exception problem) when (problem is IOException or SecurityException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Read on demand by the SDK checks.
}
