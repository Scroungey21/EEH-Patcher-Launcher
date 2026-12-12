// FILE: launcher/Tests/Actions/FlagsPlayTests.cs
// WHAT: Tests Play's switch file (Phase 5: written before every launch and left after it) against the fake game in a scratch install with a scratch save: with a record-proved patch Play writes the active profile's eeh_flags.json before the start (the fake game reports what it read) and leaves it after the session, a changed profile rewrites it (the earlier bytes kept); a patch that cannot switch refuses a profile with a switch off (FLAGS_UNSUPPORTED before any backup, sentinel or start) and plays an all-on profile, its all-on file replacing a stale one; a write that fails stops the start (FLAGS_WRITE_FAILED, the sentinel removed, no game).
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/FlagsActions.cs, launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Connections/FlagFileConnection.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FlagFileArguments.cs, launcher/Core/Shapes/FlagFileContent.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PlayArguments.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Tests/Actions/FakeGameFixture.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs

using System.Text.Json;
using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class FlagsPlayTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly Func<bool> NotRunning = () => false;
    // The gate's seams: proved by a verify record (the switches work), or patched_verified by a restoration run only (they do not).
    private static readonly Func<Install, PatchStatus> Proved = _ => new PatchStatus(PatchState.PatchedVerified, "Verified.", null, null, null, null, null, null, DateTimeOffset.UtcNow);
    private static readonly Func<Install, PatchStatus> RunProved = _ => new PatchStatus(PatchState.PatchedVerified, "Verified.", null, null, null, null, null, "run");

    private static ActionResult Play(FakeGameFixture fake, ScratchSaveFixture save, Func<Install, PatchStatus> gate) =>
        PlayActions.Play(new PlayArguments(fake.Folder, true), null, null, TestContext.Current.CancellationToken, save.Location, NotRunning, gate);

    private static Dictionary<string, object?> Quick(ScratchSaveFixture save) => new()
    {
        ["exitAfterSeconds"] = 1, ["touchSaveKey"] = save.Location.Key, ["touchSaveFolder"] = save.Folder,
    };

    private static ProfileEntry MainProfile() => Assert.Single((IReadOnlyList<ProfileEntry>)ProfilesActions.List().Data![ProfilesActions.ProfilesKey]!);

    private static string ExpectedText(string? preset = null) =>
        ((FlagFileContent)FlagsActions.ReadContent(new FlagFileArguments(Preset: preset)).Data![FlagsActions.FlagFileKey]!).Content;

    private static void UseFlags(string profileId, string preset)
    {
        var content = (FlagFileContent)FlagsActions.ReadContent(new FlagFileArguments(Preset: preset)).Data![FlagsActions.FlagFileKey]!;
        Assert.True(ProfileStoreConnection.WriteProfile(ProfileStoreConnection.ReadProfile(profileId)! with { Flags = content.Flags }));
    }

    private static int Backups() => ((IReadOnlyList<SaveBackupEntry>)SavesActions.ListBackups(new SaveListArguments()).Data![SavesActions.BackupsKey]!).Count;

    private static string? FlagsTheGameRead(FakeGameFixture fake)
    {
        JsonElement started = fake.WaitForEvent("started", Patience)!.Value;
        return started.GetProperty("flagsFile").ValueKind == JsonValueKind.Null ? null : started.GetProperty("flagsFile").GetString();
    }

    [Fact]
    public void PlayWritesTheActiveProfilesFileBeforeTheStartAndLeavesIt()
    {
        using var save = new ScratchSaveFixture("flags-play");
        save.SeedSynthetic(1);
        using var fake = new FakeGameFixture(Quick(save));
        string main = MainProfile().Id;
        Assert.True(Play(fake, save, Proved).Ok);
        Assert.Equal(ExpectedText("custom"), FlagsTheGameRead(fake));
        string path = FlagFileConnection.PathOf(fake.Folder);
        Assert.Equal(ExpectedText("custom"), File.ReadAllText(path));

        UseFlags(main, "faithful-gameplay");
        fake.WriteControl(Quick(save));
        File.Delete(Path.Combine(fake.Folder, FakeGameFixture.EventsFileName));
        Assert.True(Play(fake, save, Proved).Ok);
        Assert.Equal(ExpectedText("faithful-gameplay"), FlagsTheGameRead(fake));
        Assert.Equal(ExpectedText("faithful-gameplay"), File.ReadAllText(path));
        string copy = Assert.Single(Directory.GetFiles(FlagFileConnection.BackupFolder, "*.json"));
        Assert.Equal(ExpectedText("custom"), File.ReadAllText(copy));
    }

    [Fact]
    public void APatchThatCannotSwitchRefusesAProfileWithASwitchOffBeforeAnything()
    {
        using var save = new ScratchSaveFixture("flags-refused");
        save.SeedSynthetic(1);
        using var fake = new FakeGameFixture(Quick(save));
        UseFlags(MainProfile().Id, "faithful");
        string live = save.State();

        ActionResult refused = Play(fake, save, RunProved);

        Assert.Equal(ErrorCode.FlagsUnsupported, refused.Error!.Code);
        Assert.Contains("Main", refused.Error.Message);
        Assert.Equal(0, Backups());
        Assert.False(SessionConnection.SentinelExists());
        Assert.Empty(fake.EventNames());
        Assert.False(File.Exists(FlagFileConnection.PathOf(fake.Folder)));
        Assert.Equal(live, save.State());
    }

    // An all-on profile plays, and its all-on file replaces an earlier profile's stale one (kept first), so a helper that reads the file runs every change.
    [Fact]
    public void APatchThatCannotSwitchPlaysAnAllOnProfileAndReplacesAStaleFile()
    {
        using var save = new ScratchSaveFixture("flags-all-on");
        save.SeedSynthetic(1);
        using var fake = new FakeGameFixture(Quick(save));
        string path = FlagFileConnection.PathOf(fake.Folder);
        File.WriteAllText(path, ExpectedText("faithful"));
        Assert.True(Play(fake, save, RunProved).Ok);
        Assert.Equal(ExpectedText("custom"), FlagsTheGameRead(fake));
        Assert.Equal(ExpectedText("custom"), File.ReadAllText(path));
        Assert.Equal(ExpectedText("faithful"), File.ReadAllText(Assert.Single(Directory.GetFiles(FlagFileConnection.BackupFolder, "*.json"))));
    }

    [Fact]
    public void AFailedWriteStopsTheStart()
    {
        using var save = new ScratchSaveFixture("flags-write-failed");
        save.SeedSynthetic(1);
        using var fake = new FakeGameFixture(Quick(save));
        // A folder where the file should be: it cannot be read as the file nor replaced by it.
        Directory.CreateDirectory(FlagFileConnection.PathOf(fake.Folder));

        ActionResult failed = Play(fake, save, Proved);

        Assert.Equal(ErrorCode.FlagsWriteFailed, failed.Error!.Code);
        Assert.False(SessionConnection.SentinelExists());
        Assert.Empty(fake.EventNames());
        Assert.Equal(1, Backups());
    }
}
