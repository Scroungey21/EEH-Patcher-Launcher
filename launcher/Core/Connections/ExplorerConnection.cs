// FILE: launcher/Core/Connections/ExplorerConnection.cs
// WHAT: The Windows shell: shows a file in its folder (or a folder) in Explorer, and opens Steam's own "Verify integrity" address for this game. Starts the shell and lets go: it never waits for, holds or closes what it started.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/SteamConnection.cs
// EDIT HERE: the only address it opens is the steam://validate one in SETUP; anything else is refused.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace EEH.Core.Connections;

public static class ExplorerConnection
{
    private const string ExplorerProgram = "explorer.exe";
    private const string SelectSwitch = "/select,";
    private static readonly string SteamVerifyAddress = "steam://validate/" + SteamConnection.AppId;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // A file: Explorer opens its folder with the file selected. A folder: Explorer opens it. False when neither exists or the shell cannot start.
    public static bool ShowInFolder(string path)
    {
        if (File.Exists(path))
        {
            return Start(new ProcessStartInfo(ExplorerProgram, $"{SelectSwitch}\"{path}\""), $"show {path} in its folder");
        }
        if (Directory.Exists(path))
        {
            return Start(new ProcessStartInfo(path) { UseShellExecute = true }, $"open {path}");
        }
        DataFolderConnection.AppendLogLine($"ExplorerConnection.ShowInFolder: {path} does not exist");
        return false;
    }

    // Hands steam://validate/410490 to the shell, which gives it to Steam: Steam then checks the game against its depot. Used only for installs found in a Steam library.
    public static bool OpenSteamVerify()
    {
        return Start(new ProcessStartInfo(SteamVerifyAddress) { UseShellExecute = true }, $"open {SteamVerifyAddress}");
    }

    private static bool Start(ProcessStartInfo start, string description)
    {
        try
        {
            using Process? started = Process.Start(start);
            DataFolderConnection.AppendLogLine($"ExplorerConnection: asked the shell to {description}");
            return true;
        }
        catch (Exception problem) when (problem is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            DataFolderConnection.AppendLogLine($"ExplorerConnection: could not {description}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LogsActions.cs and launcher/Core/Actions/InstallActions.cs)
}
