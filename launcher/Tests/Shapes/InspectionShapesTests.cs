// FILE: launcher/Tests/Shapes/InspectionShapesTests.cs
// WHAT: Locks the JSON wire shapes of the Phase 1 inspection records (install, file check, patch state, logs, art) that eeh-core prints and the Phase 1 plan documents.
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstallSource.cs, launcher/Core/Shapes/InstallArguments.cs, launcher/Core/Shapes/ExtractArtArguments.cs, launcher/Core/Shapes/EmptyArguments.cs, launcher/Core/Shapes/FileDifference.cs, launcher/Core/Shapes/FileDifferenceKind.cs, launcher/Core/Shapes/FileOwner.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/LogSource.cs, launcher/Core/Shapes/LogLineKind.cs, launcher/Core/Shapes/ArtSource.cs, launcher/Core/Shapes/BaselineEntry.cs

using System.Text.Json;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class InspectionShapesTests
{
    [Theory]
    [InlineData(PatchState.NotFound, "not_found")]
    [InlineData(PatchState.Original, "original")]
    [InlineData(PatchState.PatchedVerified, "patched_verified")]
    [InlineData(PatchState.PatchedOutdated, "patched_outdated")]
    [InlineData(PatchState.Modified, "modified")]
    public void PatchStatesUseTheStateMachineNames(PatchState state, string wireName)
    {
        Assert.Equal($"\"{wireName}\"", JsonSerializer.Serialize(state));
    }

    [Fact]
    public void EnumsWriteSnakeCaseNames()
    {
        Assert.Equal("\"last_used\"", JsonSerializer.Serialize(InstallSource.LastUsed));
        Assert.Equal("\"steam_library\"", JsonSerializer.Serialize(InstallSource.SteamLibrary));
        Assert.Equal("\"game_log\"", JsonSerializer.Serialize(FileOwner.GameLog));
        Assert.Equal("\"missing\"", JsonSerializer.Serialize(FileDifferenceKind.Missing));
        Assert.Equal("\"patcher\"", JsonSerializer.Serialize(LogSource.Patcher));
        Assert.Equal("\"dim\"", JsonSerializer.Serialize(LogLineKind.Dim));
        Assert.Equal("\"upscaled\"", JsonSerializer.Serialize(ArtSource.Upscaled));
    }

    [Fact]
    public void InstallWritesCamelCaseProperties()
    {
        var install = new Install(@"C:\Games\EEH", InstallSource.Argument, "4.6.3f1", 32, null);

        Assert.Equal(
            "{\"folder\":\"C:\\\\Games\\\\EEH\",\"source\":\"argument\",\"engineVersion\":\"4.6.3f1\",\"executableBits\":32,\"restorationFolder\":null}",
            JsonSerializer.Serialize(install));
    }

    [Fact]
    public void PatchStatusWritesItsFieldsInOrder()
    {
        var status = new PatchStatus(PatchState.Original, "Matches the original.", "AA", "AA", null, null, new PatchCounts(82, 81, 1, 0), null);

        Assert.Equal(
            "{\"state\":\"original\",\"reason\":\"Matches the original.\",\"liveSha256\":\"AA\",\"originalSha256\":\"AA\",\"verifiedSha256\":null,\"helperSha256\":null,\"counts\":{\"total\":82,\"applied\":81,\"noOp\":1,\"failed\":0},\"proofRun\":null,\"verifiedUtc\":null,\"interrupted\":null}",
            JsonSerializer.Serialize(status));
    }

    [Fact]
    public void FileDifferenceWritesOwnerAndKind()
    {
        var difference = new FileDifference("epic_Data/Managed/EEHOffline.dll", FileDifferenceKind.Changed, FileOwner.Patch, "91C6", "C445", 87040, 99840);

        Assert.Equal(
            "{\"path\":\"epic_Data/Managed/EEHOffline.dll\",\"kind\":\"changed\",\"owner\":\"patch\",\"baselineSha256\":\"91C6\",\"actualSha256\":\"C445\",\"baselineSize\":87040,\"actualSize\":99840}",
            JsonSerializer.Serialize(difference));
    }

    [Fact]
    public void ArgumentsReadFromJsonAndRefuseUnknownProperties()
    {
        var install = JsonSerializer.Deserialize<InstallArguments>("{\"path\":\"C:\\\\Games\"}")!;
        var art = JsonSerializer.Deserialize<ExtractArtArguments>("{\"artFolder\":\"D:\\\\Scratch\"}")!;
        var empty = JsonSerializer.Deserialize<InstallArguments>("{}")!;

        Assert.Equal(@"C:\Games", install.Path);
        Assert.Equal(@"D:\Scratch", art.ArtFolder);
        Assert.Null(art.Path);
        Assert.Null(empty.Path);
        Assert.NotNull(JsonSerializer.Deserialize<EmptyArguments>("{}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<InstallArguments>("{\"path\":\"C:\\\\Games\",\"other\":1}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ExtractArtArguments>("{\"artfolder\":\"D:\\\\Scratch\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<EmptyArguments>("{\"path\":\"C:\\\\Games\"}"));
    }

    [Fact]
    public void BaselineManifestRowsDeserializeWithTheirMtimeIgnored()
    {
        const string manifest = "[{\"path\":\"epic.exe\",\"size\":11619328,\"mtime\":\"2024-07-31T10:42:16.0000000Z\",\"sha256\":\"3EAD9FFACA9FADBB73D5A7028CACD19151AA880AF5BA44425F233EA0D47B89C9\"}]";

        var rows = JsonSerializer.Deserialize<List<BaselineEntry>>(manifest)!;

        Assert.Equal(new BaselineEntry("epic.exe", 11619328, "3EAD9FFACA9FADBB73D5A7028CACD19151AA880AF5BA44425F233EA0D47B89C9"), rows.Single());
    }
}
