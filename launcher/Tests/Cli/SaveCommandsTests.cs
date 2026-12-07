// FILE: launcher/Tests/Cli/SaveCommandsTests.cs
// WHAT: Tests the save and profile commands through Program.Run on the run's default scratch location (the EEH_SAVE_KEY and EEH_SAVE_FOLDER overrides TestSaveLocation sets): unknown JSON keys are refused with INVALID_ARGUMENT, save-state names the scratch key with both overrides on, profile-list shows the adopted Main profile, and save-backup exports into a new folder (skipped while any epic.exe runs, since the CLI uses the real game check).
// ROLE: Tests
// TALKS TO: launcher/Cli/Program.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Tests/TestSaveLocation.cs

using System.Text.Json;
using EEH.Cli;
using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public sealed class SaveCommandsTests : IDisposable
{
    public SaveCommandsTests()
    {
        ScratchSaveFixture.CleanDataFolder();
    }

    public void Dispose()
    {
        ScratchSaveFixture.CleanDataFolder();
    }

    // The last line printed (the result line; progress lines come first).
    private static (int ExitCode, JsonElement Result) Invoke(params string[] arguments)
    {
        var writer = new StringWriter();
        int exitCode = Program.Run(arguments, writer);
        string last = writer.ToString().TrimEnd('\n').Split('\n')[^1];
        return (exitCode, JsonDocument.Parse(last).RootElement.Clone());
    }

    [Theory]
    [InlineData("save-restore", "{\"backup\":\"20261206_100000\",\"bogus\":1}")]
    [InlineData("profile-switch", "{\"profile\":\"profile-20261206-100000\",\"extra\":true}")]
    [InlineData("recover", "{\"choice\":\"maybe\"}")]
    [InlineData("save-list", "{\"profile\":5}")]
    public void UnknownOrWrongArgumentsAreRefused(string command, string json)
    {
        (int exitCode, JsonElement result) = Invoke(command, "--json-args", json);
        Assert.Equal(1, exitCode);
        Assert.Equal("INVALID_ARGUMENT", result.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public void SaveStateNamesTheScratchLocation()
    {
        (int exitCode, JsonElement result) = Invoke("save-state");
        Assert.Equal(0, exitCode);
        JsonElement location = result.GetProperty("data").GetProperty("location");
        Assert.StartsWith(TestSaveLocation.ScratchRoot + @"\", location.GetProperty("key").GetString());
        Assert.True(location.GetProperty("keyOverridden").GetBoolean());
        Assert.True(location.GetProperty("folderOverridden").GetBoolean());
        Assert.Equal("Main", result.GetProperty("data").GetProperty("activeProfile").GetProperty("name").GetString());
        (_, JsonElement profiles) = Invoke("profile-list");
        Assert.Equal(1, profiles.GetProperty("data").GetProperty("profiles").GetArrayLength());
    }

    [Fact]
    public void SaveBackupExportsIntoANewFolder()
    {
        Assert.SkipWhen(GameProcessConnection.IsAnyRunning(), "an epic.exe is running, so the CLI refuses save writes with GAME_RUNNING");
        string folder = Path.Combine(TestSaveLocation.RunFolder, "cli-export-" + Guid.NewGuid().ToString("N"));
        (int exitCode, JsonElement result) = Invoke("save-backup", "--json-args", JsonSerializer.Serialize(new Dictionary<string, string> { ["folder"] = folder }));
        Assert.Equal(0, exitCode);
        Assert.Equal(folder, result.GetProperty("data").GetProperty("operation").GetProperty("exportedTo").GetString());
        Assert.True(File.Exists(Path.Combine(folder, "had_key.txt")));
    }
}
