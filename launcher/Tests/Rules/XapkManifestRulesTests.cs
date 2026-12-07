// FILE: launcher/Tests/Rules/XapkManifestRulesTests.cs
// WHAT: Tests the XAPK manifest.json reader: APKPure's form (version_code as a string, expansions, split_apks), a number code, no lists, and one plain problem for text that is not a JSON object, a missing format, package, code or name, and a list item without a file.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/XapkManifestRules.cs, launcher/Core/Shapes/XapkManifest.cs, launcher/Tests/Actions/AndroidBuildFixture.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class XapkManifestRulesTests
{
    [Fact]
    public void TheApkPureFormIsRead()
    {
        string obb = "Android/obb/com.gamevil.elements/main.167.com.gamevil.elements.obb";
        (XapkManifest? manifest, string? problem) = XapkManifestRules.Parse(AndroidBuildFixture.ManifestJson(expansions: [obb], splits: [("config.arm64_v8a.apk", "config.arm64_v8a")]));
        Assert.Null(problem);
        Assert.Equal((2, "com.gamevil.elements", 167, "1.6.7"), (manifest!.XapkVersion, manifest.PackageName, manifest.VersionCode, manifest.VersionName));
        Assert.Equal(obb, Assert.Single(manifest.Expansions).File);
        Assert.Equal(("config.arm64_v8a.apk", "config.arm64_v8a"), (Assert.Single(manifest.SplitApks).File, manifest.SplitApks[0].Id));
    }

    [Fact]
    public void ANumberCodeAndNoListsAreRead()
    {
        (XapkManifest? manifest, _) = XapkManifestRules.Parse("{\"xapk_version\":1,\"package_name\":\"a.b\",\"version_code\":5,\"version_name\":\"x\"}");
        Assert.Equal((5, 0, 0), (manifest!.VersionCode, manifest.Expansions.Count, manifest.SplitApks.Count));
        Assert.Equal(7, XapkManifestRules.Parse(AndroidBuildFixture.ManifestJson(code: 7, codeAsText: false)).Manifest!.VersionCode);
    }

    [Theory]
    [InlineData("not json", "not a JSON object")]
    [InlineData("[1,2]", "not a JSON object")]
    [InlineData("{\"package_name\":\"a.b\",\"version_code\":5,\"version_name\":\"x\"}", "xapk_version")]
    [InlineData("{\"xapk_version\":3,\"package_name\":\"a.b\",\"version_code\":5,\"version_name\":\"x\"}", "xapk_version")]
    [InlineData("{\"xapk_version\":2,\"version_code\":5,\"version_name\":\"x\"}", "package_name")]
    [InlineData("{\"xapk_version\":2,\"package_name\":\"a.b\",\"version_code\":\"0\",\"version_name\":\"x\"}", "version_code")]
    [InlineData("{\"xapk_version\":2,\"package_name\":\"a.b\",\"version_code\":\"-4\",\"version_name\":\"x\"}", "version_code")]
    [InlineData("{\"xapk_version\":2,\"package_name\":\"a.b\",\"version_code\":5}", "version_name")]
    [InlineData("{\"xapk_version\":2,\"package_name\":\"a.b\",\"version_code\":5,\"version_name\":\"x\",\"expansions\":[{\"install_path\":\"y\"}]}", "expansion without a file")]
    [InlineData("{\"xapk_version\":2,\"package_name\":\"a.b\",\"version_code\":5,\"version_name\":\"x\",\"split_apks\":\"z\"}", "split APK without a file")]
    public void ProblemsAreNamed(string text, string expected)
    {
        (XapkManifest? manifest, string? problem) = XapkManifestRules.Parse(text);
        Assert.Null(manifest);
        Assert.Contains(expected, problem);
    }
}
