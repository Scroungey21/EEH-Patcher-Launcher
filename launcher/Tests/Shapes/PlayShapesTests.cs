// FILE: launcher/Tests/Shapes/PlayShapesTests.cs
// WHAT: Locks the JSON wire shapes of the Phase 4 play loop records (session lines, the session summary, the Play sentinel fields, the recovery report's gameRunning, the launch options and graphics records and arguments), which the CLI prints, the data folder stores and the smoke reads.
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/PlayArguments.cs, launcher/Core/Shapes/SessionState.cs, launcher/Core/Shapes/SessionEnding.cs, launcher/Core/Shapes/DialogOutcome.cs, launcher/Core/Shapes/SessionLine.cs, launcher/Core/Shapes/SessionSummary.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/LauncherSettings.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/PatchClassEntry.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/LaunchOptions.cs, launcher/Core/Shapes/GraphicsArguments.cs, launcher/Core/Shapes/GameplayArguments.cs, launcher/Core/Shapes/FlagFileArguments.cs, launcher/Core/Shapes/FlagFileContent.cs, launcher/Core/Shapes/SeededProfilesRecord.cs

using System.Text.Json;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class PlayShapesTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 7, 9, 30, 0, TimeSpan.Zero);

    private static readonly string[] Arguments = ["-screen-fullscreen", "1", "-screen-width", "1920", "-screen-height", "1080"];

    [Fact]
    public void EnumsWriteSnakeCaseNames()
    {
        Assert.Equal("\"starting\"", JsonSerializer.Serialize(SessionState.Starting));
        Assert.Equal("\"running\"", JsonSerializer.Serialize(SessionState.Running));
        Assert.Equal("\"exited\"", JsonSerializer.Serialize(SessionState.Exited));
        Assert.Equal("\"normal\"", JsonSerializer.Serialize(SessionEnding.Normal));
        Assert.Equal("\"force_quit\"", JsonSerializer.Serialize(SessionEnding.ForceQuit));
        Assert.Equal("\"exited_with_error\"", JsonSerializer.Serialize(SessionEnding.ExitedWithError));
        Assert.Equal("\"dismissed\"", JsonSerializer.Serialize(DialogOutcome.Dismissed));
        Assert.Equal("\"not_seen\"", JsonSerializer.Serialize(DialogOutcome.NotSeen));
        Assert.Equal("\"left_to_caller\"", JsonSerializer.Serialize(DialogOutcome.LeftToCaller));
        Assert.Equal("\"on\"", JsonSerializer.Serialize(ReshadeState.On));
        Assert.Equal("\"off\"", JsonSerializer.Serialize(ReshadeState.Off));
        Assert.Equal("\"not_installed\"", JsonSerializer.Serialize(ReshadeState.NotInstalled));
        Assert.Equal("\"conflict\"", JsonSerializer.Serialize(ReshadeState.Conflict));
        Assert.Equal("\"faithful\"", JsonSerializer.Serialize(GameplayMode.Faithful));
        Assert.Equal("\"custom\"", JsonSerializer.Serialize(GameplayMode.Custom));
    }

    [Fact]
    public void SessionLinesWriteOnlyTheFieldsKnownAtTheirState()
    {
        Assert.Equal("{\"type\":\"session\",\"state\":\"starting\"}", JsonSerializer.Serialize(new SessionLine(SessionState.Starting)));
        Assert.Equal("{\"type\":\"session\",\"state\":\"running\",\"processId\":4321}",
            JsonSerializer.Serialize(new SessionLine(SessionState.Running, ProcessId: 4321)));
        Assert.Equal("{\"type\":\"session\",\"state\":\"exited\",\"exitCode\":0,\"dialog\":\"dismissed\",\"ending\":\"normal\"}",
            JsonSerializer.Serialize(new SessionLine(SessionState.Exited, ExitCode: 0, Dialog: DialogOutcome.Dismissed, Ending: SessionEnding.Normal)));
    }

    [Fact]
    public void SummaryWritesItsFieldsInOrder()
    {
        var summary = new SessionSummary("profile-20261206-203012", "20261207_093000", 4321, Arguments, ReshadeState.Off, When, When.AddSeconds(95), 95,
            1, SessionEnding.ExitedWithError, DialogOutcome.Dismissed, true, "The game ended with an error.");

        string json = JsonSerializer.Serialize(summary);

        Assert.Equal(
            "{\"profileId\":\"profile-20261206-203012\",\"backupId\":\"20261207_093000\",\"processId\":4321," +
            "\"arguments\":[\"-screen-fullscreen\",\"1\",\"-screen-width\",\"1920\",\"-screen-height\",\"1080\"],\"reshade\":\"off\"," +
            "\"startedUtc\":\"2026-12-07T09:30:00+00:00\",\"endedUtc\":\"2026-12-07T09:31:35+00:00\",\"seconds\":95,\"exitCode\":1," +
            "\"ending\":\"exited_with_error\",\"dialog\":\"dismissed\",\"sentinelKept\":true,\"sentence\":\"The game ended with an error.\"}",
            json);
    }

    [Fact]
    public void PlaySentinelAddsItsGameFieldsAndOperationSentinelStaysUnchanged()
    {
        var operation = new SessionSentinel(SessionKind.Operation, SaveOperation.SaveReset, "p", null, "b", "f", "importing", When, 7, "K", "F");
        var play = new SessionSentinel(SessionKind.Play, null, "p", null, "b", "f", "exited", When, 7, "K", "F",
            @"C:\Game", 4321, When, 1, SessionEnding.ExitedWithError);

        string operationJson = JsonSerializer.Serialize(operation);
        string playJson = JsonSerializer.Serialize(play);

        Assert.DoesNotContain("installFolder", operationJson);
        Assert.DoesNotContain("gameProcessId", operationJson);
        Assert.DoesNotContain("ending", operationJson);
        Assert.EndsWith(
            ",\"saveKey\":\"K\",\"saveFolder\":\"F\",\"installFolder\":\"C:\\\\Game\",\"gameProcessId\":4321," +
            "\"gameStartedUtc\":\"2026-12-07T09:30:00+00:00\",\"gameExitCode\":1,\"ending\":\"exited_with_error\"}",
            playJson);
        Assert.Equal(play, JsonSerializer.Deserialize<SessionSentinel>(playJson));
        Assert.Equal(operation, JsonSerializer.Deserialize<SessionSentinel>(operationJson));
    }

    [Fact]
    public void RecoveryReportWritesGameRunningOnlyWhenKnown()
    {
        string withoutGame = JsonSerializer.Serialize(new RecoveryReport(false, false, null, null, null));
        string withGame = JsonSerializer.Serialize(new RecoveryReport(true, false, null, null, null, true));

        Assert.Equal("{\"pending\":false,\"inProgress\":false,\"sentinel\":null,\"backup\":null,\"resolved\":null}", withoutGame);
        Assert.Equal("{\"pending\":true,\"inProgress\":false,\"sentinel\":null,\"backup\":null,\"resolved\":null,\"gameRunning\":true}", withGame);
    }

    [Fact]
    public void SettingsWriteReturnToLauncherOnlyWhenSet()
    {
        Assert.Equal("{\"gameFolder\":\"C:/G\",\"backupsToKeep\":10}", JsonSerializer.Serialize(new LauncherSettings("C:/G", 10)));
        Assert.Equal("{\"gameFolder\":null,\"backupsToKeep\":null,\"returnToLauncher\":false}",
            JsonSerializer.Serialize(new LauncherSettings(ReturnToLauncher: false)));
        Assert.Null(JsonSerializer.Deserialize<LauncherSettings>("{\"gameFolder\":\"C:/G\"}")!.ReturnToLauncher);
    }

    [Fact]
    public void LaunchOptionsWriteTheirFieldsInOrder()
    {
        var row = new GameplayEntry("Patch_HeroType_IsAvailable_UnlockAll", "gameplay_modification", "All heroes available", true, true, "why");
        var options = new LaunchOptions("p", GameplayMode.Custom, false, [row], [], ReshadeState.On, true, new ProfileDisplay(1920, 1080, false),
            [new DisplayResolution(1280, 720)], Arguments);

        string json = JsonSerializer.Serialize(options);

        Assert.Equal(
            "{\"profileId\":\"p\",\"mode\":\"custom\",\"modeChoosable\":false,\"gameplay\":[{\"patch\":\"Patch_HeroType_IsAvailable_UnlockAll\"," +
            "\"class\":\"gameplay_modification\",\"title\":\"All heroes available\",\"on\":true,\"locked\":true,\"why\":\"why\"}],\"comfort\":[]," +
            "\"reshade\":\"on\",\"profileReshade\":true,\"display\":{\"width\":1920,\"height\":1080,\"windowed\":false}," +
            "\"resolutions\":[{\"width\":1280,\"height\":720}]," +
            "\"arguments\":[\"-screen-fullscreen\",\"1\",\"-screen-width\",\"1920\",\"-screen-height\",\"1080\"],\"flagsSupported\":false,\"flagsReason\":null," +
            "\"gameplayMods\":null}",
            json);
        // Phase 6 (decision H1): the enabled gameplay-changing mods in load order, last.
        Assert.EndsWith(",\"gameplayMods\":[\"test.bravo\"]}", JsonSerializer.Serialize(options with { GameplayMods = ["test.bravo"] }));
    }

    [Fact]
    public void PatchClassEntryReadsTheRestorationFileShape()
    {
        PatchClassEntry entry = JsonSerializer.Deserialize<PatchClassEntry>(
            "{\"class\":\"qol\",\"why\":\"w\",\"toggle\":true,\"review\":\"r\",\"later\":1}")!;
        PatchClassEntry bare = JsonSerializer.Deserialize<PatchClassEntry>("{\"class\":\"offline_adaptation\",\"why\":\"w\"}")!;

        Assert.Equal(new PatchClassEntry("qol", "w", true, "r"), entry);
        Assert.Null(bare.Toggle);
    }

    [Fact]
    public void ArgumentsReadTheirDefaultsAndRefuseUnknownKeys()
    {
        Assert.True(JsonSerializer.Deserialize<PlayArguments>("{}")!.DismissDialog);
        Assert.False(JsonSerializer.Deserialize<PlayArguments>("{\"path\":\"C:/G\",\"dismissDialog\":false}")!.DismissDialog);
        Assert.Equal(new GraphicsArguments("C:/G", false, 1280, 720, true),
            JsonSerializer.Deserialize<GraphicsArguments>("{\"path\":\"C:/G\",\"reshade\":false,\"width\":1280,\"height\":720,\"windowed\":true}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PlayArguments>("{\"dismissDialogs\":false}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GraphicsArguments>("{\"resolution\":1}"));
    }

    // Phase 5: the switch shapes' wire names and order; unknown keys are refused.
    [Fact]
    public void TheSwitchShapesWriteTheirFieldsAndRefuseUnknownKeys()
    {
        Assert.Equal("{\"path\":\"C:/G\",\"profile\":null,\"key\":\"K\",\"on\":true,\"mode\":null}", JsonSerializer.Serialize(new GameplayArguments("C:/G", Key: "K", On: true)));
        Assert.Equal(new GameplayArguments(Mode: "faithful", ProfileId: "p"), JsonSerializer.Deserialize<GameplayArguments>("{\"mode\":\"faithful\",\"profile\":\"p\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GameplayArguments>("{\"mode\":\"faithful\",\"extra\":1}"));
        Assert.Equal(new FlagFileArguments(Preset: "qol-off"), JsonSerializer.Deserialize<FlagFileArguments>("{\"preset\":\"qol-off\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<FlagFileArguments>("{\"presets\":\"qol-off\"}"));
        var content = new FlagFileContent("preset:custom", new Dictionary<string, bool> { ["A"] = true }, "{\n  \"A\": true\n}\n", "AB");
        Assert.Equal("{\"source\":\"preset:custom\",\"flags\":{\"A\":true},\"content\":\"{\\n  \\u0022A\\u0022: true\\n}\\n\",\"sha256\":\"AB\"}", JsonSerializer.Serialize(content));
        var seeded = new SeededProfilesRecord(new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));
        Assert.Equal("{\"faithful\":\"2026-12-08T10:00:00+00:00\"}", JsonSerializer.Serialize(seeded));
        Assert.Null(JsonSerializer.Deserialize<SeededProfilesRecord>("{\"faithful\":null}")!.Faithful);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SeededProfilesRecord>("{\"faithful\":null,\"other\":1}"));
    }
}
