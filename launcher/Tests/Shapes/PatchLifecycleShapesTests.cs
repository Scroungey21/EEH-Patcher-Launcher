// FILE: launcher/Tests/Shapes/PatchLifecycleShapesTests.cs
// WHAT: Locks the JSON wire shapes of the Phase 2 patch lifecycle records (backups, verify, operations, journal, verify record, arguments), which the CLI prints and restoration/tools/eeh/core.py reads.
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/BackupKind.cs, launcher/Core/Shapes/BackupManifest.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchOutcome.cs, launcher/Core/Shapes/VerifyResult.cs, launcher/Core/Shapes/FileChange.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchVerifyRecord.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/VerifyArguments.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/RollbackArguments.cs

using System.Text.Json;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class PatchLifecycleShapesTests
{
    [Fact]
    public void EnumsWriteSnakeCaseNames()
    {
        Assert.Equal("\"launcher\"", JsonSerializer.Serialize(BackupKind.Launcher));
        Assert.Equal("\"deploy\"", JsonSerializer.Serialize(BackupKind.Deploy));
        Assert.Equal("\"repair\"", JsonSerializer.Serialize(PatchOperation.Repair));
        Assert.Equal("\"remove_patch\"", JsonSerializer.Serialize(PatchOperation.RemovePatch));
        Assert.Equal("\"rollback\"", JsonSerializer.Serialize(PatchOperation.Rollback));
        Assert.Equal("\"deploy\"", JsonSerializer.Serialize(PatchOperation.Deploy));
    }

    [Fact]
    public void BackupManifestRoundTripsWithAnAbsentHelper()
    {
        var manifest = new BackupManifest(
            "20261206_153012", new DateTimeOffset(2026, 12, 6, 14, 30, 12, TimeSpan.Zero), PatchOperation.Repair, null, @"C:\Games\EEH", "B1FE",
            [new BackupFile("Assembly-CSharp.dll", true, 2712064, "B1FE"), new BackupFile("EEHOffline.dll", false, null, null)]);

        string json = JsonSerializer.Serialize(manifest);

        Assert.Equal(
            "{\"id\":\"20261206_153012\",\"createdUtc\":\"2026-12-06T14:30:12+00:00\",\"reason\":\"repair\",\"rolledBackTo\":null,\"installFolder\":\"C:\\\\Games\\\\EEH\",\"originalSha256\":\"B1FE\"," +
            "\"files\":[{\"name\":\"Assembly-CSharp.dll\",\"present\":true,\"size\":2712064,\"sha256\":\"B1FE\"},{\"name\":\"EEHOffline.dll\",\"present\":false,\"size\":null,\"sha256\":null}]}",
            json);
        BackupManifest back = JsonSerializer.Deserialize<BackupManifest>(json)!;
        Assert.Equal(manifest.Id, back.Id);
        Assert.Equal(manifest.Files, back.Files);
    }

    [Fact]
    public void BackupManifestRefusesUnknownKeys()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<BackupManifest>(
            "{\"id\":\"x\",\"createdUtc\":\"2026-12-06T14:30:12+00:00\",\"reason\":\"repair\",\"rolledBackTo\":null,\"installFolder\":\"C\",\"originalSha256\":null,\"files\":[],\"extra\":1}"));
    }

    [Fact]
    public void BackupEntryWritesItsFieldsInOrder()
    {
        var entry = new BackupEntry(
            "live_20261205_193835", BackupKind.Deploy, new DateTime(2026, 12, 5, 19, 38, 35), PatchOperation.Deploy, null, @"C:\R\live_20261205_193835",
            [new BackupFile("Assembly-CSharp.dll", true, 1, "AA")], PatchState.PatchedOutdated);

        Assert.Equal(
            "{\"id\":\"live_20261205_193835\",\"kind\":\"deploy\",\"created\":\"2026-12-05T19:38:35\",\"reason\":\"deploy\",\"rolledBackTo\":null,\"folder\":\"C:\\\\R\\\\live_20261205_193835\"," +
            "\"files\":[{\"name\":\"Assembly-CSharp.dll\",\"present\":true,\"size\":1,\"sha256\":\"AA\"}],\"assemblyState\":\"patched_outdated\"}",
            JsonSerializer.Serialize(entry));
    }

    [Fact]
    public void VerifyResultCarriesWhatVerifyBuildRecords()
    {
        var result = new VerifyResult(
            "B1FE", "E43B", "7DEA", "7DEA", true, "C445", "C445", true, true, true, new PatchCounts(2, 1, 1, 0),
            [new PatchOutcome("Patch_A", "applied", null), new PatchOutcome("Patch_B", "no-op", null)], null, 12.5);

        Assert.Equal(
            "{\"originalSha256\":\"B1FE\",\"patcherSha256\":\"E43B\",\"freshSha256\":\"7DEA\",\"liveSha256\":\"7DEA\",\"patchedMatchesLive\":true," +
            "\"helperReferenceSha256\":\"C445\",\"helperLiveSha256\":\"C445\",\"helperMatchesLive\":true,\"patcherRan\":true,\"ilValid\":true," +
            "\"counts\":{\"total\":2,\"applied\":1,\"noOp\":1,\"failed\":0}," +
            "\"patches\":[{\"name\":\"Patch_A\",\"status\":\"applied\",\"error\":null},{\"name\":\"Patch_B\",\"status\":\"no-op\",\"error\":null}],\"outputFolder\":null,\"seconds\":12.5}",
            JsonSerializer.Serialize(result));
    }

    [Fact]
    public void PatchOperationResultWritesFilesBeforeAndAfter()
    {
        var result = new PatchOperationResult(
            PatchOperation.RemovePatch, true, null, [new FileChange("Assembly-CSharp.dll", "7DEA", "B1FE"), new FileChange("EEHOffline.dll", "C445", null)], null);

        Assert.Equal(
            "{\"operation\":\"remove_patch\",\"changed\":true,\"backup\":null," +
            "\"files\":[{\"name\":\"Assembly-CSharp.dll\",\"beforeSha256\":\"7DEA\",\"afterSha256\":\"B1FE\"},{\"name\":\"EEHOffline.dll\",\"beforeSha256\":\"C445\",\"afterSha256\":null}],\"rolledBackTo\":null}",
            JsonSerializer.Serialize(result));
    }

    [Fact]
    public void JournalAndVerifyRecordRoundTrip()
    {
        var journal = new PatchJournal(PatchOperation.Rollback, @"C:\Games\EEH", "20261206_153012", "writing", new DateTimeOffset(2026, 12, 6, 14, 30, 12, TimeSpan.Zero), 42,
            ["epic_Data/Managed/Assembly-CSharp.dll.eeh-writing"]);
        var record = new PatchVerifyRecord("B1FE", "E43B", "7DEA", "C445", new PatchCounts(82, 81, 1, 0), new DateTimeOffset(2026, 12, 6, 14, 30, 12, TimeSpan.Zero));

        PatchJournal journalBack = JsonSerializer.Deserialize<PatchJournal>(JsonSerializer.Serialize(journal))!;
        PatchVerifyRecord recordBack = JsonSerializer.Deserialize<PatchVerifyRecord>(JsonSerializer.Serialize(record))!;

        Assert.Equal("writing", journalBack.Step);
        Assert.Equal(journal.TemporaryFiles, journalBack.TemporaryFiles);
        Assert.Equal(record, recordBack);
        Assert.Contains("\"operation\":\"rollback\"", JsonSerializer.Serialize(journal));
    }

    [Fact]
    public void ArgumentsRecordsReadTheirKeysAndRefuseOthers()
    {
        VerifyArguments verify = JsonSerializer.Deserialize<VerifyArguments>("{\"path\":\"C:/G\",\"patcher\":\"C:/P.exe\",\"helper\":\"C:/H.dll\",\"outputFolder\":\"C:/O\"}")!;
        RepairArguments repair = JsonSerializer.Deserialize<RepairArguments>("{\"path\":\"C:/G\",\"patcher\":\"C:/P.exe\",\"helper\":\"C:/H.dll\"}")!;
        RollbackArguments rollback = JsonSerializer.Deserialize<RollbackArguments>("{\"backup\":\"live_20261205_193835\"}")!;

        Assert.Equal("C:/O", verify.OutputFolder);
        Assert.Equal("C:/H.dll", repair.Helper);
        Assert.Equal("live_20261205_193835", rollback.Backup);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RepairArguments>("{\"outputFolder\":\"C:/O\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RollbackArguments>("{\"folder\":\"C:/O\"}"));
    }
}
