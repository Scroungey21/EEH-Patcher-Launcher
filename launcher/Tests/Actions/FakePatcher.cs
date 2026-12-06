// FILE: launcher/Tests/Actions/FakePatcher.cs
// WHAT: Stand-ins for the IlPatcher run that verify and repair take as a test seam: a clean run that writes a "fresh patch" made from the .orig's bytes into the output folder (and never touches the .orig), a run with a failed patch, a run whose reported hash is not the file it wrote, and a run that never started. Their patcher identity is the shipped patcher's, so a clean run's record proves patched_verified.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/IlPatcherConnection.cs, launcher/Core/Shapes/PatchOutcome.cs, launcher/Core/Shapes/PatcherRun.cs, launcher/Tests/Actions/GameFolderFixture.cs

using System.Security.Cryptography;
using System.Text;
using EEH.Core.Connections;
using EEH.Core.Shapes;

namespace EEH.Tests;

public static class FakePatcher
{
    public const string ValidatedLog = "[validate] all branch/switch/handler targets present, no short-branch overflow.\nDone.\n[report] 2 applied, 1 no-op, 0 failed\n";

    public static string ShippedIdentity => IlPatcherConnection.PatcherIdentity(IlPatcherConnection.ShippedPatcherPath)!;

    public static string ShippedHelperHash => GameFolderFixture.Hash(File.ReadAllBytes(IlPatcherConnection.ShippedHelperPath));

    // The bytes a clean fake run writes for this original.
    public static byte[] FreshOf(byte[] original) => [.. Encoding.UTF8.GetBytes("fresh patch of "), .. SHA256.HashData(original)];

    // A fake install whose .orig is unique to this test (so its verify records and hashes never meet another test's).
    public static (GameFolderFixture Game, byte[] Original) NewGame(bool withRestoration = false)
    {
        var game = new GameFolderFixture(withRestoration);
        byte[] original = Encoding.UTF8.GetBytes($"original Assembly-CSharp {Guid.NewGuid():N}");
        game.WriteGameFile(GameFolderFixture.OriginalPath, original);
        return (game, original);
    }

    public static PatcherRun Clean(string patcher, string originalPath, string outputFolder)
    {
        byte[] fresh = FreshOf(File.ReadAllBytes(originalPath));
        File.WriteAllBytes(IlPatcherConnection.OutputAssemblyPath(outputFolder), fresh);
        return RunOf(originalPath, [new("Patch_A", "applied", null), new("Patch_B", "applied", null), new("Patch_C", "no-op", null)], 0, GameFolderFixture.Hash(fresh));
    }

    // Like IlPatcher after a failed patch: an exception exit, the report written, no DLL.
    public static PatcherRun Failing(string patcher, string originalPath, string outputFolder)
    {
        return RunOf(originalPath, [new("Patch_A", "applied", null), new("Patch_B", "failed", "method not found")], -532462766, null) with { IlValid = false };
    }

    // Writes the fresh patch but reports another hash, so the check after writing fails.
    public static PatcherRun Lying(string patcher, string originalPath, string outputFolder)
    {
        return Clean(patcher, originalPath, outputFolder) with { OutputSha256 = new string('A', 64) };
    }

    public static PatcherRun NotStarted(string patcher, string originalPath, string outputFolder)
    {
        return new PatcherRun(false, null, string.Empty, null, null, null, false, null, "IlPatcher could not be started (test).");
    }

    private static PatcherRun RunOf(string originalPath, PatchOutcome[] patches, int exitCode, string? outputSha256)
    {
        string source = GameFolderFixture.Hash(File.ReadAllBytes(originalPath));
        return new PatcherRun(true, exitCode, ValidatedLog, patches, source, outputSha256, true, ShippedIdentity, null);
    }
}
