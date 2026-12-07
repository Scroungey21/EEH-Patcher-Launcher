// FILE: launcher/Tests/RealSaveWatchTests.cs
// WHAT: Tests the test run's own guard: RealSaveWatch accepts only this run's scratch key (in any spelling) and scratch folder, and refuses the real key in every spelling, another key and the real LocalLow folder.
// ROLE: Tests
// TALKS TO: launcher/Tests/RealSaveWatch.cs, launcher/Tests/TestSaveLocation.cs, launcher/Core/Rules/SaveLocationRules.cs

using EEH.Core.Rules;
using Xunit;

namespace EEH.Tests;

public class RealSaveWatchTests
{
    private static readonly string RealFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Zadzen Games", "Elements_ Epic Heroes");

    [Fact]
    public void ThisRunsScratchSaveIsAcceptedInAnySpelling()
    {
        Assert.Null(RealSaveWatch.OverrideProblem(TestSaveLocation.Default.Key, TestSaveLocation.Default.PersistentFolder));
        Assert.Null(RealSaveWatch.OverrideProblem(" " + SaveLocationRules.FullKeyName(TestSaveLocation.Default.Key).ToLowerInvariant() + " ", TestSaveLocation.Default.PersistentFolder + @"\"));
    }

    [Theory]
    [InlineData(SaveLocationRules.RealKey)]
    [InlineData(@"HKEY_CURRENT_USER\Software\Zadzen Games\Elements: Epic Heroes")]
    [InlineData(@"  hkcu\software\zadzen games\elements: epic heroes ")]
    [InlineData(@"HKCU\Software\EEHRestorationTest\someone-else\Elements: Epic Heroes")]
    [InlineData(null)]
    public void AnyOtherKeyIsRefused(string? key)
    {
        Assert.NotNull(RealSaveWatch.OverrideProblem(key, TestSaveLocation.Default.PersistentFolder));
    }

    [Fact]
    public void TheRealFolderIsRefused()
    {
        Assert.NotNull(RealSaveWatch.OverrideProblem(TestSaveLocation.Default.Key, RealFolder));
        Assert.NotNull(RealSaveWatch.OverrideProblem(TestSaveLocation.Default.Key, null));
    }
}
