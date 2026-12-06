// FILE: launcher/Tests/Connections/IlPatcherConnectionTests.cs
// WHAT: Tests the IlPatcher connection with the patcher the build ships (Patcher\IlPatcher.exe in the test output): its identity is the SHA-256 of IlPatcher.dll; a run on a file that is not an assembly ends with a non-zero exit code, its log kept and a stale output DLL removed first; a missing program is reported as not started. Every file stays in a temporary folder.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/IlPatcherConnection.cs, launcher/Core/Rules/PatchOperationRules.cs, launcher/Core/Shapes/PatcherRun.cs, launcher/Tests/Actions/GameFolderFixture.cs

using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class IlPatcherConnectionTests
{
    [Fact]
    public void TheShippedToolsArePresentAndThePatcherIsKnownByItsLibrary()
    {
        string library = Path.Combine(Path.GetDirectoryName(IlPatcherConnection.ShippedPatcherPath)!, "IlPatcher.dll");

        Assert.True(IlPatcherConnection.ToolsPresent(IlPatcherConnection.ShippedPatcherPath, IlPatcherConnection.ShippedHelperPath));
        Assert.Equal(GameFolderFixture.Hash(File.ReadAllBytes(library)), IlPatcherConnection.PatcherIdentity(IlPatcherConnection.ShippedPatcherPath));
    }

    [Fact]
    public void ARunOnANonAssemblyFailsKeepsItsLogAndRemovesAStaleOutput()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"eeh-patcher-{Guid.NewGuid():N}");
        string output = Path.Combine(folder, "out");
        Directory.CreateDirectory(output);
        string original = Path.Combine(folder, "Assembly-CSharp.dll.orig");
        File.WriteAllText(original, "not an assembly");
        File.WriteAllText(IlPatcherConnection.OutputAssemblyPath(output), "stale output from an earlier run");
        try
        {
            PatcherRun run = IlPatcherConnection.Run(IlPatcherConnection.ShippedPatcherPath, original, output);

            Assert.True(run.Started);
            Assert.NotEqual(0, run.ExitCode);
            Assert.Null(run.OutputSha256);
            Assert.False(run.IlValid);
            Assert.NotEmpty(run.Output);
            Assert.True(File.Exists(Path.Combine(output, IlPatcherConnection.LogName)));
            Assert.Equal(IlPatcherConnection.PatcherIdentity(IlPatcherConnection.ShippedPatcherPath), run.PatcherSha256);
            Assert.NotNull(PatchOperationRules.RunProblem(run, GameFolderFixture.Hash(File.ReadAllBytes(original))));
            Assert.Equal("not an assembly", File.ReadAllText(original));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void AMissingProgramIsNotStarted()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"eeh-patcher-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            PatcherRun run = IlPatcherConnection.Run(Path.Combine(folder, "NoSuchPatcher.exe"), Path.Combine(folder, "x.orig"), folder);

            Assert.False(run.Started);
            Assert.Null(run.ExitCode);
            Assert.Contains("could not be started", run.Problem);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
