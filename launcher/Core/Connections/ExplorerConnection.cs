// FILE: launcher/Core/Connections/ExplorerConnection.cs
// WHAT: The Windows shell: shows a file in its folder (or a folder) in Explorer, opens Steam's own "Verify integrity" address for this game, and (Phase 9a, Tools "Set up") opens Google's Android platform-tools page in the default browser, and (2026-12-13) the launcher's own GitHub release page. Starts the shell and lets go: it never waits for, holds or closes what it started.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/SteamConnection.cs, launcher/Core/Connections/LauncherUpdateSourceConnection.cs
// EDIT HERE: the only addresses it opens are constants (steam://validate, the platform-tools page and LauncherUpdateSourceConnection.ReleasePage); it takes no address from outside, and it never downloads anything.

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
    private const string PlatformToolsAddress = "https://developer.android.com/tools/releases/platform-tools";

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

    // Hands Google's platform-tools page to the shell, which opens the default browser; the user downloads adb there if they choose to (BUILD_PROMPT 5.6).
    public static bool OpenSdkPage(string id)
    {
        string? address = id switch
        {
            "unity-editor" => "https://unity.com/releases/editor/archive",
            "java" => "https://adoptium.net/",
            "android-sdk" => "https://developer.android.com/studio",
            "android-platform-tools" => PlatformToolsAddress,
            "apktool" => "https://apktool.org/docs/install",
            _ => null,
        };
        return address is not null && Start(new ProcessStartInfo(address) { UseShellExecute = true }, $"open {address}");
    }

    // 2026-12-13: hands the launcher's GitHub release page to the shell (always GitHub's, never the test override): the user downloads a new release
    // there when the launcher cannot update itself in place.
    public static bool OpenLauncherReleasePage()
    {
        return Start(new ProcessStartInfo(LauncherUpdateSourceConnection.ReleasePage) { UseShellExecute = true }, $"open {LauncherUpdateSourceConnection.ReleasePage}");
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
    // (none: called by launcher/Core/Actions/LogsActions.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/ToolsActions.cs and launcher/Core/Actions/LauncherUpdateActions.cs)
}
