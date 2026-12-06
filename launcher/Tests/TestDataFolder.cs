// FILE: launcher/Tests/TestDataFolder.cs
// WHAT: Points the launcher data folder (EEH_DATA_FOLDER) at a temporary folder this test run owns, before any test runs, so no test writes launcher.log, settings.json or art into the real %LOCALAPPDATA%\EEHRestoration.
// ROLE: Tests
// TALKS TO: nothing
// EDIT HERE: the variable name must match OverrideVariable in launcher/Core/Connections/DataFolderConnection.cs.

using System.Runtime.CompilerServices;

namespace EEH.Tests;

public static class TestDataFolder
{
    public const string Variable = "EEH_DATA_FOLDER";

    public static string Folder { get; } = Path.Combine(Path.GetTempPath(), $"eeh-tests-data-{Environment.ProcessId}");

    // Runs once when the test assembly loads, before DataFolderConnection reads the variable; the folder is deleted when the run ends.
    [ModuleInitializer]
    public static void PointAtTemporaryFolder()
    {
        Directory.CreateDirectory(Folder);
        Environment.SetEnvironmentVariable(Variable, Folder);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RemoveFolder();
    }

    private static void RemoveFolder()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
