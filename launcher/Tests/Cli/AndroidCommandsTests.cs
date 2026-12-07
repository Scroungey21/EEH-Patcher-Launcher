// FILE: launcher/Tests/Cli/AndroidCommandsTests.cs
// WHAT: Tests the Phase 9a commands through Program.Run: unknown keys refused, a source given as a number (0, 99 or "3") refused as INVALID_ARGUMENT (only the wire words are accepted), android-import of a made-up XAPK printing progress lines then the result, android-list and android-remove, a "cancel" line on standard input stopping an adb import mid-pull (fake adb) with nothing left behind, the cancel line counted after a leading UTF-8 byte order mark, and sdk-status and android-devices with an adb path that does not exist. The real adb is never run: every adb command gets an explicit path.
// ROLE: Tests
// TALKS TO: launcher/Cli/Program.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Tests/Actions/AndroidBuildFixture.cs, launcher/Tests/Actions/FakeAndroidDebugBridgeFixture.cs, launcher/Tests/Actions/AndroidCollection.cs, launcher/Cli/StandardInputListener.cs, launcher/Tests/BlockingReader.cs

using System.Text;
using System.Text.Json;
using EEH.Cli;
using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

[Collection(AndroidCollection.Name)]
public sealed class AndroidCommandsTests : IDisposable
{
    private readonly AndroidBuildFixture builds = new();

    public AndroidCommandsTests()
    {
        AndroidBuildFixture.CleanAndroidFolder();
    }

    public void Dispose()
    {
        AndroidBuildFixture.CleanAndroidFolder();
        builds.Dispose();
    }

    private static List<JsonElement> Invoke(TextReader? input, params string[] arguments)
    {
        var writer = new StringWriter();
        Program.Run(arguments, writer, input);
        return Parse(writer.ToString());
    }

    private static List<JsonElement> Parse(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToList();

    private static string Json(object value) => JsonSerializer.Serialize(value);

    [Theory]
    [InlineData("android-import", "{\"source\":\"xapk\",\"path\":\"a.xapk\",\"bogus\":1}")]
    [InlineData("android-import", "{\"source\":\"zip\",\"path\":\"a.xapk\"}")]
    [InlineData("android-import", "{\"source\":0,\"path\":\"a.xapk\"}")]
    [InlineData("android-import", "{\"source\":99,\"path\":\"a.xapk\"}")]
    [InlineData("android-import", "{\"source\":\"3\",\"path\":\"a.xapk\"}")]
    [InlineData("android-remove", "{\"versionCode\":167,\"force\":true}")]
    [InlineData("android-devices", "{\"serial\":\"x\"}")]
    [InlineData("sdk-status", "{\"tools\":[]}")]
    [InlineData("android-list", "{\"all\":true}")]
    public void UnknownArgumentsAreRefused(string command, string json)
    {
        JsonElement result = Invoke(null, command, "--json-args", json)[^1];
        Assert.Equal("INVALID_ARGUMENT", result.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public void AnXapkIsImportedListedAndRemoved()
    {
        List<JsonElement> lines = Invoke(null, "android-import", "--json-args", Json(new { source = "xapk", path = builds.StandardXapk() }));
        Assert.All(lines[..^1], line => Assert.Equal("progress", line.GetProperty("type").GetString()));
        JsonElement import = lines[^1].GetProperty("data").GetProperty("import");
        Assert.Equal(("imported", 167), (import.GetProperty("outcome").GetString(), import.GetProperty("build").GetProperty("versionCode").GetInt32()));
        Assert.Equal("main_obb", import.GetProperty("build").GetProperty("files")[1].GetProperty("role").GetString());
        JsonElement listed = Invoke(null, "android-list")[^1].GetProperty("data");
        Assert.Equal(1, listed.GetProperty("builds").GetArrayLength());
        Assert.Equal(167, Invoke(null, "android-remove", "--json-args", "{\"versionCode\":167}")[^1].GetProperty("data").GetProperty("removed").GetInt32());
        Assert.Equal("NOT_FOUND", Invoke(null, "android-remove", "--json-args", "{\"versionCode\":167}")[^1].GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task ACancelLineStopsAnAdbImport()
    {
        using var adb = new FakeAndroidDebugBridgeFixture();
        var apks = new Dictionary<string, string> { ["base.apk"] = builds.Apk("base.apk") };
        var obbs = new Dictionary<string, string> { [AndroidBuildFixture.MainObbName()] = builds.Obb("main.obb", 2 * 1024 * 1024) };
        adb.WriteControl(FakeAndroidDebugBridgeFixture.Phone(apks, obbs, pullDelayMilliseconds: 40));
        var input = new BlockingReader();
        var output = new WatchedWriter();
        string json = Json(new { source = "adb", adb = adb.Program });
        Task<int> run = Task.Run(() => Program.Run(["android-import", "--json-args", json], output, input), TestContext.Current.CancellationToken);
        Assert.True(output.WaitFor("\"step\":\"pulling\",\"done\":[0-9]{3,}", TimeSpan.FromSeconds(30)), output.Text);
        input.Send("cancel");
        Assert.Equal(1, await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        JsonElement result = Parse(output.Text)[^1];
        Assert.Equal("CANCELLED", result.GetProperty("error").GetProperty("code").GetString());
        Assert.False(Directory.Exists(AndroidFolderConnection.BuildFolder(167)));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(AndroidFolderConnection.Folder), path => Path.GetFileName(path).StartsWith('.'));
    }

    // Windows PowerShell 5.1 starts a child's standard input with a UTF-8 byte order mark; the first line must still count.
    [Theory]
    [InlineData("\uFEFFcancel\n", true)]
    [InlineData("\uFEFF  cancel  \n", true)]
    [InlineData("other\n\uFEFFcancel\n", true)]
    [InlineData("\uFEFFcancelled\n", false)]
    public void TheCancelLineMayFollowAByteOrderMark(string input, bool cancels)
    {
        CancellationToken asked = new StandardInputListener(new StringReader(input), StandardInputListener.CancelLine).Start();
        bool cancelled = asked.WaitHandle.WaitOne(cancels ? TimeSpan.FromSeconds(10) : TimeSpan.FromMilliseconds(500));
        Assert.Equal(cancels, cancelled);
    }

    [Fact]
    public void AMissingAdbIsReported()
    {
        string missing = Path.Combine(builds.Folder, "none", "adb.exe");
        JsonElement status = Invoke(null, "sdk-status", "--json-args", Json(new { adb = missing }))[^1];
        Assert.False(status.GetProperty("data").GetProperty("sdks")[0].GetProperty("found").GetBoolean());
        JsonElement devices = Invoke(null, "android-devices", "--json-args", Json(new { adb = missing }))[^1];
        Assert.Equal("ADB_NOT_FOUND", devices.GetProperty("error").GetProperty("code").GetString());
    }

    // An output the test can read while the command still writes, and wait on for text matching a pattern.
    private sealed class WatchedWriter : TextWriter
    {
        private readonly StringBuilder text = new();

        public override Encoding Encoding => Encoding.UTF8;

        public string Text
        {
            get
            {
                lock (text)
                {
                    return text.ToString();
                }
            }
        }

        public override void Write(char value)
        {
            lock (text)
            {
                text.Append(value);
            }
        }

        public override void Write(string? value)
        {
            lock (text)
            {
                text.Append(value);
            }
        }

        public bool WaitFor(string pattern, TimeSpan timeout)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.Elapsed < timeout)
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(Text, pattern))
                {
                    return true;
                }
                Thread.Sleep(20);
            }
            return false;
        }
    }
}
