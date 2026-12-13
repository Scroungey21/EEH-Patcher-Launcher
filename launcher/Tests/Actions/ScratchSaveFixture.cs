// FILE: launcher/Tests/Actions/ScratchSaveFixture.cs
// WHAT: One scratch save for a test: a fresh key under HKCU\Software\EEHRestorationTest\tests-<pid>\ and a scratch LocalLow folder (TestSaveLocation.Unique), seeded from a rewritten copy of restoration/fixtures/returning_l14 (never the original file, which names the real key) or from reg.exe "add" values (a wrapping REG_BINARY, a REG_DWORD, strings) and Microsoft.Win32 for a text value with a line break, with eeh_local.db and a Logs folder; reads the live save back (export text, canonical lines, db bytes); wipes the data folder's profile store, save backups, session files and work folder before and after; deletes its key on Dispose.
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Rules/SaveLocationRules.cs, launcher/Tests/TestSaveLocation.cs, launcher/Tests/TestDataFolder.cs

using System.Diagnostics;
using System.Text;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public sealed class ScratchSaveFixture : IDisposable
{
    public const string RealLongKey = @"HKEY_CURRENT_USER\Software\Zadzen Games\Elements: Epic Heroes";
    private static readonly string[] DataFolderParts = ["profiles", @"backups\saves", @"backups\deleted-profiles", @"backups\flags", "mods", @"backups\mods", "work", "session.sentinel", "session.lock", "settings.json"];

    public ScratchSaveFixture(string name)
    {
        Location = TestSaveLocation.Unique(name);
        Assert.StartsWith(TestSaveLocation.ScratchRoot + @"\", Location.Key, StringComparison.OrdinalIgnoreCase);
        CleanDataFolder();
        Directory.CreateDirectory(Location.PersistentFolder);
    }

    public SaveLocation Location { get; }

    public string Folder => Location.PersistentFolder;

    public string DatabasePath => Path.Combine(Folder, "eeh_local.db");

    // restoration/fixtures/returning_l14, found above the test binaries; null when this checkout has none.
    public static string? FixtureFolder()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string candidate = Path.Combine(folder.FullName, "restoration", "fixtures", "returning_l14");
            if (File.Exists(Path.Combine(candidate, "save_registry.reg")))
            {
                return candidate;
            }
        }
        return null;
    }

    // The fixture save (the real save's twin): its .reg rewritten to this key in a copy, imported, its db copied, plus a Logs folder.
    public void SeedFixture()
    {
        string? fixture = FixtureFolder();
        Assert.SkipUnless(fixture is not null, "restoration/fixtures/returning_l14 is not in this checkout");
        ImportRewritten(Path.Combine(fixture!, "save_registry.reg"));
        File.Copy(Path.Combine(fixture!, "persistent", "eeh_local.db"), DatabasePath, overwrite: true);
        WriteLogs();
    }

    // A save different from the fixture, made with reg.exe add: a REG_BINARY long enough to wrap, a REG_DWORD and two strings (variant changes them).
    public void SeedSynthetic(int variant)
    {
        string binary = string.Concat(Enumerable.Range(0, 120).Select(index => ((index + variant) % 256).ToString("x2")));
        Assert.Equal(0, Reg("add", Location.Key, "/v", "Blob_h1", "/t", "REG_BINARY", "/d", binary, "/f"));
        Assert.Equal(0, Reg("add", Location.Key, "/v", "Gold_h2", "/t", "REG_DWORD", "/d", (100 + variant).ToString(), "/f"));
        Assert.Equal(0, Reg("add", Location.Key, "/v", "Name_h3", "/t", "REG_SZ", "/d", $"Hero {variant}", "/f"));
        Assert.Equal(0, Reg("add", Location.Key, "/v", "Quote \"odd\" \\ name", "/t", "REG_SZ", "/d", "va\"l\\ue", "/f"));
        File.WriteAllBytes(DatabasePath, Encoding.ASCII.GetBytes($"synthetic database {variant}"));
        WriteLogs();
    }

    // A REG_SZ written through Microsoft.Win32 (reg.exe add cannot hold a line break), only below the scratch root.
    public void SetString(string name, string value)
    {
        string path = SaveLocationRules.NormalizedKey(Location.Key)["HKCU\\".Length..];
        Assert.StartsWith(TestSaveLocation.ScratchRoot["HKCU\\".Length..] + "\\", path, StringComparison.OrdinalIgnoreCase);
        using Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path);
        key.SetValue(name, value, Microsoft.Win32.RegistryValueKind.String);
    }

    private void WriteLogs()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "Logs"));
        File.WriteAllText(Path.Combine(Folder, "Logs", "Log#12-06-2026.txt"), "a day log, never part of the save");
    }

    // Imports a SaveGuard .reg into this scratch key through a copy whose key line is rewritten; refuses a copy that still names the real key.
    public void ImportRewritten(string regFile)
    {
        string text = File.ReadAllText(regFile, Encoding.Unicode);
        Assert.Equal(1, CountOf(text, "[" + RealLongKey + "]"));
        string copyText = text.Replace("[" + RealLongKey + "]", "[" + SaveLocationRules.FullKeyName(Location.Key) + "]");
        Assert.DoesNotContain("[" + RealLongKey, copyText, StringComparison.OrdinalIgnoreCase);
        string copy = Path.Combine(TestSaveLocation.RunFolder, $"seed-{Guid.NewGuid():N}.reg");
        File.WriteAllText(copy, copyText, new UnicodeEncoding(false, true));
        Assert.Equal(0, Reg("import", copy));
        File.Delete(copy);
    }

    private static int CountOf(string text, string part)
    {
        int count = 0;
        for (int index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + 1, StringComparison.Ordinal))
        {
            count++;
        }
        return count;
    }

    // The live scratch key as reg.exe exports it (null when the key does not exist).
    public string? ExportText()
    {
        string file = Path.Combine(TestSaveLocation.RunFolder, $"check-{Guid.NewGuid():N}.reg");
        try
        {
            return Reg("export", Location.Key, file, "/y") == 0 ? File.ReadAllText(file, Encoding.Unicode) : null;
        }
        finally
        {
            File.Delete(file);
        }
    }

    // saveload.py's comparison: the canonical lines with the key line, joined; plus the db bytes as hex ("none" when absent).
    public string State()
    {
        string? text = ExportText();
        string lines = text is null ? "no key" : SaveRules.LinesSha256(SaveRules.CanonicalLines(text));
        string database = File.Exists(DatabasePath) ? Convert.ToHexString(File.ReadAllBytes(DatabasePath)) : "none";
        return $"{lines}|{database}";
    }

    public bool KeyExists() => Reg("query", Location.Key) == 0;

    public static int Reg(params string[] arguments)
    {
        foreach (string argument in arguments.Where(argument => argument.StartsWith("HK", StringComparison.OrdinalIgnoreCase)))
        {
            Assert.StartsWith(TestSaveLocation.ScratchRoot + @"\", argument, StringComparison.OrdinalIgnoreCase);
        }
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

    // Removes the data folder's profile store, save backups, session files, work folder and settings (the one process-wide test data folder).
    public static void CleanDataFolder()
    {
        foreach (string part in DataFolderParts)
        {
            string path = Path.Combine(TestDataFolder.Folder, part);
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    public void Dispose()
    {
        Reg("delete", Location.Key, "/f");
        CleanDataFolder();
        try
        {
            Directory.Delete(Path.GetDirectoryName(Location.PersistentFolder)!, recursive: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }
    }
}
