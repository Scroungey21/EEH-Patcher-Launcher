// FILE: launcher/Tests/Rules/SaveRulesTests.cs
// WHAT: Tests the save rules: Python splitlines breaks (\r, \r\n, \x85, \u2028), the canonical lines and their hash against the fixture vector of restoration/fixtures/returning_l14 (959 values), the values hash that ignores the key name, the root key, which .reg texts the core refuses to import, the fingerprint of a missing key, when two saves are the same, and had_key.txt.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/SaveRules.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Tests/Actions/ScratchSaveFixture.cs

using System.Text;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class SaveRulesTests
{
    private const string FixtureLinesSha256 = "8D96054B0FCED3F93888A94A43EBE2D415CAD700A452EC6420E6E0E01AD59085";
    private const string Header = SaveRules.HeaderLine;
    private const string KeyA = @"HKEY_CURRENT_USER\Software\EEHRestorationTest\a\Elements: Epic Heroes";
    private const string KeyB = @"HKEY_CURRENT_USER\Software\Other\Elements: Epic Heroes";

    private static string Export(string key, params string[] values) =>
        Header + "\r\n\r\n[" + key + "]\r\n" + string.Join("\r\n", values) + "\r\n\r\n";

    [Fact]
    public void SplitLinesFollowsPython()
    {
        Assert.Equal(["a", "b", "c", "d", "e"], SaveRules.SplitLines("a\rb\r\nc\nd" + (char)0x85 + "e\n"));
        Assert.Equal(["a", "", "b"], SaveRules.SplitLines("a\n\nb"));
        Assert.Equal(["x", "y"], SaveRules.SplitLines("x" + (char)0x2028 + "y"));
        Assert.Equal(["x", "y"], SaveRules.SplitLines("x" + (char)0x2029 + "y"));
        Assert.Empty(SaveRules.SplitLines(string.Empty));
    }

    [Fact]
    public void CanonicalLinesDropTheHeaderAndBlanksAndSortOrdinally()
    {
        string text = Export(KeyA, "\"b\"=dword:00000001", "\"B\"=dword:00000002", "\"a\"=hex:01,\\", "  02");
        Assert.Equal(["  02", "\"B\"=dword:00000002", "\"a\"=hex:01,\\", "\"b\"=dword:00000001", "[" + KeyA + "]"], SaveRules.CanonicalLines(text));
    }

    [Fact]
    public void TheFixtureSaveHasTheRecordedHashAndValueCount()
    {
        string? fixture = ScratchSaveFixture.FixtureFolder();
        Assert.SkipUnless(fixture is not null, "restoration/fixtures/returning_l14 is not in this checkout");
        string text = File.ReadAllText(Path.Combine(fixture!, "save_registry.reg"), Encoding.Unicode);
        IReadOnlyList<string> lines = SaveRules.CanonicalLines(text);
        Assert.Equal(FixtureLinesSha256, SaveRules.LinesSha256(lines));
        Assert.Equal(959, SaveRules.ValueCount(lines));
        Assert.Null(SaveRules.RegistryProblem(text));
    }

    [Fact]
    public void TheValuesHashIgnoresTheKeyNameButTheLinesHashDoesNot()
    {
        SaveFingerprint first = SaveRules.FingerprintOf(Export(KeyA, "\"x\"=dword:00000001", "\"y\"=\"z\""), "DB");
        SaveFingerprint second = SaveRules.FingerprintOf(Export(KeyB, "\"x\"=dword:00000001", "\"y\"=\"z\""), "db");
        Assert.NotEqual(first.RegistryLinesSha256, second.RegistryLinesSha256);
        Assert.Equal(first.RegistryValuesSha256, second.RegistryValuesSha256);
        Assert.Equal(2, first.ValueCount);
        Assert.True(SaveRules.SameSave(first, second));
    }

    [Fact]
    public void SubkeysKeepTheirPlaceUnderTheReplacedRoot()
    {
        IReadOnlyList<string> lines = ["[" + KeyA + "]", "[" + KeyA + @"\Sub]", "\"v\"=dword:00000001"];
        Assert.Equal(["\"v\"=dword:00000001", @"[*\Sub]", "[*]"], SaveRules.RootReplaced(lines, KeyA, SaveRules.AnyRoot));
    }

    [Fact]
    public void TheRootKeyIsTheFirstBracketLine()
    {
        Assert.Equal(KeyA, SaveRules.RootKeyOf(Export(KeyA, "\"v\"=dword:00000001")));
        Assert.Null(SaveRules.RootKeyOf(Header + "\r\n\"v\"=dword:00000001\r\n"));
    }

    [Theory]
    [InlineData("REGEDIT4\r\n[" + KeyA + "]\r\n", "not a reg.exe export")]
    [InlineData(Header + "\r\n\"v\"=dword:00000001\r\n", "names no registry key")]
    [InlineData(Header + "\r\n[" + KeyA + "]\r\n[-" + KeyA + "\\Sub]\r\n", "deletes a registry key")]
    [InlineData(Header + "\r\n[" + KeyA + "]\r\n[" + KeyB + "]\r\n", "outside its first key")]
    [InlineData(Header + "\r\n[" + KeyA + "]\r\n[" + KeyA + "Extra]\r\n", "outside its first key")]
    public void ARegistryTextOutsideOneKeyIsRefused(string text, string words)
    {
        Assert.Contains(words, SaveRules.RegistryProblem(text));
    }

    [Fact]
    public void SubkeysOfTheRootAreAllowed()
    {
        Assert.Null(SaveRules.RegistryProblem(Header + "\r\n[" + KeyA + "]\r\n[" + KeyA.ToUpperInvariant() + "\\Sub]\r\n"));
    }

    [Fact]
    public void AMissingKeyIsAFirstLaunchWithOrWithoutADatabase()
    {
        Assert.Equal(SaveRules.FirstLaunch, SaveRules.FingerprintOf(null, null));
        SaveFingerprint orphan = SaveRules.FingerprintOf(null, "AB");
        Assert.False(orphan.HadKey);
        Assert.False(SaveRules.SameSave(SaveRules.FirstLaunch, orphan));
        Assert.True(SaveRules.SameSave(SaveRules.FirstLaunch, SaveRules.FingerprintOf(null, null)));
    }

    [Fact]
    public void ADifferentValueOrDatabaseIsADifferentSave()
    {
        SaveFingerprint start = SaveRules.FingerprintOf(Export(KeyA, "\"x\"=dword:00000001"), "AA");
        Assert.False(SaveRules.SameSave(start, SaveRules.FingerprintOf(Export(KeyA, "\"x\"=dword:00000002"), "AA")));
        Assert.False(SaveRules.SameSave(start, SaveRules.FingerprintOf(Export(KeyA, "\"x\"=dword:00000001"), "AB")));
        Assert.False(SaveRules.SameSave(start, SaveRules.FingerprintOf(Export(KeyA, "\"x\"=dword:00000001"), null)));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData(" 1\r\n", true)]
    [InlineData("yes", null)]
    [InlineData(null, null)]
    public void HadKeyTextIsOneOrZero(string? text, bool? expected)
    {
        Assert.Equal(expected, SaveRules.ParseHadKey(text));
        Assert.Equal("1", SaveRules.HadKeyText(true));
        Assert.Equal("0", SaveRules.HadKeyText(false));
    }

    [Theory]
    [InlineData("\"a\"=\"one\r\ntwo\"")]
    [InlineData("\"a\"=\"one\rtwo\"")]
    [InlineData("\"a\"=\"one\ntwo\"")]
    [InlineData("\"a\"=\"ends with a backslash \\\\\r\n  next\"")]
    public void ATextValueWithALineBreakFailsTheImportCheck(string value)
    {
        Assert.Contains("line break", SaveRules.RegistryProblem(Export(KeyA, value)));
    }

    [Theory]
    [InlineData("\"a\"=hex:01,02,\\\r\n  03,04")]
    [InlineData("\"q\\\"uote\"=\"va\\\"l\\\\ue\"")]
    [InlineData("@=\"default\"")]
    [InlineData("\"a\"=\"one\u2028two\u0085three\"")]
    [InlineData("\"a\"=dword:00000001")]
    public void WholeValueLinesPassTheImportCheck(string value)
    {
        Assert.Null(SaveRules.RegistryProblem(Export(KeyA, value)));
    }

    [Fact]
    public void RetargetedMovesEveryKeyLineAndKeepsLineEndings()
    {
        string source = Export(KeyB, "\"v\"=dword:00000001") + "[" + KeyB + "\\Sub]\r\n\"w\"=dword:00000002\r\n";
        (string? copy, string? problem) = SaveRules.Retargeted(source, KeyA);
        Assert.Null(problem);
        Assert.Equal(source.Replace(KeyB, KeyA), copy);
        Assert.NotNull(SaveRules.Retargeted(Export(KeyB, "\"a\"=\"one\ntwo\""), KeyA).Problem);
        Assert.NotNull(SaveRules.Retargeted(Export(KeyB, "\"v\"=dword:00000001") + "[" + KeyA + "]\r\n", KeyA).Problem);
    }}
