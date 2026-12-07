// FILE: launcher/Tests/Shapes/SavesShapesTests.cs
// WHAT: Locks the JSON wire shapes of the Phase 3 saves and profiles records (profile.json, active.json, backup.json, the session sentinel, list rows, results and arguments), which the CLI prints, the data folder stores and restoration/tools/eeh/core.py reads.
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileMod.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/ActiveProfileRecord.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/SaveFile.cs, launcher/Core/Shapes/SaveBackupManifest.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/DeletedProfileEntry.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SaveOperationResult.cs, launcher/Core/Shapes/RecoveryChoice.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/LedgerEntry.cs, launcher/Core/Shapes/LauncherSettings.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveRestoreArguments.cs, launcher/Core/Shapes/SaveResetArguments.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/DeletedProfileArguments.cs, launcher/Core/Shapes/RecoverArguments.cs, launcher/Tests/TestSaveLocation.cs

using System.Text.Json;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class SavesShapesTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 6, 20, 30, 12, TimeSpan.Zero);

    private static readonly SaveFingerprint Fixture = new(true, 959, "8D96", "AB12", "70E7");

    [Fact]
    public void EnumsWriteSnakeCaseNames()
    {
        Assert.Equal("\"before_restore\"", JsonSerializer.Serialize(SaveBackupReason.BeforeRestore));
        Assert.Equal("\"switched_to\"", JsonSerializer.Serialize(SaveBackupReason.SwitchedTo));
        Assert.Equal("\"profile_deleted\"", JsonSerializer.Serialize(SaveBackupReason.ProfileDeleted));
        Assert.Equal("\"before_play\"", JsonSerializer.Serialize(SaveBackupReason.BeforePlay));
        Assert.Equal("\"operation\"", JsonSerializer.Serialize(SessionKind.Operation));
        Assert.Equal("\"play\"", JsonSerializer.Serialize(SessionKind.Play));
        Assert.Equal("\"profile_switch\"", JsonSerializer.Serialize(SaveOperation.ProfileSwitch));
        Assert.Equal("\"recover_restore\"", JsonSerializer.Serialize(SaveOperation.RecoverRestore));
        Assert.Equal("\"keep\"", JsonSerializer.Serialize(RecoveryChoice.Keep));
        Assert.Equal("\"restore\"", JsonSerializer.Serialize(RecoveryChoice.Restore));
    }

    [Fact]
    public void ProfileWritesTheBuildPromptShape()
    {
        var profile = new Profile("profile-20261206-203012", "Main", When, [new ProfileMod("org.example.hd", true)],
            new Dictionary<string, bool> { ["Patch_SkipTutorial"] = false }, new ProfileDisplay(1920, 1080, false), true);

        string json = JsonSerializer.Serialize(profile);

        Assert.Equal(
            "{\"id\":\"profile-20261206-203012\",\"name\":\"Main\",\"created\":\"2026-12-06T20:30:12+00:00\",\"mods\":[{\"id\":\"org.example.hd\",\"enabled\":true}]," +
            "\"flags\":{\"Patch_SkipTutorial\":false},\"display\":{\"width\":1920,\"height\":1080,\"windowed\":false},\"reshade\":true}",
            json);
        Profile back = JsonSerializer.Deserialize<Profile>(json)!;
        Assert.Equal(profile.Mods, back.Mods);
        Assert.Equal(profile.Display, back.Display);
        Assert.False(back.Flags["Patch_SkipTutorial"]);
    }

    [Fact]
    public void StoredRecordsRefuseUnknownKeys()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Profile>(
            "{\"id\":\"p\",\"name\":\"n\",\"created\":\"2026-12-06T20:30:12+00:00\",\"mods\":[],\"flags\":{},\"display\":{\"width\":1,\"height\":1,\"windowed\":true},\"reshade\":true,\"extra\":1}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ActiveProfileRecord>("{\"profile\":\"p\",\"changedUtc\":\"2026-12-06T20:30:12+00:00\",\"extra\":1}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SessionSentinel>(
            "{\"kind\":\"operation\",\"operation\":null,\"profileId\":\"p\",\"targetProfileId\":null,\"backupId\":null,\"backupFolder\":null,\"step\":\"s\",\"startedUtc\":\"2026-12-06T20:30:12+00:00\",\"processId\":1,\"extra\":1}"));
    }

    [Fact]
    public void FingerprintAndManifestWriteTheirFieldsInOrder()
    {
        var manifest = new SaveBackupManifest("20261206_213012", "profile-20261206-203012", null, When, SaveBackupReason.BeforeReset,
            @"HKCU\Software\Zadzen Games\Elements: Epic Heroes", Fixture,
            [new SaveFile("had_key.txt", 1, "6B86"), new SaveFile("persistent/eeh_local.db", 65, "70E7"), new SaveFile("save_registry.reg", 119854, "A58D")]);

        string json = JsonSerializer.Serialize(manifest);

        Assert.Equal(
            "{\"id\":\"20261206_213012\",\"profileId\":\"profile-20261206-203012\",\"profileName\":null,\"createdUtc\":\"2026-12-06T20:30:12+00:00\",\"reason\":\"before_reset\"," +
            "\"saveKey\":\"HKCU\\\\Software\\\\Zadzen Games\\\\Elements: Epic Heroes\"," +
            "\"fingerprint\":{\"hadKey\":true,\"valueCount\":959,\"registryLinesSha256\":\"8D96\",\"registryValuesSha256\":\"AB12\",\"databaseSha256\":\"70E7\"}," +
            "\"files\":[{\"path\":\"had_key.txt\",\"size\":1,\"sha256\":\"6B86\"},{\"path\":\"persistent/eeh_local.db\",\"size\":65,\"sha256\":\"70E7\"},{\"path\":\"save_registry.reg\",\"size\":119854,\"sha256\":\"A58D\"}]}",
            json);
        SaveBackupManifest back = JsonSerializer.Deserialize<SaveBackupManifest>(json)!;
        Assert.Equal(manifest.Fingerprint, back.Fingerprint);
        Assert.Equal(manifest.Files, back.Files);
    }

    [Fact]
    public void AFirstLaunchSaveHasNoHashes()
    {
        Assert.Equal(
            "{\"hadKey\":false,\"valueCount\":0,\"registryLinesSha256\":null,\"registryValuesSha256\":null,\"databaseSha256\":null}",
            JsonSerializer.Serialize(new SaveFingerprint(false, 0, null, null, null)));
    }

    [Fact]
    public void SentinelRoundTripsAndNamesItsBackup()
    {
        var sentinel = new SessionSentinel(SessionKind.Operation, SaveOperation.ProfileSwitch, "profile-a", "profile-b", "20261206_213012",
            @"C:\Data\backups\saves\profile-a\20261206_213012", "importing", When, 4242);

        string json = JsonSerializer.Serialize(sentinel);

        Assert.StartsWith("{\"kind\":\"operation\",\"operation\":\"profile_switch\",\"profileId\":\"profile-a\",\"targetProfileId\":\"profile-b\",\"backupId\":\"20261206_213012\",", json);
        Assert.Equal(sentinel, JsonSerializer.Deserialize<SessionSentinel>(json));
    }

    [Fact]
    public void ListRowsAndResultsWriteTheirFieldsInOrder()
    {
        var entry = new SaveBackupEntry("20261206_213012", "profile-a", new DateTime(2026, 12, 6, 21, 30, 12), SaveBackupReason.Manual, @"C:\B", Fixture, true, null);
        var deleted = new DeletedProfileEntry("profile-b/20261206_213012", "profile-b", "Second", new DateTime(2026, 12, 6, 21, 30, 12), @"C:\D", null, false, "backup.json cannot be read.");
        var row = new ProfileEntry("profile-a", "Main", When, true, false, 3);
        var result = new SaveOperationResult(SaveOperation.SaveReset, "profile-a", entry, Fixture, new SaveFingerprint(false, 0, null, null, null), null, ["20261101_101010"]);

        Assert.StartsWith("{\"id\":\"20261206_213012\",\"profileId\":\"profile-a\",\"created\":\"2026-12-06T21:30:12\",\"reason\":\"manual\",\"folder\":\"C:\\\\B\",\"fingerprint\":{", JsonSerializer.Serialize(entry));
        Assert.EndsWith("\"intact\":true,\"problem\":null}", JsonSerializer.Serialize(entry));
        Assert.Equal(
            "{\"backup\":\"profile-b/20261206_213012\",\"profileId\":\"profile-b\",\"name\":\"Second\",\"deleted\":\"2026-12-06T21:30:12\",\"folder\":\"C:\\\\D\",\"fingerprint\":null,\"intact\":false,\"problem\":\"backup.json cannot be read.\"}",
            JsonSerializer.Serialize(deleted));
        Assert.Equal("{\"id\":\"profile-a\",\"name\":\"Main\",\"created\":\"2026-12-06T20:30:12+00:00\",\"active\":true,\"hasStoredSave\":false,\"backupCount\":3}", JsonSerializer.Serialize(row));
        Assert.StartsWith("{\"operation\":\"save_reset\",\"profileId\":\"profile-a\",\"backup\":{", JsonSerializer.Serialize(result));
        Assert.EndsWith("\"exportedTo\":null,\"pruned\":[\"20261101_101010\"]}", JsonSerializer.Serialize(result));
    }

    [Fact]
    public void RecoveryReportAndLocationWriteTheirFieldsInOrder()
    {
        var report = new RecoveryReport(false, false, null, null, null);
        var location = new SaveLocation(@"HKCU\Software\EEHRestorationTest\x\Elements: Epic Heroes", @"C:\S\LocalLow", true, true);

        Assert.Equal("{\"pending\":false,\"inProgress\":false,\"sentinel\":null,\"backup\":null,\"resolved\":null}", JsonSerializer.Serialize(report));
        Assert.Equal(
            "{\"key\":\"HKCU\\\\Software\\\\EEHRestorationTest\\\\x\\\\Elements: Epic Heroes\",\"persistentFolder\":\"C:\\\\S\\\\LocalLow\",\"keyOverridden\":true,\"folderOverridden\":true}",
            JsonSerializer.Serialize(location));
    }

    [Fact]
    public void LedgerEntryReadsARealLedgerLineAndIgnoresNewKeys()
    {
        const string line = "{\"time\": \"2026-12-05T19:47:47\", \"test\": \"save.reset\", \"passed\": true, \"covers\": [\"system:save.reset\"], " +
                            "\"run\": \"20261205_194627_saveload_reset\", \"platform\": \"windows\", \"notes\": \"\", \"later\": 1}";

        LedgerEntry row = JsonSerializer.Deserialize<LedgerEntry>(line)!;

        Assert.Equal("save.reset", row.Test);
        Assert.True(row.Passed);
        Assert.Equal(["system:save.reset"], row.Covers);
        Assert.Equal("20261205_194627_saveload_reset", row.Run);
    }

    [Fact]
    public void SettingsKeepTheGameFolderAndReadAnOlderFile()
    {
        LauncherSettings older = JsonSerializer.Deserialize<LauncherSettings>("{\"gameFolder\":\"C:/G\"}")!;

        Assert.Equal("C:/G", older.GameFolder);
        Assert.Null(older.BackupsToKeep);
        Assert.Equal("{\"gameFolder\":\"C:/G\",\"backupsToKeep\":10}", JsonSerializer.Serialize(older with { BackupsToKeep = 10 }));
    }

    [Fact]
    public void ArgumentsRecordsReadTheirKeysAndRefuseOthers()
    {
        Assert.Equal("C:/run/save_before", JsonSerializer.Deserialize<SaveBackupArguments>("{\"folder\":\"C:/run/save_before\"}")!.Folder);
        Assert.Equal("20261206_213012", JsonSerializer.Deserialize<SaveRestoreArguments>("{\"backup\":\"20261206_213012\"}")!.Backup);
        Assert.Equal("C:/fixture", JsonSerializer.Deserialize<SaveRestoreArguments>("{\"folder\":\"C:/fixture\"}")!.Folder);
        Assert.Null(JsonSerializer.Deserialize<SaveResetArguments>("{}")!.Folder);
        Assert.Equal("profile-b", JsonSerializer.Deserialize<SaveListArguments>("{\"profile\":\"profile-b\"}")!.ProfileId);
        Assert.Equal("profile-b", JsonSerializer.Deserialize<ProfileArguments>("{\"profile\":\"profile-b\"}")!.ProfileId);
        Assert.Equal("Second", JsonSerializer.Deserialize<ProfileNameArguments>("{\"profile\":\"profile-b\",\"name\":\"Second\"}")!.Name);
        Assert.Equal("profile-b/20261206_213012", JsonSerializer.Deserialize<DeletedProfileArguments>("{\"backup\":\"profile-b/20261206_213012\"}")!.Backup);
        Assert.Equal(RecoveryChoice.Restore, JsonSerializer.Deserialize<RecoverArguments>("{\"choice\":\"restore\"}")!.Choice);
        Assert.Null(JsonSerializer.Deserialize<RecoverArguments>("{}")!.Choice);

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SaveBackupArguments>("{\"path\":\"C:/G\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SaveRestoreArguments>("{\"profile\":\"p\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ProfileArguments>("{\"name\":\"n\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DeletedProfileArguments>("{\"profile\":\"p\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RecoverArguments>("{\"choice\":\"maybe\"}"));
    }

    [Fact]
    public void TheTestRunNeverNamesTheRealSave()
    {
        Assert.NotEqual(TestSaveLocation.RealKey, Environment.GetEnvironmentVariable(TestSaveLocation.KeyVariable), StringComparer.OrdinalIgnoreCase);
        Assert.StartsWith(TestSaveLocation.ScratchRoot + @"\", Environment.GetEnvironmentVariable(TestSaveLocation.KeyVariable));
        Assert.StartsWith(TestSaveLocation.ScratchRoot + @"\", TestSaveLocation.Unique("shape").Key);
        Assert.DoesNotContain("Zadzen", Environment.GetEnvironmentVariable(TestSaveLocation.FolderVariable));
    }
}
