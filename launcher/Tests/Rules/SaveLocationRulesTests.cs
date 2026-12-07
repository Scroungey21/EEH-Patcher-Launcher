// FILE: launcher/Tests/Rules/SaveLocationRulesTests.cs
// WHAT: Tests the save location rules: the two names of a key, which override keys and folders are refused (outside HKCU\Software\, brackets, empty and dot parts, relative, network and device paths, drive roots, overlap with the data folder either way, also through a junction, a half or mixed real save, a key or folder inside or above the real one), both overrides or neither, both naming the real save meaning no override, and that a refused override never falls back to the real save.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/SaveLocationRules.cs, launcher/Core/Shapes/SaveLocation.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class SaveLocationRulesTests
{
    private const string DataFolder = @"C:\Users\someone\AppData\Local\EEHRestoration";
    private const string RealFolder = @"C:\Users\someone\AppData\LocalLow\Zadzen Games\Elements_ Epic Heroes";
    private const string ScratchKey = @"HKCU\Software\EEHRestorationTest\x\Elements: Epic Heroes";
    private const string ScratchFolder = @"C:\scratch\LocalLow";

    [Fact]
    public void KeysHaveAShortAndALongName()
    {
        Assert.Equal(ScratchKey, SaveLocationRules.NormalizedKey(@"  HKEY_CURRENT_USER\Software\EEHRestorationTest\x\Elements: Epic Heroes "));
        Assert.Equal(@"HKEY_CURRENT_USER\Software\EEHRestorationTest\x\Elements: Epic Heroes", SaveLocationRules.FullKeyName(ScratchKey));
    }

    [Theory]
    [InlineData(@"HKCU\Software\EEHRestorationTest\x")]
    [InlineData(@"hkey_current_user\software\a")]
    [InlineData(SaveLocationRules.RealKey)]
    public void KeysBelowSoftwareAreAccepted(string key)
    {
        Assert.Null(SaveLocationRules.KeyProblem(key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"HKLM\Software\x")]
    [InlineData(@"HKCU\Software\")]
    [InlineData(@"HKCU\Environment")]
    [InlineData(@"HKCU\Software\a]b")]
    [InlineData(@"HKCU\Software\a\\b")]
    [InlineData(@"HKCU\Software\a\")]
    [InlineData("HKCU\\Software\\a\tb")]
    public void OtherKeysAreRefused(string? key)
    {
        Assert.NotNull(SaveLocationRules.KeyProblem(key));
    }

    [Theory]
    [InlineData(@"HKCU\Software\a\.\b")]
    [InlineData(@"HKCU\Software\a\..")]
    [InlineData(@"HKCU\Software\Zadzen Games\Elements: Epic Heroes\..")]
    public void DotPartsInAKeyAreRefused(string key)
    {
        Assert.NotNull(SaveLocationRules.KeyProblem(key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"relative\folder")]
    [InlineData(@"C:\")]
    [InlineData(@"C:")]
    [InlineData(@"\\server\share\LocalLow")]
    [InlineData(@"\\?\C:\scratch\LocalLow")]
    [InlineData(@"\\.\C:\scratch\LocalLow")]
    [InlineData(@"C:\scratch\..\LocalLow")]
    [InlineData(@"C:\scratch\.\LocalLow")]
    public void UnsafeFolderFormsAreRefused(string? folder)
    {
        Assert.NotNull(SaveLocationRules.FolderProblem(folder));
    }

    [Theory]
    [InlineData(ScratchFolder)]
    [InlineData(DataFolder + "-other")]
    public void FullDriveFoldersAreAccepted(string folder)
    {
        Assert.Null(SaveLocationRules.FolderProblem(folder));
    }

    [Theory]
    [InlineData(DataFolder + @"\saves")]
    [InlineData(@"C:\Users\someone\AppData\Local")]
    [InlineData(@"c:/users/someone/appdata/local/eehrestoration/")]
    public void FoldersOverlappingTheDataFolderAreRefused(string folder)
    {
        Assert.NotNull(SaveLocationRules.Choose(ScratchKey, Same(folder), Same(RealFolder), Same(DataFolder)).Problem);
    }

    [Fact]
    public void AJunctionIntoTheDataFolderIsRefusedByItsResolvedPath()
    {
        (SaveLocation? location, string? problem) = SaveLocationRules.Choose(ScratchKey, (ScratchFolder, DataFolder + @"\backups"), Same(RealFolder), Same(DataFolder));
        Assert.Null(location);
        Assert.Contains("overlaps the launcher data folder", problem);
    }

    [Fact]
    public void NoOverrideMeansTheRealSave()
    {
        (SaveLocation? location, string? problem) = SaveLocationRules.Choose(null, Same(" "), Same(RealFolder), Same(DataFolder));
        Assert.Null(problem);
        Assert.Equal(new SaveLocation(SaveLocationRules.RealKey, RealFolder, false, false), location);
    }

    [Fact]
    public void BothOverridesNamingTheRealSaveMeanNoOverride()
    {
        (SaveLocation? location, string? problem) = SaveLocationRules.Choose(@"HKEY_CURRENT_USER\Software\Zadzen Games\Elements: Epic Heroes", Same(RealFolder.ToUpperInvariant() + @"\"), Same(RealFolder), Same(DataFolder));
        Assert.Null(problem);
        Assert.Equal(new SaveLocation(SaveLocationRules.RealKey, RealFolder, false, false), location);
    }

    [Fact]
    public void BothOverridesMeanTheScratchSave()
    {
        (SaveLocation? location, string? problem) = SaveLocationRules.Choose(ScratchKey, Same(ScratchFolder + @"\"), Same(RealFolder), Same(DataFolder));
        Assert.Null(problem);
        Assert.Equal(new SaveLocation(ScratchKey, ScratchFolder, true, true), location);
    }

    [Theory]
    [InlineData(ScratchKey, null)]
    [InlineData(null, ScratchFolder)]
    [InlineData(@"HKLM\Software\x", ScratchFolder)]
    [InlineData(ScratchKey, "relative")]
    [InlineData(SaveLocationRules.RealKey, ScratchFolder)]
    [InlineData(ScratchKey, RealFolder)]
    [InlineData(SaveLocationRules.RealKey + @"\sub", ScratchFolder)]
    [InlineData(@"HKCU\Software\Zadzen Games", ScratchFolder)]
    [InlineData(ScratchKey, RealFolder + @"\sub")]
    [InlineData(ScratchKey, @"C:\Users\someone\AppData\LocalLow")]
    public void ABadMixedOrHalfOverrideIsRefusedAndNeverTheRealSave(string? key, string? folder)
    {
        (SaveLocation? location, string? problem) = SaveLocationRules.Choose(key, folder is null ? null : Same(folder), Same(RealFolder), Same(DataFolder));
        Assert.Null(location);
        Assert.NotNull(problem);
    }

    [Fact]
    public void AScratchFolderThatResolvesIntoTheRealFolderIsRefused()
    {
        Assert.NotNull(SaveLocationRules.Choose(ScratchKey, (ScratchFolder, RealFolder), Same(RealFolder), Same(DataFolder)).Problem);
    }

    [Fact]
    public void KeysAndFoldersCompareAsWindowsDoes()
    {
        Assert.True(SaveLocationRules.SameKey(@"hkey_current_user\software\a", @"HKCU\Software\A"));
        Assert.False(SaveLocationRules.SameKey(@"HKCU\Software\a", @"HKCU\Software\ab"));
        Assert.True(SaveLocationRules.SameFolder(@"c:/x/y/", @"C:\X\Y"));
    }

    private static (string Given, string Final) Same(string folder) => (folder, folder);
}