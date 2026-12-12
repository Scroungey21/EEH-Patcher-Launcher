// FILE: launcher/Tests/Actions/FlagsActionsTests.cs
// WHAT: Tests the Phase 5 switch actions on a scratch save and fake installs: flag-file (presets, the active profile, the argument refusals), flags-write and gameplay-set refused with FLAGS_UNSUPPORTED (nothing written) until verify leaves a record for the install, then gameplay-set storing a mode or one switch in the profile (and refusing unknown keys and modes), flags-write writing the active profile's exact bytes, leaving the same bytes alone and keeping earlier ones in backups\flags; profile-create writing every switch off, adoption giving Main every switch on, and the app's start (PrepareStore) seeding the Faithful profile once (every switch off, no stored save, the live save untouched), not again after it is deleted (nor when seeded.json is there but locked or damaged), not while session.lock is held, and migrating a profile from before Phase 5 to every switch on.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/FlagsActions.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Connections/FlagFileConnection.cs, launcher/Core/Connections/IlPatcherConnection.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/FlagFileArguments.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/SeededProfilesRecord.cs, launcher/Core/Shapes/FlagFileContent.cs, launcher/Core/Shapes/GameplayArguments.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/InstallArguments.cs, launcher/Core/Shapes/LaunchOptions.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/VerifyArguments.cs, launcher/Tests/Actions/FakePatcher.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Tests/Rules/GameplayRulesTests.cs

using System.Text;
using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class FlagsActionsTests
{
    private static readonly Func<bool> NotRunning = () => false;
    private static readonly Func<string, bool> NotRunningFrom = _ => false;
    private static readonly FlagCatalogue Catalogue = GameplayRulesTests.PhaseFiveCatalogue;

    private static ActionResult Ok(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return result;
    }

    private static void AssertRefused(ErrorCode code, ActionResult result)
    {
        Assert.False(result.Ok);
        Assert.Equal(code, result.Error!.Code);
    }

    private static FlagFileContent Content(ActionResult result) => (FlagFileContent)Ok(result).Data![FlagsActions.FlagFileKey]!;

    private static LaunchOptions Options(ActionResult result) => (LaunchOptions)Ok(result).Data![LaunchOptionsActions.OptionsKey]!;

    private static IReadOnlyList<ProfileEntry> Profiles() => (IReadOnlyList<ProfileEntry>)Ok(ProfilesActions.List()).Data![ProfilesActions.ProfilesKey]!;

    private static Profile Stored(string id) => ProfileStoreConnection.ReadProfile(id)!;

    private static int KeptCopies() => Directory.Exists(FlagFileConnection.BackupFolder) ? Directory.GetFiles(FlagFileConnection.BackupFolder, "*.json").Length : 0;

    // A fake install whose live DLL is the fake patcher's fresh build and whose helper is the shipped one; verified: verify left its record.
    private static (GameFolderFixture Game, byte[] Original) Install(bool verified)
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        game.WriteGameFile(GameFolderFixture.LivePath, FakePatcher.FreshOf(original));
        File.Copy(IlPatcherConnection.ShippedHelperPath, game.GamePath(GameFolderFixture.HelperPath), overwrite: true);
        if (verified)
        {
            Ok(PatchActions.Verify(new VerifyArguments(game.Folder), null, FakePatcher.Clean));
            Assert.Equal(PatchState.PatchedVerified, ((PatchStatus)PatchActions.GetPatchState(game.Folder).Data![PatchActions.PatchKey]!).State);
        }
        return (game, original);
    }

    [Fact]
    public void FlagFileGivesThePresetsAndTheActiveProfile()
    {
        using var save = new ScratchSaveFixture("flag-file");
        FlagFileContent faithful = Content(FlagsActions.ReadContent(new FlagFileArguments(Preset: "faithful")));
        Assert.Equal("preset:faithful", faithful.Source);
        Assert.Equal(Catalogue.Keys, faithful.Flags.Keys);
        Assert.All(faithful.Flags.Values, Assert.False);
        Assert.StartsWith("{\n  \"Patch_FinishLevelHelper_GetPartyExp_Rate\": false,", faithful.Content);
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(faithful.Content))), faithful.Sha256);
        FlagFileContent gameplayOff = Content(FlagsActions.ReadContent(new FlagFileArguments(Preset: "faithful-gameplay")));
        Assert.Equal(4, gameplayOff.Flags.Values.Count(on => on));
        // No profile store yet: adoption makes Main, whose map is every switch on.
        FlagFileContent active = Content(FlagsActions.ReadContent(new FlagFileArguments()));
        ProfileEntry main = Assert.Single(Profiles());
        Assert.Equal("profile:" + main.Id, active.Source);
        Assert.All(active.Flags.Values, Assert.True);
        FlagFileContent byId = Content(FlagsActions.ReadContent(new FlagFileArguments(ProfileId: main.Id)));
        Assert.Equal((active.Source, active.Content, active.Sha256), (byId.Source, byId.Content, byId.Sha256));
        AssertRefused(ErrorCode.InvalidArgument, FlagsActions.ReadContent(new FlagFileArguments(main.Id, "faithful")));
        AssertRefused(ErrorCode.InvalidArgument, FlagsActions.ReadContent(new FlagFileArguments(Preset: "everything")));
        AssertRefused(ErrorCode.ProfileNotFound, FlagsActions.ReadContent(new FlagFileArguments(ProfileId: "profile-20990101-000000")));
    }

    [Fact]
    public void WithoutAVerifyRecordNothingCanSwitchAndNothingIsWritten()
    {
        using var save = new ScratchSaveFixture("flags-unsupported");
        (GameFolderFixture game, _) = Install(verified: false);
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        AssertRefused(ErrorCode.FlagsUnsupported, FlagsActions.WriteActive(new InstallArguments(game.Folder), save.Location, NotRunningFrom));
        ProfileEntry main = Assert.Single(Profiles());
        IReadOnlyDictionary<string, bool> flags = Stored(main.Id).Flags;
        AssertRefused(ErrorCode.FlagsUnsupported, LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder, Mode: "faithful"), save.Location));
        Assert.Equal(flags, Stored(main.Id).Flags);
        Assert.Equal(before, game.Snapshot());
        LaunchOptions options = Options(LaunchOptionsActions.Read(game.Folder));
        Assert.False(options.FlagsSupported);
        Assert.All(options.Gameplay, entry => Assert.True(entry.Locked && entry.On));
    }

    [Fact]
    public void GameplaySetStoresAModeOrOneSwitchOnceThePatchIsVerified()
    {
        using var save = new ScratchSaveFixture("gameplay-set");
        (GameFolderFixture game, _) = Install(verified: true);
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        LaunchOptions faithful = Options(LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder, Mode: "faithful"), save.Location));
        Assert.True(faithful.FlagsSupported);
        Assert.Null(faithful.FlagsReason);
        Assert.Equal((GameplayMode.Faithful, true), (faithful.Mode, faithful.ModeChoosable));
        Assert.All(faithful.Gameplay, entry => Assert.False(entry.On || entry.Locked));
        Assert.All(faithful.Comfort, entry => Assert.True(entry.On));
        LaunchOptions unlocked = Options(LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder, Key: FlagsActions.UnlockAllKey, On: true), save.Location));
        Assert.Equal([FlagsActions.UnlockAllKey], unlocked.Gameplay.Where(entry => entry.On).Select(entry => entry.Patch));
        Assert.Equal(GameplayMode.Custom, unlocked.Mode);
        IReadOnlyDictionary<string, bool> stored = Stored(unlocked.ProfileId).Flags;
        Assert.Equal(Catalogue.Keys, stored.Keys);
        Assert.Equal(5, stored.Values.Count(on => on));
        AssertRefused(ErrorCode.InvalidArgument, LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder, Key: "Patch_Nope", On: true), save.Location));
        AssertRefused(ErrorCode.InvalidArgument, LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder, Mode: "sometimes"), save.Location));
        AssertRefused(ErrorCode.InvalidArgument, LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder), save.Location));
        AssertRefused(ErrorCode.InvalidArgument, LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder, Key: FlagsActions.UnlockAllKey, On: true, Mode: "custom"), save.Location));
        Assert.Equal(stored, Stored(unlocked.ProfileId).Flags);
        // gameplay-set changes only the profile: the game folder is as it was.
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void FlagsWriteWritesTheActiveProfilesBytesAndKeepsEarlierOnes()
    {
        using var save = new ScratchSaveFixture("flags-write");
        (GameFolderFixture game, _) = Install(verified: true);
        using GameFolderFixture cleanup = game;
        string path = FlagFileConnection.PathOf(game.Folder);
        int kept = KeptCopies();
        FlagFileContent first = Content(FlagsActions.WriteActive(new InstallArguments(game.Folder), save.Location, NotRunningFrom));
        Assert.All(first.Flags.Values, Assert.True);
        Assert.Equal(first.Content, File.ReadAllText(path));
        Assert.Equal(Encoding.UTF8.GetBytes(first.Content), File.ReadAllBytes(path));
        Assert.Equal(kept, KeptCopies());
        Content(FlagsActions.WriteActive(new InstallArguments(game.Folder), save.Location, NotRunningFrom));
        Assert.Equal(kept, KeptCopies());
        Ok(LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder, Mode: "faithful"), save.Location));
        FlagFileContent second = Content(FlagsActions.WriteActive(new InstallArguments(game.Folder), save.Location, NotRunningFrom));
        Assert.Equal(second.Content, File.ReadAllText(path));
        Assert.Equal(kept + 1, KeptCopies());
        string newest = Directory.GetFiles(FlagFileConnection.BackupFolder, "*.json").OrderBy(name => name, StringComparer.Ordinal).Last();
        Assert.Equal(first.Content, File.ReadAllText(newest));
        AssertRefused(ErrorCode.GameRunning, FlagsActions.WriteActive(new InstallArguments(game.Folder), save.Location, _ => true));
        // A file the launcher cannot read is not replaced.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Ok(LaunchOptionsActions.SetGameplay(new GameplayArguments(game.Folder, Mode: "custom"), save.Location));
            AssertRefused(ErrorCode.FlagsWriteFailed, FlagsActions.WriteActive(new InstallArguments(game.Folder), save.Location, NotRunningFrom));
        }
        Assert.Equal(second.Content, File.ReadAllText(path));
    }

    [Fact]
    public void NewProfilesHaveEverySwitchOffAndMainEveryOneOn()
    {
        using var save = new ScratchSaveFixture("flags-new-profiles");
        ProfileEntry main = Assert.Single(Profiles());
        Assert.Equal("Main", main.Name);
        Assert.All(Stored(main.Id).Flags.Values, Assert.True);
        var created = (ProfileEntry)Ok(ProfilesActions.Create(new ProfileNameArguments(Name: "Fresh"), null, save.Location, NotRunning)).Data![ProfilesActions.ProfileKey]!;
        Assert.Equal(Catalogue.Keys, Stored(created.Id).Flags.Keys);
        Assert.All(Stored(created.Id).Flags.Values, Assert.False);
        // A CLI read never seeds the Faithful profile: only the app's start does.
        Assert.DoesNotContain(Profiles(), entry => entry.Name == "Faithful");
    }

    [Fact]
    public void TheAppsStartSeedsFaithfulOnceAfterAdoption()
    {
        using var save = new ScratchSaveFixture("flags-seed");
        save.SeedSynthetic(1);
        string live = save.State();
        ProfilesActions.PrepareStore();
        IReadOnlyList<ProfileEntry> profiles = Profiles();
        Assert.Equal(["Main", "Faithful"], profiles.Select(entry => entry.Name));
        ProfileEntry main = profiles[0], faithful = profiles[1];
        Assert.True(main.Active);
        Assert.False(faithful.Active || faithful.HasStoredSave);
        Assert.False(ProfileStoreConnection.HasSlot(faithful.Id));
        Assert.All(Stored(main.Id).Flags.Values, Assert.True);
        Assert.Equal(Catalogue.Keys, Stored(faithful.Id).Flags.Keys);
        Assert.All(Stored(faithful.Id).Flags.Values, Assert.False);
        Assert.NotNull(ProfileStoreConnection.ReadSeeded()?.Faithful);
        Assert.Equal(live, save.State());
        ProfilesActions.PrepareStore();
        Assert.Equal(2, Profiles().Count);
        Ok(ProfilesActions.Delete(new ProfileArguments(faithful.Id), null, save.Location, NotRunning));
        ProfilesActions.PrepareStore();
        Assert.Equal(["Main"], Profiles().Select(entry => entry.Name));
        Assert.Equal(live, save.State());
    }

    // A seeded.json that is there but does not read (held by a scanner, or damaged) counts as seeded: a deleted Faithful profile never comes back.
    [Fact]
    public void AnUnreadableSeedRecordNeverSeedsFaithfulAgain()
    {
        using var save = new ScratchSaveFixture("flags-seed-locked");
        ProfilesActions.PrepareStore();
        ProfileEntry faithful = Assert.Single(Profiles(), entry => entry.Name == "Faithful");
        Ok(ProfilesActions.Delete(new ProfileArguments(faithful.Id), null, save.Location, NotRunning));
        string record = Path.Combine(ProfileStoreConnection.Root, "seeded.json");

        using (new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.NotNull(ProfileStoreConnection.ReadSeeded());
            ProfilesActions.PrepareStore();
        }
        Assert.Equal(["Main"], Profiles().Select(entry => entry.Name));

        File.WriteAllText(record, "{ not json");
        Assert.NotNull(ProfileStoreConnection.ReadSeeded());
        ProfilesActions.PrepareStore();
        Assert.Equal(["Main"], Profiles().Select(entry => entry.Name));

        File.Delete(record);
        Assert.Null(ProfileStoreConnection.ReadSeeded());
    }

    [Fact]
    public void TheAppsStartWaitsForTheSessionLockAndMigratesOldProfiles()
    {
        using var save = new ScratchSaveFixture("flags-migrate");
        using (IDisposable? held = SessionConnection.LockSession())
        {
            Assert.NotNull(held);
            ProfilesActions.PrepareStore();
            Assert.Empty(ProfileStoreConnection.ProfileIds());
        }
        ProfileEntry main = Assert.Single(Profiles());
        Assert.True(ProfileStoreConnection.WriteProfile(Stored(main.Id) with { Flags = new Dictionary<string, bool>() }));
        Assert.True(ProfileStoreConnection.WriteSeeded(new SeededProfilesRecord(DateTimeOffset.UtcNow)));
        ProfilesActions.PrepareStore();
        Assert.Equal(Catalogue.Keys, Stored(main.Id).Flags.Keys);
        Assert.All(Stored(main.Id).Flags.Values, Assert.True);
        Assert.Single(Profiles());
    }
}
