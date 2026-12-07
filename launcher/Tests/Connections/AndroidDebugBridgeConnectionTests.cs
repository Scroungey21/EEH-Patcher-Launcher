// FILE: launcher/Tests/Connections/AndroidDebugBridgeConnectionTests.cs
// WHAT: Tests the adb process side with the fake adb only: the candidates from a given path (alone, never a fall back), a synthetic PATH value and the settings path, in order and without repeats; a run's output and exit code; a program that cannot start; a timeout and a cancel that kill the client; a pull whose progress is the growing local file.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/AndroidDebugBridgeConnection.cs, launcher/Core/Shapes/AndroidDebugBridgeRun.cs, launcher/Core/Shapes/SdkToolOrigin.cs, launcher/Tests/Actions/FakeAndroidDebugBridgeFixture.cs, launcher/Tests/Actions/AndroidBuildFixture.cs

using System.Diagnostics;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public sealed class AndroidDebugBridgeConnectionTests : IDisposable
{
    private readonly FakeAndroidDebugBridgeFixture adb = new();

    public void Dispose() => adb.Dispose();

    [Fact]
    public void CandidatesFollowTheSearchOrder()
    {
        using var other = new FakeAndroidDebugBridgeFixture();
        string missing = Path.Combine(adb.Folder, "nope");
        Assert.Equal([(adb.Program, SdkToolOrigin.Argument)], AndroidDebugBridgeConnection.Candidates(adb.Program, other.Program, "adb.exe", other.Folder));
        Assert.Empty(AndroidDebugBridgeConnection.Candidates(Path.Combine(missing, "adb.exe"), other.Program, "adb.exe", other.Folder));
        string pathValue = $"{missing};\"{adb.Folder}\"; ;{adb.Folder}\\";
        Assert.Equal([(adb.Program, SdkToolOrigin.Path), (other.Program, SdkToolOrigin.Settings)], AndroidDebugBridgeConnection.Candidates(null, other.Program, "adb.exe", pathValue));
        Assert.Equal([(adb.Program, SdkToolOrigin.Path)], AndroidDebugBridgeConnection.Candidates(null, adb.Program, "adb.exe", pathValue));
        Assert.Empty(AndroidDebugBridgeConnection.Candidates(null, null, "adb.exe", missing));
    }

    [Fact]
    public void ARunGivesOutputAndExitCode()
    {
        AndroidDebugBridgeRun version = AndroidDebugBridgeConnection.Run(adb.Program, ["version"], TimeSpan.FromSeconds(20), CancellationToken.None);
        Assert.Equal((0, true), (version.ExitCode, version.Started));
        Assert.StartsWith("Android Debug Bridge version", version.Output);
        AndroidDebugBridgeRun refused = AndroidDebugBridgeConnection.Run(adb.Program, ["install", "x.apk"], TimeSpan.FromSeconds(20), CancellationToken.None);
        Assert.Equal(1, refused.ExitCode);
        Assert.True(adb.AnyRefused());
        AndroidDebugBridgeRun absent = AndroidDebugBridgeConnection.Run(Path.Combine(adb.Folder, "absent.exe"), ["version"], TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.False(absent.Started);
    }

    [Fact]
    public void ATimeoutAndACancelKillTheClient()
    {
        adb.WriteControl(new { hangOn = "devices" });
        var watch = Stopwatch.StartNew();
        AndroidDebugBridgeRun timedOut = AndroidDebugBridgeConnection.Run(adb.Program, ["devices", "-l"], TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.True(timedOut.TimedOut);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), watch.Elapsed.ToString());
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        AndroidDebugBridgeRun cancelled = AndroidDebugBridgeConnection.Run(adb.Program, ["devices", "-l"], TimeSpan.FromSeconds(30), cancel.Token);
        Assert.Equal((true, false), (cancelled.Cancelled, cancelled.TimedOut));
        foreach (int processId in adb.Events().Select(item => item.GetProperty("processId").GetInt32()).Distinct())
        {
            Assert.Throws<ArgumentException>(() => Process.GetProcessById(processId));
        }
    }

    [Fact]
    public void APullReportsTheGrowingFile()
    {
        using var builds = new AndroidBuildFixture();
        string source = builds.Obb("main.obb", 640 * 1024);
        adb.WriteControl(new { files = new Dictionary<string, string> { ["/sdcard/x.obb"] = source }, pullDelayMilliseconds = 40 });
        string local = Path.Combine(builds.Folder, "pulled.obb");
        var seen = new List<long>();
        AndroidDebugBridgeRun run = AndroidDebugBridgeConnection.Pull(adb.Program, ["-s", "S", "pull", "/sdcard/x.obb", local], local, TimeSpan.FromSeconds(30), seen.Add, CancellationToken.None);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(local));
        Assert.Equal(640L * 1024, seen[^1]);
        Assert.True(seen.Distinct().Count() > 2, string.Join(",", seen.Distinct()));
    }
}
