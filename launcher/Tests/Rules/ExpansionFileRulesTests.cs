// FILE: launcher/Tests/Rules/ExpansionFileRulesTests.cs
// WHAT: Tests the OBB name rules: main and patch names parsed with main, patch and .obb in any case and the package kept as written; other names, a zero or too-long code and a one-word package refused; the canonical stored name and the expected main name.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/ExpansionFileRules.cs, launcher/Core/Shapes/ExpansionFileName.cs, launcher/Core/Shapes/AndroidFileRole.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class ExpansionFileRulesTests
{
    [Theory]
    [InlineData("main.167.com.gamevil.elements.obb", AndroidFileRole.MainObb, 167, "com.gamevil.elements")]
    [InlineData("patch.168.com.gamevil.elements.obb", AndroidFileRole.PatchObb, 168, "com.gamevil.elements")]
    [InlineData("MAIN.167.Com.Gamevil.Elements.OBB", AndroidFileRole.MainObb, 167, "Com.Gamevil.Elements")]
    public void NamesAreParsed(string name, AndroidFileRole role, int code, string package)
    {
        Assert.Equal(new ExpansionFileName(role, code, package), ExpansionFileRules.Parse(name));
    }

    [Theory]
    [InlineData("main.0.com.gamevil.elements.obb")]
    [InlineData("main.99999999999.com.gamevil.elements.obb")]
    [InlineData("main.167.elements.obb")]
    [InlineData("main.167.com.gamevil.elements.zip")]
    [InlineData("other.167.com.gamevil.elements.obb")]
    [InlineData("main.x.com.gamevil.elements.obb")]
    [InlineData("main.167.com..elements.obb")]
    [InlineData("Android/obb/main.167.com.gamevil.elements.obb")]
    public void OtherNamesAreRefused(string name)
    {
        Assert.Null(ExpansionFileRules.Parse(name));
    }

    [Fact]
    public void StoredNamesAreCanonical()
    {
        Assert.Equal("main.167.Com.Gamevil.Elements.obb", ExpansionFileRules.StoredName(ExpansionFileRules.Parse("MAIN.167.Com.Gamevil.Elements.OBB")!));
        Assert.Equal("patch.9.a.b.obb", ExpansionFileRules.StoredName(new ExpansionFileName(AndroidFileRole.PatchObb, 9, "a.b")));
        Assert.Equal("main.167.com.gamevil.elements.obb", ExpansionFileRules.ExpectedMainName(167, "com.gamevil.elements"));
    }
}
