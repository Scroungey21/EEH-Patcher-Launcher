// FILE: launcher/Tests/RealSaveWatch.cs
// WHAT: An assembly fixture that proves the test run left the real save alone: a check that the save overrides name this run's scratch key and folder (any spelling of the real key, or the real folder, is refused), a read-only reg.exe export of the real key and a hash of the real eeh_local.db at start and again at the end, failing the run on any difference; at the end it also deletes this run's scratch keys and folder.
// ROLE: Tests
// TALKS TO: launcher/Tests/TestSaveLocation.cs, launcher/Core/Rules/SaveLocationRules.cs

using System.Diagnostics;
using System.Security.Cryptography;
using EEH.Core.Rules;
using EEH.Tests;
using Xunit;

[assembly: AssemblyFixture(typeof(RealSaveWatch))]

namespace EEH.Tests;

// Read only on the real save: "reg export" never writes the key. The comparison is the raw export bytes (two exports of an unchanged key are byte
// identical, proved on a scratch key in the Phase 3 design stage), the db bytes and whether each exists.
public sealed class RealSaveWatch : IDisposable
{
    private static readonly string RealFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Zadzen Games", "Elements_ Epic Heroes");

    private readonly string start;

    public RealSaveWatch()
    {
        string? problem = OverrideProblem(Environment.GetEnvironmentVariable(TestSaveLocation.KeyVariable), Environment.GetEnvironmentVariable(TestSaveLocation.FolderVariable));
        if (problem is not null)
        {
            throw new InvalidOperationException(problem + " The tests refuse to run.");
        }
        start = Snapshot();
    }

    // Why the overrides of this run are not the scratch save TestSaveLocation set (its module initializer runs before this fixture), or null: the key
    // must be the run's own scratch key in any spelling (HKEY_CURRENT_USER\, spaces, case) and lie below the scratch root, and the folder must be the
    // run's scratch folder, never the real one.
    internal static string? OverrideProblem(string? key, string? folder)
    {
        if (key is null || !SaveLocationRules.SameKey(key, TestSaveLocation.Default.Key)
            || !SaveLocationRules.NormalizedKey(key).StartsWith(TestSaveLocation.ScratchRoot + @"\", StringComparison.OrdinalIgnoreCase))
        {
            return $"EEH_SAVE_KEY is \"{key}\", not this run's scratch key {TestSaveLocation.Default.Key}.";
        }
        if (folder is null || !SaveLocationRules.SameFolder(folder, TestSaveLocation.Default.PersistentFolder) || SaveLocationRules.SameFolder(folder, RealFolder))
        {
            return $"EEH_SAVE_FOLDER is \"{folder}\", not this run's scratch folder {TestSaveLocation.Default.PersistentFolder}.";
        }
        return null;
    }

    public void Dispose()
    {
        string end = Snapshot();
        RunReg("delete", TestSaveLocation.RunKey, "/f");
        try
        {
            Directory.Delete(TestSaveLocation.RunFolder, recursive: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }
        if (start != end)
        {
            throw new InvalidOperationException($"The real save changed during the test run: before {start}, after {end}.");
        }
    }

    // "key:<sha of the export>|db:<sha>" with "absent" for a missing key or db.
    private static string Snapshot()
    {
        string file = Path.Combine(Path.GetTempPath(), $"eeh-tests-realwatch-{Environment.ProcessId}-{Guid.NewGuid():N}.reg");
        try
        {
            bool exported = RunReg("export", TestSaveLocation.RealKey, file, "/y") == 0 && File.Exists(file);
            string key = exported ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))) : "absent";
            string database = Path.Combine(RealFolder, "eeh_local.db");
            string db = File.Exists(database) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(database))) : "absent";
            return $"key:{key}|db:{db}";
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static int RunReg(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe")) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using Process process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }
}
