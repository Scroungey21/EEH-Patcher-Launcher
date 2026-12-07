// FILE: launcher/Tests/Rules/AndroidDebugBridgeRulesTests.cs
// WHAT: Tests adb's text rules: the read-only command lines, "adb devices -l" parsed (states, model, the server's own lines, only the lines after the header), the phone chosen or each refusal, pm path lines, stat sizes, quoting, the OBB folder listing (missing, denied, plain), the version line, the failure sentences (labelled without the serial or the local copy, no permissions worded on its own, absurd sizes refused).
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/AndroidDebugBridgeRules.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/AndroidDebugBridgeRun.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Rules/AndroidArchiveRules.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class AndroidDebugBridgeRulesTests
{
    private const string Listing = "* daemon not running; starting now at tcp:5037\n* daemon started successfully\nList of devices attached\n"
        + "R58M123      device usb:1-1 product:a52 model:SM_A525F device:a52 transport_id:3\n"
        + "emulator-5554 unauthorized transport_id:4\n"
        + "0123ABCD     no permissions (user in plugdev group); see [http://developer.android.com/tools/device.html] usb:1-2\n"
        + "X9 offline\n\n";

    [Fact]
    public void OnlyReadOnlyCommandsAreBuilt()
    {
        string[] all = [.. AndroidDebugBridgeRules.VersionArguments(), .. AndroidDebugBridgeRules.DevicesArguments(), .. AndroidDebugBridgeRules.PackageArguments("S", "p"),
            .. AndroidDebugBridgeRules.SizeArguments("S", "'r'"), .. AndroidDebugBridgeRules.ListArguments("S"), .. AndroidDebugBridgeRules.PullArguments("S", "r", "l")];
        Assert.DoesNotContain(all, word => word is "install" or "uninstall" or "push" or "rm" or "root" or "kill-server" or "reboot");
        Assert.Equal(["-s", "S", "shell", "stat", "-c", "%s", "'r'"], AndroidDebugBridgeRules.SizeArguments("S", "'r'"));
        Assert.Equal(TimeSpan.FromSeconds(120 + 46), AndroidDebugBridgeRules.PullTimeout(186L * 1024 * 1024));
    }

    [Fact]
    public void DevicesAreParsed()
    {
        IReadOnlyList<AndroidDevice> devices = AndroidDebugBridgeRules.Devices(Listing);
        Assert.Equal(["R58M123", "emulator-5554", "0123ABCD", "X9"], devices.Select(device => device.Serial));
        Assert.Equal([AndroidDeviceState.Ready, AndroidDeviceState.Unauthorized, AndroidDeviceState.Other, AndroidDeviceState.Offline], devices.Select(device => device.State));
        Assert.Equal(("SM_A525F", "a52", "no permissions"), (devices[0].Model, devices[0].Product, devices[2].StateText));
        Assert.Equal("SM A525F", AndroidDebugBridgeRules.DeviceName(devices[0]));
        Assert.Equal("X9", AndroidDebugBridgeRules.DeviceName(devices[3]));
        Assert.Empty(AndroidDebugBridgeRules.Devices("List of devices attached\r\n\r\n"));
    }

    [Fact]
    public void ThePhoneIsChosenOrRefused()
    {
        IReadOnlyList<AndroidDevice> devices = AndroidDebugBridgeRules.Devices(Listing);
        Assert.Equal("R58M123", AndroidDebugBridgeRules.Choose(devices, "R58M123").Device!.Serial);
        Assert.Equal(ErrorCode.AdbSeveralDevices, AndroidDebugBridgeRules.Choose(devices, null).Code);
        Assert.Equal(ErrorCode.AdbNoDevice, AndroidDebugBridgeRules.Choose([], null).Code);
        Assert.Equal(ErrorCode.AdbNoDevice, AndroidDebugBridgeRules.Choose(devices, "nope").Code);
        Assert.Contains("Allow USB debugging?", AndroidDebugBridgeRules.Choose(devices, "emulator-5554").Problem);
        Assert.Equal(ErrorCode.AdbUnauthorized, AndroidDebugBridgeRules.Choose(devices, "emulator-5554").Code);
        Assert.Equal(ErrorCode.AdbDeviceOffline, AndroidDebugBridgeRules.Choose(devices, "X9").Code);
        Assert.Equal(ErrorCode.AdbDeviceOffline, AndroidDebugBridgeRules.Choose(devices, "0123ABCD").Code);
        Assert.Equal("R58M123", AndroidDebugBridgeRules.Choose([devices[0]], null).Device!.Serial);
    }

    [Fact]
    public void ShellAnswersAreRead()
    {
        Assert.Equal(["/data/app/~~a==/com.gamevil.elements-b==/base.apk", "/data/app/x/split_config.xx.apk"],
            AndroidDebugBridgeRules.PackagePaths("package:/data/app/~~a==/com.gamevil.elements-b==/base.apk\r\npackage:/data/app/x/split_config.xx.apk\npackage:\n"));
        Assert.Equal(195_000_000L, AndroidDebugBridgeRules.Size("195000000\n"));
        Assert.Null(AndroidDebugBridgeRules.Size("stat: no such file\n"));
        Assert.Equal("'/sdcard/a b.obb'", AndroidDebugBridgeRules.Quoted("/sdcard/a b.obb"));
        Assert.Null(AndroidDebugBridgeRules.Quoted("/sdcard/it's.obb"));
        Assert.Null(AndroidDebugBridgeRules.Quoted("/sdcard/a\nb"));
    }

    [Fact]
    public void TheObbListingIsRead()
    {
        var plain = AndroidDebugBridgeRules.ObbListing("main.167.com.gamevil.elements.obb\nnotes.txt\nsub/x\n", "", 0);
        Assert.Equal(["main.167.com.gamevil.elements.obb", "notes.txt"], plain.Names);
        Assert.False(plain.Missing);
        Assert.Null(plain.Unreadable);
        var missing = AndroidDebugBridgeRules.ObbListing("", "ls: /sdcard/Android/obb/com.gamevil.elements/: No such file or directory", 1);
        Assert.Equal((0, true, (string?)null), (missing.Names.Count, missing.Missing, missing.Unreadable));
        var denied = AndroidDebugBridgeRules.ObbListing("ls: /sdcard/Android/obb/com.gamevil.elements/: Permission denied", "", 0);
        Assert.Equal((0, false, "ls: /sdcard/Android/obb/com.gamevil.elements/: Permission denied"), (denied.Names.Count, denied.Missing, denied.Unreadable));
        Assert.Equal("it exited with code 2", AndroidDebugBridgeRules.ObbListing("", "", 2).Unreadable);
    }

    [Fact]
    public void VersionAndFailuresAreWorded()
    {
        Assert.True(AndroidDebugBridgeRules.IsVersionLine("\nAndroid Debug Bridge version 1.0.41\nVersion 35.0.2\n"));
        Assert.False(AndroidDebugBridgeRules.IsVersionLine("hello"));
        Assert.Equal("adb devices -l failed: timed out after 15 s.", AndroidDebugBridgeRules.FailedSentence("devices -l", new AndroidDebugBridgeRun(-1, "", "", TimedOut: true), AndroidDebugBridgeRules.DevicesTimeout));
        Assert.Equal("adb version failed: adb.exe could not be started.", AndroidDebugBridgeRules.FailedSentence("version", new AndroidDebugBridgeRun(-1, "", "", Started: false), AndroidDebugBridgeRules.VersionTimeout));
        Assert.Equal("adb pull x failed: error: closed.", AndroidDebugBridgeRules.FailedSentence("pull x", new AndroidDebugBridgeRun(1, "", "first\nerror: closed\n"), AndroidDebugBridgeRules.ShellTimeout));
        Assert.Equal("adb pull x failed: it exited with code 3.", AndroidDebugBridgeRules.FailedSentence("pull x", new AndroidDebugBridgeRun(3, "", ""), AndroidDebugBridgeRules.ShellTimeout));
        Assert.Equal("adb pull r failed: the copy has 5 bytes, the phone reported 9.", AndroidDebugBridgeRules.SizeSentence("r", 5, 9));
    }

    // Finding 34: a stray line before the header (a server version notice on stdout) is never a phone; "no permissions" has its own sentence.
    [Fact]
    public void OnlyLinesAfterTheHeaderArePhones()
    {
        string noisy = "adb server version (40) doesn't match this client (41); killing...\nList of devices attached\nFAKE0001 device model:Pixel_7\n\n";
        AndroidDevice only = Assert.Single(AndroidDebugBridgeRules.Devices(noisy));
        Assert.Equal("FAKE0001", only.Serial);
        Assert.Equal("FAKE0001", AndroidDebugBridgeRules.Choose(AndroidDebugBridgeRules.Devices(noisy), null).Device!.Serial);
        Assert.Empty(AndroidDebugBridgeRules.Devices("FAKE0001 device\n"));
        IReadOnlyList<AndroidDevice> devices = AndroidDebugBridgeRules.Devices(Listing);
        string problem = AndroidDebugBridgeRules.Choose(devices, "0123ABCD").Problem!;
        Assert.Equal("The phone 0123ABCD does not let adb in (no permissions): reconnect the cable, choose \"File transfer\" for USB on the phone, then try again.", problem);
        Assert.DoesNotContain("is no permissions", problem);
    }

    // Finding 8: the words of a sentence come from the argument lists here: never the serial, never the local copy of a pull.
    [Fact]
    public void CommandsAreLabelledWithoutTheSerial()
    {
        Assert.Equal("devices -l", AndroidDebugBridgeRules.Label(AndroidDebugBridgeRules.DevicesArguments()));
        Assert.Equal("shell pm path com.gamevil.elements", AndroidDebugBridgeRules.Label(AndroidDebugBridgeRules.PackageArguments("R58SECRET", "com.gamevil.elements")));
        Assert.Equal("shell stat -c %s '/x'", AndroidDebugBridgeRules.Label(AndroidDebugBridgeRules.SizeArguments("R58SECRET", "'/x'")));
        Assert.Equal("pull /data/app/base.apk", AndroidDebugBridgeRules.Label(AndroidDebugBridgeRules.PullArguments("R58SECRET", "/data/app/base.apk", @"C:\data\android\.importing-1\incoming-0")));
        Assert.Equal("adb pull /r failed: the copy could not be read.", AndroidDebugBridgeRules.UnreadableCopySentence("/r"));
        Assert.Equal("adb shell stat /it's failed: the path holds a quote or a line break.", AndroidDebugBridgeRules.UnquotableSentence("/it's"));
    }

    // Finding 27: a size above the 4 GiB a file may have is an adb failure, never an overflow later.
    [Fact]
    public void AbsurdSizesAreRefused()
    {
        IReadOnlyList<string> stat = AndroidDebugBridgeRules.SizeArguments("S", "'/x'");
        Assert.Null(AndroidDebugBridgeRules.SizeProblem(stat, AndroidArchiveRules.MaximumEntryBytes));
        Assert.Equal("adb shell stat -c %s '/x' failed: the phone reported 9223372036854775000 bytes, more than the 4 GiB the launcher copies.", AndroidDebugBridgeRules.SizeProblem(stat, 9_223_372_036_854_775_000));
        Assert.NotNull(AndroidDebugBridgeRules.SizeProblem(stat, AndroidArchiveRules.MaximumEntryBytes + 1));
    }
}