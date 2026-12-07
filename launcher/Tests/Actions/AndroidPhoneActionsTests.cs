// FILE: launcher/Tests/Actions/AndroidPhoneActionsTests.cs
// WHAT: Tests the phone source, android-devices, sdk-status and RememberAdb with the fake adb only (always passed as the explicit adb path): no phone, not authorised, several phones, not installed, an import from one phone (base, split, main OBB, pulled with progress, only read-only commands sent), the OBB folder missing or denied, a cancel mid-pull leaving nothing, absurd sizes refused as ADB_FAILED, a different OBB refused before its pull, adb not found or not adb.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/AndroidActions.cs, launcher/Core/Actions/ToolsActions.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidImportResult.cs, launcher/Core/Shapes/AndroidDebugBridgeArguments.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Tests/Actions/AndroidBuildFixture.cs, launcher/Tests/Actions/FakeAndroidDebugBridgeFixture.cs, launcher/Tests/Actions/AndroidCollection.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidWarningKind.cs, launcher/Core/Shapes/SdkToolOrigin.cs, launcher/Tests/ProgressRecorder.cs

using System.Diagnostics;
using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(AndroidCollection.Name)]
public sealed class AndroidPhoneActionsTests : IDisposable
{
    private readonly AndroidBuildFixture builds = new();
    private readonly FakeAndroidDebugBridgeFixture adb = new();

    public AndroidPhoneActionsTests()
    {
        AndroidBuildFixture.CleanAndroidFolder();
    }

    public void Dispose()
    {
        AndroidBuildFixture.CleanAndroidFolder();
        adb.Dispose();
        builds.Dispose();
    }

    private ActionResult Import(string? serial = null, IProgress<ProgressLine>? progress = null, CancellationToken? cancellation = null)
    {
        return AndroidActions.Import(new AndroidImportArguments(AndroidSourceKind.Adb, Serial: serial, Adb: adb.Program), progress, cancellation ?? TestContext.Current.CancellationToken);
    }

    private static ErrorCode? CodeOf(ActionResult result) => result.Ok ? null : result.Error!.Code;

    private object StandardPhone(int pullDelayMilliseconds = 0, int obbBytes = 50_000)
    {
        var apks = new Dictionary<string, string> { ["base.apk"] = builds.Apk("base.apk", subfolder: "phone"), ["split_config.arm64_v8a.apk"] = builds.Apk("split.apk", split: "config.arm64_v8a", subfolder: "phone") };
        var obbs = new Dictionary<string, string> { [AndroidBuildFixture.MainObbName()] = builds.Obb("main.obb", obbBytes, subfolder: "phone") };
        return FakeAndroidDebugBridgeFixture.Phone(apks, obbs, pullDelayMilliseconds);
    }

    private static void AssertNoLeftovers()
    {
        string folder = AndroidFolderConnection.Folder;
        string[] names = Directory.Exists(folder) ? Directory.GetFileSystemEntries(folder).Select(path => Path.GetFileName(path)!).ToArray() : [];
        Assert.All(names, name => Assert.True(name.All(char.IsAsciiDigit), name));
    }

    [Fact]
    public void OnePhoneIsImported()
    {
        adb.WriteControl(StandardPhone());
        var lines = new ProgressRecorder();
        ActionResult result = Import(progress: lines);
        Assert.True(result.Ok, result.Error?.Message);
        var imported = (AndroidImportResult)result.Data![AndroidActions.ImportKey]!;
        Assert.Equal(["base.apk", "split_config.arm64_v8a.apk", "main.167.com.gamevil.elements.obb"], imported.Build.Files.Select(file => file.Name));
        Assert.Equal((AndroidSourceKind.Adb, "phone Pixel 7"), (imported.Build.Source.Kind, imported.Build.Source.Description));
        Assert.Empty(imported.Build.Warnings);
        Assert.Equal(["reading", "pulling", "checking", "storing"], lines.All.Select(line => line.Step).Distinct());
        Assert.False(adb.AnyRefused());
        Assert.All(adb.Commands(), command => Assert.Matches("^(version|devices -l|-s FAKE0001 (shell pm path com.gamevil.elements|shell stat -c %s '.*'|shell ls -1 /sdcard/Android/obb/com.gamevil.elements/|pull \\S+ \\S+))$", command));
        Assert.Equal(AndroidImportOutcome.Unchanged, ((AndroidImportResult)Import().Data![AndroidActions.ImportKey]!).Outcome);
        AssertNoLeftovers();
    }

    [Fact]
    public void PhonesThatCannotBeUsedAreRefused()
    {
        adb.WriteControl(new { devices = Array.Empty<string>() });
        Assert.Equal(ErrorCode.AdbNoDevice, CodeOf(Import()));
        adb.WriteControl(new { devices = new[] { "FAKE0001 unauthorized usb:1-1 transport_id:2" } });
        Assert.Equal(ErrorCode.AdbUnauthorized, CodeOf(Import()));
        adb.WriteControl(new { devices = new[] { "A device model:x", "B device model:y" } });
        Assert.Equal(ErrorCode.AdbSeveralDevices, CodeOf(Import()));
        Assert.Equal(ErrorCode.AdbPackageNotInstalled, CodeOf(Import("A")));
        Assert.Equal(ErrorCode.AdbNoDevice, CodeOf(Import("C")));
        adb.WriteControl(new { devices = new[] { "A offline" } });
        Assert.Equal(ErrorCode.AdbDeviceOffline, CodeOf(Import()));
        adb.WriteControl(new { devices = new[] { "A device" }, failOn = "devices" });
        Assert.Equal("adb devices -l failed: error: fake failure.", Import().Error!.Message);
        Assert.False(adb.AnyRefused());
        AssertNoLeftovers();
    }

    [Fact]
    public void TheObbFolderMissingOrDeniedWarns()
    {
        adb.WriteControl(FakeAndroidDebugBridgeFixture.Phone(new Dictionary<string, string> { ["base.apk"] = builds.Apk("base.apk") }, new Dictionary<string, string>()));
        var missing = (AndroidImportResult)Import().Data![AndroidActions.ImportKey]!;
        Assert.Equal([AndroidWarningKind.MainObbMissing], missing.Build.Warnings.Select(warning => warning.Code));
        AndroidBuildFixture.CleanAndroidFolder();
        var phone = System.Text.Json.JsonSerializer.SerializeToNode(FakeAndroidDebugBridgeFixture.Phone(new Dictionary<string, string> { ["base.apk"] = builds.Apk("base.apk") }, new Dictionary<string, string>()))!;
        phone["listings"] = System.Text.Json.Nodes.JsonNode.Parse("{\"FAKE0001\":{\"output\":\"\",\"error\":\"ls: /sdcard/Android/obb/com.gamevil.elements/: Permission denied\",\"exitCode\":1}}");
        adb.WriteControl(phone);
        var denied = (AndroidImportResult)Import().Data![AndroidActions.ImportKey]!;
        Assert.Equal([AndroidWarningKind.ObbUnreadable, AndroidWarningKind.MainObbMissing], denied.Build.Warnings.Select(warning => warning.Code));
        Assert.Contains("(ls: /sdcard/Android/obb/com.gamevil.elements/: Permission denied)", denied.Build.Warnings[0].Message);
    }

    [Fact]
    public void ACancelMidPullLeavesNothing()
    {
        adb.WriteControl(StandardPhone(pullDelayMilliseconds: 30, obbBytes: 2 * 1024 * 1024));
        using var cancel = new CancellationTokenSource();
        var progress = new ProgressRecorder(line => { if (line.Step == "pulling" && line.Done > 20) { cancel.Cancel(); } });
        var watch = Stopwatch.StartNew();
        ActionResult result = Import(progress: progress, cancellation: cancel.Token);
        Assert.Equal(ErrorCode.Cancelled, CodeOf(result));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
        Assert.False(Directory.Exists(AndroidFolderConnection.BuildFolder(167)));
        AssertNoLeftovers();
        foreach (int processId in adb.Events().Select(item => item.GetProperty("processId").GetInt32()).Distinct())
        {
            Assert.Throws<ArgumentException>(() => Process.GetProcessById(processId));
        }
    }

    [Fact]
    public void AdbIsFoundOnlyWhereGiven()
    {
        string missing = Path.Combine(builds.Folder, "none", "adb.exe");
        Assert.Equal(ErrorCode.AdbNotFound, CodeOf(AndroidActions.Import(new AndroidImportArguments(AndroidSourceKind.Adb, Adb: missing), null, TestContext.Current.CancellationToken)));
        Assert.Equal(ErrorCode.AdbNotFound, CodeOf(AndroidActions.Devices(new AndroidDebugBridgeArguments(missing))));
        var status = (IReadOnlyList<SdkTool>)ToolsActions.SdkStatus(new AndroidDebugBridgeArguments(missing)).Data![ToolsActions.SdksKey]!;
        Assert.Equal(("android-platform-tools", false, (string?)null), (status[0].Id, status[0].Found, status[0].Path));
        adb.WriteControl(new { version = (string?)null });
        Assert.Equal(ErrorCode.AdbNotFound, CodeOf(AndroidActions.Devices(new AndroidDebugBridgeArguments(adb.Program))));
        adb.WriteControl(new { devices = new[] { "FAKE0001 device product:p model:Pixel_7 device:d" } });
        ActionResult devices = AndroidActions.Devices(new AndroidDebugBridgeArguments(adb.Program));
        var tool = (SdkTool)devices.Data![AndroidActions.AdbKey]!;
        Assert.Equal((true, adb.Program, "Android Debug Bridge version 1.0.41", SdkToolOrigin.Argument), (tool.Found, tool.Path, tool.Version, tool.Origin));
        AndroidDevice device = Assert.Single((IReadOnlyList<AndroidDevice>)devices.Data[AndroidActions.DevicesKey]!);
        Assert.Equal(("FAKE0001", AndroidDeviceState.Ready, "Pixel_7"), (device.Serial, device.State, device.Model));
        Assert.True(((IReadOnlyList<SdkTool>)ToolsActions.SdkStatus(new AndroidDebugBridgeArguments(adb.Program)).Data![ToolsActions.SdksKey]!)[0].Found);
    }

    [Fact]
    public void AChosenAdbIsRemembered()
    {
        var before = DataFolderConnection.ReadSettings();
        try
        {
            Assert.Equal(ErrorCode.AdbNotFound, CodeOf(AndroidActions.RememberAdb(Path.Combine(builds.Folder, "adb.exe"))));
            Assert.Equal(before.AdbPath, DataFolderConnection.ReadSettings().AdbPath);
            ActionResult remembered = AndroidActions.RememberAdb(adb.Program);
            Assert.Equal(SdkToolOrigin.Settings, ((SdkTool)remembered.Data![AndroidActions.AdbKey]!).Origin);
            Assert.Equal(adb.Program, DataFolderConnection.ReadSettings().AdbPath);
        }
        finally
        {
            DataFolderConnection.WriteSettings(DataFolderConnection.ReadSettings() with { AdbPath = before.AdbPath });
        }
    }

    // Finding 27: absurd sizes from the phone are ADB_FAILED, never INTERNAL (an overflow); nothing is pulled.
    [Theory]
    [InlineData(5_000_000_000_000_000_000L, 5_000_000_000_000_000_000L)]
    [InlineData(9_223_372_036_854_775_000L, 10L)]
    public void AbsurdPhoneSizesAreRefused(long baseSize, long splitSize)
    {
        var phone = System.Text.Json.JsonSerializer.SerializeToNode(StandardPhone())!;
        phone["sizes"] = new System.Text.Json.Nodes.JsonObject
        {
            ["/data/app/~~fake==/com.gamevil.elements-1==/base.apk"] = baseSize,
            ["/data/app/~~fake==/com.gamevil.elements-1==/split_config.arm64_v8a.apk"] = splitSize,
        };
        adb.WriteControl(phone);
        ActionResult result = Import();
        Assert.Equal(ErrorCode.AdbFailed, CodeOf(result));
        Assert.Contains("more than the 4 GiB the launcher copies", result.Error!.Message);
        Assert.DoesNotContain("FAKE0001", result.Error.Message);
        Assert.DoesNotContain(adb.Commands(), command => command.Contains(" pull ", StringComparison.Ordinal));
        AssertNoLeftovers();
    }

    // Finding 20: a stored build whose OBB has another size is refused after the APKs are read and before the OBB is pulled.
    [Fact]
    public void ADifferentObbIsRefusedBeforeItsPull()
    {
        adb.WriteControl(StandardPhone());
        Assert.True(Import().Ok);
        adb.WriteControl(StandardPhone(obbBytes: 60_000));
        int before = adb.Commands().Count;
        ActionResult result = Import();
        Assert.Equal(ErrorCode.AndroidVersionExists, CodeOf(result));
        Assert.Contains("(main.167.com.gamevil.elements.obb differs)", result.Error!.Message);
        Assert.DoesNotContain(adb.Commands().Skip(before), command => command.Contains("pull /sdcard/", StringComparison.Ordinal));
        AssertNoLeftovers();
    }
}