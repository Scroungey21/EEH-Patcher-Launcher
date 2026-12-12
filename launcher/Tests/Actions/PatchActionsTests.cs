// FILE: launcher/Tests/Actions/PatchActionsTests.cs
// WHAT: Tests patch-state end to end on fake installs: original, patched and verified, an outdated build with a failing run, modified, not found, an install without a restoration folder, a plain install without .orig or helper, a missing or foreign helper, a staged build written after the run, and a deploy backup that counts as a known build only when it is a whole .NET assembly.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/PatchActions.cs, launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Core/Connections/IlPatcherConnection.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class PatchActionsTests
{
    private static PatchStatus StatusOf(GameFolderFixture game)
    {
        ActionResult result = PatchActions.GetPatchState(game.Folder);
        Assert.True(result.Ok);
        return (PatchStatus)result.Data![PatchActions.PatchKey]!;
    }

    [Fact]
    public void TheOriginalDllIsOriginal()
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.OriginalBuild);
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild);

        Assert.Equal(PatchState.Original, StatusOf(game).State);
    }

    // Phase 5: an earlier proved build whose helper is not the one this launcher ships reads patched_outdated until Repair (PatchStateRules Superseded).
    [Fact]
    public void TheProvedStagedBuildWithAnEarlierHelperIsOutdated()
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.CurrentBuild);
        game.WriteDeployBackup("20261205_193835", GameFolderFixture.CurrentBuild);
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild);

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Contains("Repair puts the current patch in place", status.Reason);
        Assert.Null(status.VerifiedSha256);
        Assert.Null(status.ProofRun);
    }

    [Fact]
    public void TheProvedStagedBuildIsPatchedVerified()
    {
        using var game = new GameFolderFixture();
        byte[] shipped = File.ReadAllBytes(IlPatcherConnection.ShippedHelperPath);
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.CurrentBuild);
        game.WriteGameFile(GameFolderFixture.HelperPath, shipped);
        game.WriteDeployBackup("20261205_193835", GameFolderFixture.CurrentBuild);
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild, stagedHelper: shipped);

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.PatchedVerified, status.State);
        Assert.Equal(GameFolderFixture.RunName, status.ProofRun);
        Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.CurrentBuild), status.VerifiedSha256);
        Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.OriginalBuild), status.OriginalSha256);
        Assert.Equal(GameFolderFixture.Hash(shipped), status.HelperSha256);
        Assert.Equal(new PatchCounts(4, 3, 1, 0), status.Counts);
    }

    [Fact]
    public void AnEarlierBuildWithAFailingRunIsOutdated()
    {
        using var game = new GameFolderFixture();
        game.WriteDeployBackup("20261205_183713", GameFolderFixture.EarlierBuild);
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild, everyCheckPasses: false);

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Contains("did not pass every check", status.Reason);
        Assert.Null(status.ProofRun);
    }

    [Fact]
    public void TheBaselineBuildAloneIsKnown()
    {
        using var game = new GameFolderFixture();
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild);

        Assert.Equal(PatchState.PatchedOutdated, StatusOf(game).State);
    }

    [Fact]
    public void ADeployBackupIsAKnownBuildOnlyWhenItIsTheWholeAssembly()
    {
        using var game = new GameFolderFixture();
        byte[] deployed = GameFolderFixture.AssemblyBuild("Assembly-CSharp", "KnownDeploy");
        byte[] truncated = deployed[..(deployed.Length / 2)];
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild);
        game.WriteGameFile(GameFolderFixture.LivePath, deployed);
        game.WriteDeployBackup("20261205_183713", deployed);

        Assert.Equal(PatchState.PatchedOutdated, StatusOf(game).State);

        game.WriteGameFile(GameFolderFixture.LivePath, truncated);
        game.WriteDeployBackup("20261205_183713", truncated);

        Assert.Equal(PatchState.Modified, StatusOf(game).State);
    }

    [Fact]
    public void TheStagedBuildWhoseReportDiffersIsNotVerified()
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.CurrentBuild);
        game.WriteDeployBackup("20261205_193835", GameFolderFixture.CurrentBuild);
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild, reportInStaging: false);

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Contains("is not the output of the newest verify run", status.Reason);
    }

    [Fact]
    public void AnUnknownBuildIsModified()
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile(GameFolderFixture.LivePath, "edited by someone"u8.ToArray());
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild);

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.Modified, status.State);
        Assert.Equal("Assembly-CSharp.dll matches no known build.", status.Reason);
    }

    [Fact]
    public void NoLiveDllIsNotFound()
    {
        using var game = new GameFolderFixture();
        File.Delete(game.GamePath(GameFolderFixture.LivePath));

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.NotFound, status.State);
        Assert.Null(status.LiveSha256);
    }

    [Fact]
    public void WithoutARestorationFolderTheReasonPointsToVerify()
    {
        using var game = new GameFolderFixture(withRestoration: false);
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.CurrentBuild);

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.Modified, status.State);
        Assert.Contains(PatchStateRules.NoRestorationFolder, status.Reason);
        Assert.Contains("run Verify", status.Reason);
        Assert.Null(status.Counts);
    }

    // A plain Steam install: no .orig, no EEHOffline.dll, no restoration folder. Reported as original (not proved), never as modified.
    [Fact]
    public void APlainInstallIsOriginalNotModified()
    {
        using var game = new GameFolderFixture(withRestoration: false);
        File.Delete(game.GamePath("epic_Data/Managed/Assembly-CSharp.dll.orig"));
        File.Delete(game.GamePath("epic_Data/Managed/EEHOffline.dll"));

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.Original, status.State);
        Assert.Contains("not applied", status.Reason);
    }

    // The patched game needs EEHOffline.dll: without it, or with another one than the run built, the build is never verified.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMissingOrForeignHelperIsNotVerified(bool deleteHelper)
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.CurrentBuild);
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild, stagedHelper: deleteHelper ? null : "another helper"u8.ToArray());
        if (deleteHelper)
        {
            File.Delete(game.GamePath("epic_Data/Managed/EEHOffline.dll"));
        }

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Contains(deleteHelper ? "EEHOffline.dll, the helper the patched build needs, is missing" : "is not the helper the verify run built", status.Reason);
        Assert.Null(status.ProofRun);
    }

    // A staged build copied in long after the run (its time does not match the run's report) is not that run's output.
    [Fact]
    public void AStagedBuildWrittenAfterTheRunIsNotVerified()
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.CurrentBuild);
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild);
        File.SetLastWriteTimeUtc(Path.Combine(game.Restoration, "staging", "Assembly-CSharp.dll"), DateTime.UtcNow.AddHours(1));

        PatchStatus status = StatusOf(game);

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Contains("was not written together with the report", status.Reason);
    }

    [Fact]
    public void AMissingInstallIsInstallNotFound()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"eeh-missing-{Guid.NewGuid():N}");

        Assert.Equal(ErrorCode.InstallNotFound, PatchActions.GetPatchState(missing).Error!.Code);
    }
}
