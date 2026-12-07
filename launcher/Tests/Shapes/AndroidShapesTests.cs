// FILE: launcher/Tests/Shapes/AndroidShapesTests.cs
// WHAT: Locks the JSON wire shapes of the Phase 9a Android import (BUILD_PROMPT 5.1, 5.1.1, 7.1): build.json (AndroidBuild with its files, warnings and source), the import result and list row, the devices, the SDK row, the arguments of android-import, android-remove, android-devices and sdk-status, the settings adbPath, and the enum wire names.
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/AndroidWarningKind.cs, launcher/Core/Shapes/AndroidSource.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidBuildEntry.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/AndroidImportResult.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidVersionArguments.cs, launcher/Core/Shapes/AndroidDebugBridgeArguments.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs, launcher/Core/Shapes/LauncherSettings.cs

using System.Text.Json;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class AndroidShapesTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 7, 9, 30, 0, TimeSpan.Zero);

    private const string BuildJson =
        "{\"package\":\"com.gamevil.elements\",\"versionName\":\"1.6.7\",\"versionCode\":914," +
        "\"files\":[{\"role\":\"base\",\"name\":\"base.apk\",\"size\":25397896,\"sha256\":\"AB\"}," +
        "{\"role\":\"split\",\"name\":\"split_config.arm64_v8a.apk\",\"size\":10,\"sha256\":\"CD\"}," +
        "{\"role\":\"main_obb\",\"name\":\"main.914.com.gamevil.elements.obb\",\"size\":161201705,\"sha256\":\"EF\"}," +
        "{\"role\":\"patch_obb\",\"name\":\"patch.914.com.gamevil.elements.obb\",\"size\":3,\"sha256\":\"01\"}]," +
        "\"warnings\":[{\"code\":\"obb_version_mismatch\",\"message\":\"m\"}]," +
        "\"source\":{\"kind\":\"xapk\",\"description\":\"Elements_\\u002BEpic\\u002BHeroes_1.6.7_APKPure.xapk\"}," +
        "\"importedUtc\":\"2026-12-07T09:30:00+00:00\"}";

    private static AndroidBuild Build() => new(
        "com.gamevil.elements", "1.6.7", 914,
        [
            new AndroidBuildFile(AndroidFileRole.Base, "base.apk", 25397896, "AB"),
            new AndroidBuildFile(AndroidFileRole.Split, "split_config.arm64_v8a.apk", 10, "CD"),
            new AndroidBuildFile(AndroidFileRole.MainObb, "main.914.com.gamevil.elements.obb", 161201705, "EF"),
            new AndroidBuildFile(AndroidFileRole.PatchObb, "patch.914.com.gamevil.elements.obb", 3, "01"),
        ],
        [new AndroidWarning(AndroidWarningKind.ObbVersionMismatch, "m")],
        new AndroidSource(AndroidSourceKind.Xapk, "Elements_+Epic+Heroes_1.6.7_APKPure.xapk"),
        When);

    [Fact]
    public void EnumsWriteSnakeCaseNames()
    {
        Assert.Equal(["\"apk\"", "\"xapk\"", "\"files\"", "\"folder\"", "\"adb\""], Enum.GetValues<AndroidSourceKind>().Select(Wire));
        Assert.Equal(["\"base\"", "\"split\"", "\"main_obb\"", "\"patch_obb\""], Enum.GetValues<AndroidFileRole>().Select(Wire));
        Assert.Equal(["\"main_obb_missing\"", "\"obb_version_mismatch\"", "\"obb_unreadable\"", "\"files_ignored\""],
            Enum.GetValues<AndroidWarningKind>().Select(Wire));
        Assert.Equal(["\"imported\"", "\"unchanged\"", "\"completed\"", "\"replaced\"", "\"repaired\""], Enum.GetValues<AndroidImportOutcome>().Select(Wire));
        Assert.Equal(["\"ready\"", "\"unauthorized\"", "\"offline\"", "\"other\""], Enum.GetValues<AndroidDeviceState>().Select(Wire));
        Assert.Equal(["\"argument\"", "\"path\"", "\"settings\""], Enum.GetValues<SdkToolOrigin>().Select(Wire));
    }

    // The default encoder writes the reference file name's "+" as + (valid JSON, read back as "+"); readers compare parsed values, never text.
    [Fact]
    public void BuildJsonWritesItsFieldsInOrderAndReadsBack()
    {
        string json = JsonSerializer.Serialize(Build());
        AndroidBuild read = JsonSerializer.Deserialize<AndroidBuild>(json)!;

        Assert.Equal(BuildJson, json);
        Assert.Equal(json, JsonSerializer.Serialize(read));
        Assert.Equal("Elements_+Epic+Heroes_1.6.7_APKPure.xapk", read.Source.Description);
    }

    [Fact]
    public void BuildJsonRefusesUnknownKeysAtEveryLevel()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidBuild>(BuildJson.Replace("\"versionCode\":914,", "\"versionCode\":914,\"icon\":1,")));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidBuild>(BuildJson.Replace("\"sha256\":\"AB\"", "\"sha256\":\"AB\",\"sourceName\":\"x\"")));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidBuild>(BuildJson.Replace("\"message\":\"m\"", "\"message\":\"m\",\"x\":1")));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidBuild>(BuildJson.Replace("\"kind\":\"xapk\"", "\"kind\":\"xapk\",\"serial\":\"S\"")));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidBuild>(BuildJson.Replace("\"role\":\"base\"", "\"role\":\"icon\"")));
    }

    [Fact]
    public void ImportResultAndListRowWrapTheBuild()
    {
        string result = JsonSerializer.Serialize(new AndroidImportResult(AndroidImportOutcome.Unchanged, @"C:\D\android\914", Build()));
        string row = JsonSerializer.Serialize(new AndroidBuildEntry(@"C:\D\android\914", Build()));

        Assert.Equal("{\"outcome\":\"unchanged\",\"folder\":\"C:\\\\D\\\\android\\\\914\",\"build\":" + BuildJson + "}", result);
        Assert.Equal("{\"folder\":\"C:\\\\D\\\\android\\\\914\",\"build\":" + BuildJson + "}", row);
    }

    [Fact]
    public void DevicesWriteNullsForWhatAdbDidNotSay()
    {
        var ready = new AndroidDevice("R58M", AndroidDeviceState.Ready, "device", "SM_G973F", "beyond1ltexx", "beyond1");
        var waiting = new AndroidDevice("emulator-5554", AndroidDeviceState.Unauthorized, "unauthorized");

        Assert.Equal("{\"serial\":\"R58M\",\"state\":\"ready\",\"stateText\":\"device\",\"model\":\"SM_G973F\",\"product\":\"beyond1ltexx\",\"device\":\"beyond1\"}",
            JsonSerializer.Serialize(ready));
        Assert.Equal("{\"serial\":\"emulator-5554\",\"state\":\"unauthorized\",\"stateText\":\"unauthorized\",\"model\":null,\"product\":null,\"device\":null}",
            JsonSerializer.Serialize(waiting));
    }

    [Fact]
    public void SdkToolWritesFoundAndMissing()
    {
        var found = new SdkTool("android-platform-tools", "Android platform-tools (adb)", true, @"C:\T\adb.exe", "Android Debug Bridge version 1.0.41", SdkToolOrigin.Path);
        var missing = new SdkTool("android-platform-tools", "Android platform-tools (adb)", false);

        Assert.Equal("{\"id\":\"android-platform-tools\",\"name\":\"Android platform-tools (adb)\",\"found\":true,\"path\":\"C:\\\\T\\\\adb.exe\"," +
            "\"version\":\"Android Debug Bridge version 1.0.41\",\"origin\":\"path\"}", JsonSerializer.Serialize(found));
        Assert.Equal("{\"id\":\"android-platform-tools\",\"name\":\"Android platform-tools (adb)\",\"found\":false,\"path\":null,\"version\":null,\"origin\":null}",
            JsonSerializer.Serialize(missing));
    }

    [Fact]
    public void ImportArgumentsReadEveryFieldWithDefaults()
    {
        AndroidImportArguments empty = JsonSerializer.Deserialize<AndroidImportArguments>("{}")!;
        AndroidImportArguments files = JsonSerializer.Deserialize<AndroidImportArguments>(
            "{\"source\":\"files\",\"files\":[\"D:/a.apk\",\"D:/main.914.com.gamevil.elements.obb\"],\"replace\":true}")!;
        AndroidImportArguments phone = JsonSerializer.Deserialize<AndroidImportArguments>("{\"source\":\"adb\",\"serial\":\"R58M\",\"adb\":\"C:/fake/adb.exe\"}")!;

        Assert.Null(empty.Source);
        Assert.False(empty.Replace);
        Assert.Equal(AndroidSourceKind.Files, files.Source);
        Assert.Equal(["D:/a.apk", "D:/main.914.com.gamevil.elements.obb"], files.Files);
        Assert.True(files.Replace);
        Assert.Equal(("R58M", "C:/fake/adb.exe"), (phone.Serial, phone.Adb));
        Assert.Equal(@"D:\x.xapk", JsonSerializer.Deserialize<AndroidImportArguments>("{\"source\":\"xapk\",\"path\":\"D:\\\\x.xapk\"}")!.Path);
    }

    [Fact]
    public void ArgumentsRefuseUnknownKeysAndUnknownKinds()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidImportArguments>("{\"file\":\"x.apk\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidImportArguments>("{\"source\":\"zip\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidVersionArguments>("{\"version\":914}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AndroidDebugBridgeArguments>("{\"serial\":\"S\"}"));
        Assert.Equal(914, JsonSerializer.Deserialize<AndroidVersionArguments>("{\"versionCode\":914}")!.VersionCode);
        Assert.Null(JsonSerializer.Deserialize<AndroidDebugBridgeArguments>("{}")!.Adb);
    }

    [Fact]
    public void SettingsWriteAdbPathOnlyWhenSet()
    {
        Assert.Equal("{\"gameFolder\":\"C:/G\",\"backupsToKeep\":null}", JsonSerializer.Serialize(new LauncherSettings("C:/G")));
        Assert.Equal("{\"gameFolder\":null,\"backupsToKeep\":null,\"adbPath\":\"C:/T/adb.exe\"}",
            JsonSerializer.Serialize(new LauncherSettings(AdbPath: "C:/T/adb.exe")));
        Assert.Null(JsonSerializer.Deserialize<LauncherSettings>("{\"gameFolder\":\"C:/G\"}")!.AdbPath);
    }

    private static string Wire<T>(T value) => JsonSerializer.Serialize(value);
}
