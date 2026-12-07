// FILE: launcher/Tests/TestSaveLocation.cs
// WHAT: Points the save overrides (EEH_SAVE_KEY, EEH_SAVE_FOLDER) at a scratch registry key under HKCU\Software\EEHRestorationTest\ and a scratch folder before any test runs, so no test can reach the real save, and hands out one more scratch key and folder per test (Unique).
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/SaveLocation.cs
// EDIT HERE: the variable names must match the save location connection of Phase 3 (launcher/ARCHITECTURE.md, Phase 3 scratch save). The scratch root
//            folder is EEH_TEST_SCRATCH when set (builders point it at their session's scratch folder), else the temporary folder.

using System.Runtime.CompilerServices;
using EEH.Core.Shapes;

namespace EEH.Tests;

public static class TestSaveLocation
{
    public const string KeyVariable = "EEH_SAVE_KEY";
    public const string FolderVariable = "EEH_SAVE_FOLDER";
    public const string ScratchVariable = "EEH_TEST_SCRATCH";
    public const string ScratchRoot = @"HKCU\Software\EEHRestorationTest";
    public const string RealKey = @"HKCU\Software\Zadzen Games\Elements: Epic Heroes";

    // The key name keeps the real one's colon and space, so every scratch run also proves those survive reg.exe.
    private const string LeafName = "Elements: Epic Heroes";

    // The tree this test run owns: HKCU\Software\EEHRestorationTest\tests-<process id>; RealSaveWatch deletes it when the run ends.
    public static string RunKey { get; } = $@"{ScratchRoot}\tests-{Environment.ProcessId}";

    public static string RunFolder { get; } = Path.Combine(
        Environment.GetEnvironmentVariable(ScratchVariable) is { Length: > 0 } root ? root : Path.GetTempPath(), $"eeh-tests-save-{Environment.ProcessId}");

    // The location the overrides name for the whole run.
    public static SaveLocation Default { get; } = new($@"{RunKey}\default\{LeafName}", Path.Combine(RunFolder, "default", "LocalLow"), true, true);

    // Runs once when the test assembly loads, before any save connection reads the variables.
    [ModuleInitializer]
    public static void PointAtScratch()
    {
        Directory.CreateDirectory(Default.PersistentFolder);
        Environment.SetEnvironmentVariable(KeyVariable, Default.Key);
        Environment.SetEnvironmentVariable(FolderVariable, Default.PersistentFolder);
    }

    // A fresh scratch key and folder for one test (a test-name word, then a counter), for actions that take a SaveLocation seam; nothing is created.
    public static SaveLocation Unique(string name)
    {
        string leaf = $"{name}-{Interlocked.Increment(ref counter)}";
        return new SaveLocation($@"{RunKey}\{leaf}\{LeafName}", Path.Combine(RunFolder, leaf, "LocalLow"), true, true);
    }

    private static int counter;
}
