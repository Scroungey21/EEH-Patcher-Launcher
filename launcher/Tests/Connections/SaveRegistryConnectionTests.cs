// FILE: launcher/Tests/Connections/SaveRegistryConnectionTests.cs
// WHAT: Tests the save registry connection on scratch keys only: an export, delete and import round trip is byte identical (REG_BINARY wrapping, REG_DWORD, quoted names, the colon and space of the key name), the fixture's .reg (which names the real key) is imported only into the scratch target, KeyExists, the refusals (a target outside HKCU\Software\, a key line outside the file's key, a key-deleting line, text not moved to the target) write nothing, and an export with a line break inside a text value fails the import check.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/SaveRegistryConnection.cs, launcher/Core/Rules/SaveRules.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Tests/TestSaveLocation.cs, launcher/Core/Rules/SaveLocationRules.cs

using System.Text;
using EEH.Core.Connections;
using EEH.Core.Rules;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class SaveRegistryConnectionTests
{
    private static string WorkFolder() => Path.Combine(TestSaveLocation.RunFolder, "work-" + Guid.NewGuid().ToString("N"));

    private static string TempFile(string name) => Path.Combine(TestSaveLocation.RunFolder, $"{name}-{Guid.NewGuid():N}.reg");

    // The way the core imports a file: read, moved to the target by SaveRules.Retargeted, then given to the connection.
    private static (bool Ok, string? Problem) ImportFile(string file, string key)
    {
        string text = SaveRegistryConnection.ReadText(file)!;
        (string? copy, string? problem) = SaveRules.Retargeted(text, SaveLocationRules.FullKeyName(key));
        return copy is null ? (false, problem) : SaveRegistryConnection.Import(copy, SaveLocationRules.FullKeyName(key), WorkFolder());
    }

    [Fact]
    public void ExportDeleteImportIsByteIdentical()
    {
        using var save = new ScratchSaveFixture("roundtrip");
        save.SeedSynthetic(3);
        string first = TempFile("first");
        string second = TempFile("second");
        Assert.True(SaveRegistryConnection.Export(save.Location.Key, first).Ok);
        Assert.True(SaveRegistryConnection.Delete(save.Location.Key).Ok);
        Assert.False(SaveRegistryConnection.KeyExists(save.Location.Key));
        Assert.True(ImportFile(first, save.Location.Key).Ok);
        Assert.True(SaveRegistryConnection.KeyExists(save.Location.Key));
        Assert.True(SaveRegistryConnection.Export(save.Location.Key, second).Ok);
        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));
        File.Delete(first);
        File.Delete(second);
    }

    [Fact]
    public void TheFixtureFileIsImportedOnlyIntoTheScratchTarget()
    {
        string? fixture = ScratchSaveFixture.FixtureFolder();
        Assert.SkipUnless(fixture is not null, "restoration/fixtures/returning_l14 is not in this checkout");
        using var save = new ScratchSaveFixture("fixture-import");
        string source = Path.Combine(fixture!, "save_registry.reg");
        Assert.True(ImportFile(source, save.Location.Key).Ok);
        string exported = save.ExportText()!;
        string original = File.ReadAllText(source, Encoding.Unicode);
        Assert.Equal(SaveRules.FingerprintOf(original, null).RegistryValuesSha256, SaveRules.FingerprintOf(exported, null).RegistryValuesSha256);
        Assert.Equal(SaveLocationRules.FullKeyName(save.Location.Key), SaveRules.RootKeyOf(exported));
    }

    // Only keys that do not exist are named, so even a broken refusal could not remove anything.
    [Theory]
    [InlineData(@"HKLM\Software\EEHRestorationTest\never")]
    [InlineData(@"HKCU\EEHRestorationTestOutside\never")]
    public void ATargetOutsideSoftwareIsRefused(string target)
    {
        string file = TempFile("outside");
        File.WriteAllText(file, SaveRules.HeaderLine + "\r\n\r\n[HKEY_CURRENT_USER\\Software\\EEHRestorationTest\\never]\r\n\"v\"=dword:00000001\r\n", new UnicodeEncoding(false, true));
        Assert.Contains("refused", ImportFile(file, target).Problem);
        Assert.Contains("refused", SaveRegistryConnection.Delete(target).Problem);
        File.Delete(file);
    }

    [Theory]
    [InlineData("[HKEY_CURRENT_USER\\Software\\EEHRestorationTest\\elsewhere]")]
    [InlineData("[HKEY_CURRENT_USER\\Software\\EEHRestorationTest\\sourceX]")]
    [InlineData("[-HKEY_CURRENT_USER\\Software\\EEHRestorationTest\\source\\Sub]")]
    public void AFileReachingOutsideItsKeyIsRefusedAndWritesNothing(string badLine)
    {
        using var save = new ScratchSaveFixture("refused");
        string file = TempFile("bad");
        string text = SaveRules.HeaderLine + "\r\n\r\n[HKEY_CURRENT_USER\\Software\\EEHRestorationTest\\source]\r\n\"v\"=dword:00000001\r\n\r\n" + badLine + "\r\n\"w\"=dword:00000002\r\n";
        File.WriteAllText(file, text, new UnicodeEncoding(false, true));
        (bool ok, string? problem) = ImportFile(file, save.Location.Key);
        Assert.False(ok);
        Assert.NotNull(problem);
        Assert.False(save.KeyExists());
        Assert.Equal(1, ScratchSaveFixture.Reg("query", TestSaveLocation.ScratchRoot + @"\elsewhere"));
        File.Delete(file);
    }

    // The connection's last-resort guard: text that was not moved to the target (it still names its own key) is never given to reg.exe.
    [Fact]
    public void TextNotMovedToTheTargetIsRefusedByTheConnection()
    {
        using var save = new ScratchSaveFixture("guard");
        string text = SaveRules.HeaderLine + "\r\n\r\n[HKEY_CURRENT_USER\\Software\\EEHRestorationTest\\elsewhere]\r\n\"v\"=dword:00000001\r\n";
        (bool ok, string? problem) = SaveRegistryConnection.Import(text, SaveLocationRules.FullKeyName(save.Location.Key), WorkFolder());
        Assert.False(ok);
        Assert.Contains("refused", problem);
        Assert.False(save.KeyExists());
        Assert.Equal(1, ScratchSaveFixture.Reg("query", TestSaveLocation.ScratchRoot + @"\elsewhere"));
    }

    // A text value holding a line break is exported by reg.exe as it is and cannot be imported back (proved on a scratch key in the Phase 3 fix stage):
    // the import check names it, so a backup of such a save is refused instead of kept as a backup that cannot be put back.
    [Theory]
    [InlineData("a\nb")]
    [InlineData("a\r\nb")]
    [InlineData("a\rb")]
    [InlineData("x\n[HKEY_CURRENT_USER\\Software\\EEHRestorationTest\\elsewhere]")]
    public void AnExportWithALineBreakInAValueFailsTheImportCheck(string value)
    {
        using var save = new ScratchSaveFixture("multiline");
        save.SeedSynthetic(1);
        save.SetString("note", value);
        string file = TempFile("multiline");
        Assert.True(SaveRegistryConnection.Export(save.Location.Key, file).Ok);
        string? problem = SaveRules.RegistryProblem(SaveRegistryConnection.ReadText(file)!);
        Assert.NotNull(problem);
        Assert.True(problem.Contains("line break") || problem.Contains("outside its first key"), problem);
        File.Delete(file);
    }

    [Fact]
    public void AMissingKeyIsReportedAsMissing()
    {
        Assert.False(SaveRegistryConnection.KeyExists(TestSaveLocation.RunKey + @"\never-made"));
    }
}
