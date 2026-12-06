// FILE: launcher/Core/Actions/LogsActions.cs
// WHAT: The Logs action group (BUILD_PROMPT 5.8), app only: reads the end of one of the three logs (Game, Launcher, Patcher) as classified lines, filters lines with their match ranges for the highlight, and shows a log in its folder in Explorer.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LogContent.cs, launcher/Core/Shapes/LogLine.cs, launcher/Core/Shapes/LogSource.cs, launcher/Core/Rules/LogRules.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ExplorerConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameFolderConnection.cs
// EDIT HERE: where each source lives is LogPath; how much is read and kept is LogRules.MaximumBytes and MaximumLines. No CLI command: BUILD_PROMPT 7.1 lists none for logs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class LogsActions
{
    public const string LogKey = "log";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Data {"log": LogContent}. A log that does not exist yet (no install known, no verify run, a fresh data folder) is not an error: Exists is false.
    // Only the last LogRules.MaximumBytes of the file are read, so a log of any size costs the same; Truncated says that earlier lines were left out.
    // Synchronous: the Logs screen runs it inside Task.Run.
    public static ActionResult ReadLog(LogSource source, string? installFolder)
    {
        string? path = LogPath(source, installFolder);
        var end = path is null ? null : FileSystemConnection.ReadEnd(path, LogRules.MaximumBytes);
        if (end is not (byte[] head, byte[] tail, bool whole))
        {
            DataFolderConnection.AppendLogLine($"LogsActions.ReadLog: no {source} log ({path ?? "no file known"})");
            return Content(new LogContent(source, path, false, false, []));
        }
        (IReadOnlyList<LogLine> lines, bool cut) = LogRules.Lines(LogRules.Decode(head, tail, whole), LogRules.MaximumLines);
        bool truncated = cut || !whole;
        DataFolderConnection.AppendLogLine($"LogsActions.ReadLog: {lines.Count} lines of {path}{(truncated ? " (the last ones only)" : string.Empty)}");
        return Content(new LogContent(source, path, true, truncated, lines));
    }

    // The lines containing the filter (every line for an empty one), each with its match ranges; the screen paints the ranges. Pure: no outside call.
    public static IReadOnlyList<(LogLine Line, IReadOnlyList<(int Start, int Length)> Matches)> FilterLines(IReadOnlyList<LogLine> lines, string filter)
    {
        return LogRules.Filter(lines, filter);
    }

    // Shows the log file selected in Explorer. NOT_FOUND when the source has no file yet.
    public static ActionResult OpenLogFolder(LogSource source, string? installFolder)
    {
        string? path = LogPath(source, installFolder);
        if (path is null || !ExplorerConnection.ShowInFolder(path))
        {
            return ActionResult.Failure(ErrorCode.NotFound, $"There is no {Name(source)} log to show yet.");
        }
        return ActionResult.Success(new Dictionary<string, object?> { [LogKey] = path });
    }

    // Game: <install>\epic_Data\output_log.txt. Launcher: the data folder's launcher.log. Patcher: the launcher's own patch\patcher.log once verify or repair has run, else patcher.log of the newest restoration verify run.
    private static string? LogPath(LogSource source, string? installFolder)
    {
        return source switch
        {
            LogSource.Game => installFolder is null ? null : GameFolderConnection.OutputLogPath(installFolder),
            LogSource.Launcher => DataFolderConnection.LogFile,
            LogSource.Patcher => PatchActions.PatcherLogPath(installFolder),
            _ => null,
        };
    }

    private static string Name(LogSource source) => source switch
    {
        LogSource.Game => "game",
        LogSource.Launcher => "launcher",
        _ => "patcher",
    };

    private static ActionResult Content(LogContent content)
    {
        return ActionResult.Success(new Dictionary<string, object?> { [LogKey] = content });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the Logs screen, launcher/App/Screens/LogsScreen.axaml.cs)
}
