// FILE: launcher/Tests/Actions/GameFolderFixture.cs
// WHAT: Builds a fake game install in a temporary folder (epic.exe, epic_Data with mainData and the Managed DLLs, the game log, two plain data files, and optionally restoration\ with a BOM baseline, staging, verify runs and deploy backups); builds real .NET assemblies for deploy backups; hashes a file or the whole install; deletes it on Dispose.
// ROLE: Tests
// TALKS TO: nothing
// EDIT HERE: the file contents are the byte constants at the top; every hash is computed from them, so a test never hard-codes one.

using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text;

namespace EEH.Tests;

public sealed class GameFolderFixture : IDisposable
{
    // The first 32 bytes of the real epic_Data\mainData (format 9, "4.6.3f1"), then zeros up to 64.
    public static readonly byte[] MainDataHeader =
    [
        0x00, 0x00, 0x15, 0x87, 0x00, 0x11, 0x5B, 0x30, 0x00, 0x00, 0x00, 0x09, 0x00, 0x00, 0x15, 0xA0,
        0x00, 0x00, 0x00, 0x00, 0x34, 0x2E, 0x36, 0x2E, 0x33, 0x66, 0x31, 0x00, 0x05, 0x00, 0x00, 0x00,
        .. new byte[32],
    ];

    public static readonly byte[] OriginalBuild = "original Assembly-CSharp"u8.ToArray();
    public static readonly byte[] CurrentBuild = "current patched Assembly-CSharp"u8.ToArray();
    public static readonly byte[] EarlierBuild = "earlier patched Assembly-CSharp"u8.ToArray();
    public static readonly byte[] HelperBuild = "EEHOffline helper"u8.ToArray();
    public const string RunName = "20261205_193835_verify_build";
    public const string BaselineName = "baseline_20261205_174743";
    public const string LivePath = "epic_Data/Managed/Assembly-CSharp.dll";
    public const string OriginalPath = "epic_Data/Managed/Assembly-CSharp.dll.orig";
    public const string HelperPath = "epic_Data/Managed/EEHOffline.dll";

    // The baseline lists these, in this order (like the real manifest, the live DLL there is an earlier build and the log an older one).
    public static readonly string[] BaselinePaths =
    [
        "epic.exe", "epic_Data/mainData", "epic_Data/level0", "epic_Data/sharedassets0.assets",
        LivePath, "epic_Data/Managed/Assembly-CSharp.dll.orig", "epic_Data/Managed/EEHOffline.dll", "epic_Data/output_log.txt",
    ];

    public string Folder { get; }

    public string Restoration => Path.Combine(Folder, "restoration");

    // parent: the folder to build the install in (a test's own disposable folder); the system temporary folder when null.
    public GameFolderFixture(bool withRestoration = true, string? parent = null)
    {
        Folder = Path.Combine(parent ?? Path.GetTempPath(), $"eeh-fixture-{Guid.NewGuid():N}");
        WriteGameFile("epic.exe", ExecutableHeader(0x014C));
        WriteGameFile("epic_Data/mainData", MainDataHeader);
        WriteGameFile("epic_Data/level0", "level zero"u8.ToArray());
        WriteGameFile("epic_Data/sharedassets0.assets", "shared assets"u8.ToArray());
        WriteGameFile("epic_Data/Managed/Assembly-CSharp.dll.orig", OriginalBuild);
        WriteGameFile("epic_Data/Managed/EEHOffline.dll", HelperBuild);
        WriteGameFile("epic_Data/output_log.txt", "Initialize engine version: 4.6.3f1\n"u8.ToArray());
        WriteGameFile(LivePath, EarlierBuild);
        if (withRestoration)
        {
            WriteBaseline(BaselinePaths.Select(path => (path, File.ReadAllBytes(GamePath(path)))));
        }
    }

    // A 128-byte executable start: "MZ", the PE offset 0x40 at 0x3C, "PE\0\0", then the machine field.
    public static byte[] ExecutableHeader(ushort machine)
    {
        byte[] start = new byte[128];
        start[0] = (byte)'M';
        start[1] = (byte)'Z';
        start[0x3C] = 0x40;
        "PE\0\0"u8.CopyTo(start.AsSpan(0x40));
        start[0x44] = (byte)(machine & 0xFF);
        start[0x45] = (byte)(machine >> 8);
        return start;
    }

    // A real .NET assembly named name (the deploy-backup check reads the name in its metadata), with one empty public type named after marker so two
    // builds of one name differ. Built in memory with PersistedAssemblyBuilder; nothing is downloaded.
    public static byte[] AssemblyBuild(string name, string marker)
    {
        var builder = new PersistedAssemblyBuilder(new AssemblyName(name), typeof(object).Assembly);
        ModuleBuilder module = builder.DefineDynamicModule(name);
        module.DefineType($"Marker{marker}", TypeAttributes.Public | TypeAttributes.Class).CreateType();
        using var stream = new MemoryStream();
        builder.Save(stream);
        return stream.ToArray();
    }

    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public string GamePath(string relative) => Path.Combine(Folder, relative.Replace('/', Path.DirectorySeparatorChar));

    // The SHA-256 of a game file, or null when it is missing.
    public string? HashOfGameFile(string relative)
    {
        string path = GamePath(relative);
        return File.Exists(path) ? Hash(File.ReadAllBytes(path)) : null;
    }

    // Every file of the install (restoration included) with its SHA-256, for "nothing else changed" checks.
    public IReadOnlyDictionary<string, string> Snapshot()
    {
        return Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(Folder, path), path => Hash(File.ReadAllBytes(path)), StringComparer.OrdinalIgnoreCase);
    }
    public void WriteGameFile(string relative, byte[] bytes)
    {
        string path = GamePath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    // restoration\backups\baseline_...\game_files_manifest.json, written with a UTF-8 BOM like the real one.
    public void WriteBaseline(IEnumerable<(string Path, byte[] Bytes)> files)
    {
        var rows = files.Select(file => $"{{\"path\":\"{file.Path}\",\"size\":{file.Bytes.Length},\"mtime\":1764950000.0,\"sha256\":\"{Hash(file.Bytes)}\"}}");
        WriteBaselineText("[\n" + string.Join(",\n", rows) + "\n]");
    }

    public void WriteBaselineText(string text)
    {
        string folder = Path.Combine(Restoration, "backups", BaselineName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "game_files_manifest.json"), text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    // A deploy backup restoration\backups\live_<stamp>\ holding the Assembly-CSharp.dll a deploy replaced.
    public void WriteDeployBackup(string stamp, byte[] replaced)
    {
        string folder = Path.Combine(Restoration, "backups", $"live_{stamp}");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "Assembly-CSharp.dll"), replaced);
    }

    // A verify run in the real shapes and the real order: the staged build, its report and the built helper (staging\helper-bin) first, then the run's
    // patch_report.json, patcher.log and result.json (result.json last, as verify_build.py writes it).
    public void WriteVerifyRun(byte[] staged, bool everyCheckPasses = true, int failed = 0, byte[]? source = null, bool reportInStaging = true, byte[]? stagedHelper = null)
    {
        string run = Path.Combine(Restoration, "runs", RunName);
        string staging = Path.Combine(Restoration, "staging");
        Directory.CreateDirectory(run);
        Directory.CreateDirectory(Path.Combine(staging, "helper-bin"));
        string report = Report(source ?? OriginalBuild, failed);
        File.WriteAllBytes(Path.Combine(staging, "Assembly-CSharp.dll"), staged);
        File.WriteAllText(Path.Combine(staging, "patch_report.json"), reportInStaging ? report : report + " ");
        File.WriteAllBytes(Path.Combine(staging, "helper-bin", "EEHOffline.dll"), stagedHelper ?? HelperBuild);
        File.WriteAllText(Path.Combine(run, "patch_report.json"), report);
        File.WriteAllText(Path.Combine(run, "patcher.log"), "[report] 3 applied, 1 no-op, 0 failed\n");
        string check = everyCheckPasses ? "true" : "false";
        File.WriteAllText(Path.Combine(run, "result.json"),
            $"{{\n  \"patcher_build\": true,\n  \"helper_build\": true,\n  \"patcher_ran\": true,\n  \"il_valid\": true,\n  \"patched_matches_live\": {check},\n" +
            $"  \"helper_matches_live\": true,\n  \"patches\": {{\n    \"applied\": 3,\n    \"no-op\": 1,\n    \"failed\": {failed}\n  }}\n}}");
    }

    private static string Report(byte[] source, int failed)
    {
        string[] statuses = ["applied", "applied", "applied", "no-op", .. Enumerable.Repeat("failed", failed)];
        var patches = statuses.Select((status, index) => $"{{\"name\": \"Patch{index}\", \"status\": \"{status}\", \"error\": null, \"changedMethods\": []}}");
        return $"{{\"source\": \"C:\\\\game\\\\Assembly-CSharp.dll.orig\", \"sourceSha256\": \"{Hash(source).ToLowerInvariant()}\", " +
            $"\"output\": \"C:\\\\staging\\\\Assembly-CSharp.dll\", \"patches\": [{string.Join(", ", patches)}]}}";
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
