// FILE: launcher/Tests/Smoke/PatchLifecycleSmokeTests.cs
// WHAT: The Phase 2 smoke with the real shipped patcher on a disposable copy of the game named by EEH_GAME_COPY (never the real install: a folder holding restoration\ is refused): verify proves the copy's patched DLL, then remove-patch, repair and two rollbacks run in a cycle that ends with the copy's two patch files as they started. Skipped when the variable is not set.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/BackupActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/RollbackArguments.cs, launcher/Core/Shapes/VerifyArguments.cs, launcher/Core/Shapes/VerifyResult.cs, launcher/Tests/Actions/PatchLifecycleCollection.cs
// EDIT HERE: run it with  $env:EEH_GAME_COPY='<a copy of the game folder>'; dotnet test "launcher/Launcher.slnx" --filter "FullyQualifiedName~PatchLifecycleSmokeTests"  (about 40 s: three real patcher runs).

using System.Security.Cryptography;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(PatchLifecycleCollection.Name)]
public class PatchLifecycleSmokeTests
{
    private const string Variable = "EEH_GAME_COPY";
    private static readonly string[] PatchFiles = ["epic_Data/Managed/Assembly-CSharp.dll", "epic_Data/Managed/EEHOffline.dll", "epic_Data/Managed/Assembly-CSharp.dll.orig"];

    private static string GameCopy()
    {
        string? folder = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipUnless(folder is not null, $"Set {Variable} to a disposable copy of the game folder to run the Phase 2 smoke (it writes the copy's patch files).");
        Assert.False(Directory.Exists(Path.Combine(folder!, "restoration")), $"{folder} holds restoration\\: that is the development install, not a disposable copy.");
        return folder!;
    }

    private static string?[] Hashes(string folder) => PatchFiles
        .Select(path => Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar)))
        .Select(path => File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : null)
        .ToArray();

    private static T DataOf<T>(ActionResult result, string key)
    {
        Assert.True(result.Ok, result.Error?.Message);
        return (T)result.Data![key]!;
    }

    [Fact]
    public void TheRealPatcherVerifiesTheCopyAndTheCycleEndsWhereItStarted()
    {
        string copy = GameCopy();
        string?[] start = Hashes(copy);
        Func<string, bool> notRunning = _ => false;

        VerifyResult verdict = DataOf<VerifyResult>(PatchActions.Verify(new VerifyArguments(copy), null), PatchActions.VerifyKey);
        Assert.True(verdict.PatchedMatchesLive && verdict.HelperMatchesLive && verdict.IlValid, $"fresh {verdict.FreshSha256}, live {verdict.LiveSha256}");
        Assert.Equal(0, verdict.Counts!.Failed);
        Assert.Equal(PatchState.PatchedVerified, DataOf<PatchStatus>(PatchActions.GetPatchState(copy), PatchActions.PatchKey).State);

        PatchOperationResult removed = DataOf<PatchOperationResult>(PatchActions.RemovePatch(copy, null, notRunning), PatchActions.OperationKey);
        Assert.Equal(PatchState.Original, DataOf<PatchStatus>(PatchActions.GetPatchState(copy), PatchActions.PatchKey).State);

        PatchOperationResult repaired = DataOf<PatchOperationResult>(PatchActions.Repair(new RepairArguments(copy), null, notRunning), PatchActions.OperationKey);
        Assert.True(repaired.Changed);
        Assert.Equal(start, Hashes(copy));
        Assert.Equal(PatchState.PatchedVerified, DataOf<PatchStatus>(PatchActions.GetPatchState(copy), PatchActions.PatchKey).State);

        DataOf<PatchOperationResult>(BackupActions.Rollback(new RollbackArguments(copy, repaired.Backup!.Id), null, notRunning), PatchActions.OperationKey);
        Assert.Equal(PatchState.Original, DataOf<PatchStatus>(PatchActions.GetPatchState(copy), PatchActions.PatchKey).State);

        DataOf<PatchOperationResult>(BackupActions.Rollback(new RollbackArguments(copy, removed.Backup!.Id), null, notRunning), PatchActions.OperationKey);
        Assert.Equal(start, Hashes(copy));
        Assert.Equal(PatchState.PatchedVerified, DataOf<PatchStatus>(PatchActions.GetPatchState(copy), PatchActions.PatchKey).State);
    }
}
