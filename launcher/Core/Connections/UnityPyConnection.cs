// FILE: launcher/Core/Connections/UnityPyConnection.cs
// WHAT: The UnityPy bridge (BUILD_PROMPT 4.4, 8): finds a Python, runs launcher/Core/Bridge/extract_art.py as an outside process tied to the launcher by a kill-on-close job, passes its JSON progress lines on as they arrive and turns its one result line into an ActionResult. Stops only the process it started.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ArtSource.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ProcessJobConnection.cs, launcher/Core/Bridge/extract_art.py
// EDIT HERE: the interpreters tried, their flags, the script location and the time limit are the constants in SETUP.
//            Never add "-I": UnityPy is installed in the user site-packages, which -I hides; "-E -B" ignores PYTHON* variables and writes no .pyc.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using EEH.Core.Shapes;
using Microsoft.Win32.SafeHandles;

namespace EEH.Core.Connections;

public static class UnityPyConnection
{
    public const string SourceKey = "source";
    public const string FilesKey = "files";
    private const string BridgeFolderName = "Bridge";
    private const string ArtScriptName = "extract_art.py";
    private const string PythonProgram = "python";
    private const string PythonLauncherProgram = "py";
    private const string PythonLauncherVersion = "-3";
    private const int StoreAliasExitCode = 9009;              // the Windows "python" app alias when no Python is installed
    private const int ErrorTailLines = 12;
    private const string PythonMissingMessage = "Python was not found. Install Python 3 with UnityPy, Pillow and texture2ddecoder (pip), then try again.";
    private static readonly string[] InterpreterFlags = ["-E", "-B", "-X", "utf8"];
    public static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(300);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Runs the art bridge on gameData (epic_Data) into output (an empty folder). interpreter null: "python", then "py -3"; any other value is the only one tried.
    // Ok data: SourceKey -> ArtSource, FilesKey -> the file names written. Failures carry the bridge's own error code, or PYTHON_MISSING / ART_EXTRACTION_FAILED.
    public static ActionResult RunArtBridge(string gameData, string output, string? upscaled, IProgress<ProgressLine>? progress, string? interpreter = null)
    {
        string script = Path.Combine(AppContext.BaseDirectory, BridgeFolderName, ArtScriptName);
        if (!File.Exists(script))
        {
            DataFolderConnection.AppendLogLine($"UnityPyConnection.RunArtBridge: the art script {script} is missing");
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, $"The art script is missing: {script}.");
        }
        string[] scriptArguments = ["--game-data", gameData, "--output", output, .. upscaled is null ? [] : new[] { "--upscaled", upscaled }];
        (string Program, string[] Prefix)[] candidates = interpreter is null
            ? [(PythonProgram, []), (PythonLauncherProgram, [PythonLauncherVersion])]
            : [(interpreter, [])];
        foreach ((string program, string[] prefix) in candidates)
        {
            string[] arguments = [.. prefix, .. InterpreterFlags, script, .. scriptArguments];
            var run = Execute(program, arguments, progress);
            if (run is null || (run.Value.ExitCode == StoreAliasExitCode && run.Value.ResultLine is null))
            {
                continue;
            }
            ActionResult result = Interpret(run.Value.ResultLine, run.Value.ExitCode, run.Value.TimedOut, run.Value.ErrorTail);
            LogRun(program, output, run.Value.ExitCode, run.Value.Seconds, result, run.Value.ErrorTail);
            return result;
        }
        DataFolderConnection.AppendLogLine($"UnityPyConnection.RunArtBridge: no Python could be started ({string.Join(", ", candidates.Select(candidate => candidate.Program))})");
        return ActionResult.Failure(ErrorCode.PythonMissing, PythonMissingMessage);
    }

    // Starts one interpreter and reads it to the end; null when the program cannot be started at all.
    private static (int ExitCode, string? ResultLine, bool TimedOut, IReadOnlyList<string> ErrorTail, double Seconds)? Execute(
        string program, IReadOnlyList<string> arguments, IProgress<ProgressLine>? progress)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        try
        {
            using Process process = Process.Start(start)!;
            using SafeFileHandle? job = ProcessJobConnection.TieToLauncher(process);
            return Follow(process, progress);
        }
        catch (Win32Exception problem)
        {
            DataFolderConnection.AppendLogLine($"UnityPyConnection.RunArtBridge: {program} could not be started: {problem.Message}");
            return null;
        }
    }

    // Reads stdout line by line on this thread (so progress reaches the caller before the result) while stderr is collected in the background;
    // after RunLimit the process this connection started, and only it, is killed with its children.
    private static (int ExitCode, string? ResultLine, bool TimedOut, IReadOnlyList<string> ErrorTail, double Seconds) Follow(Process process, IProgress<ProgressLine>? progress)
    {
        var errors = new Queue<string>();
        process.ErrorDataReceived += (_, line) => KeepTail(errors, line.Data);
        process.BeginErrorReadLine();
        var clock = Stopwatch.StartNew();
        bool timedOut = false;
        using (new Timer(_ => { timedOut = true; Stop(process); }, null, RunLimit, Timeout.InfiniteTimeSpan))
        {
            string? resultLine = ReadLines(process.StandardOutput, progress);
            process.WaitForExit();
            lock (errors)
            {
                return (process.ExitCode, resultLine, timedOut, errors.ToList(), clock.Elapsed.TotalSeconds);
            }
        }
    }

    private static void KeepTail(Queue<string> errors, string? line)
    {
        if (line is null)
        {
            return;
        }
        lock (errors)
        {
            errors.Enqueue(line);
            while (errors.Count > ErrorTailLines)
            {
                errors.Dequeue();
            }
        }
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception problem) when (problem is InvalidOperationException or Win32Exception)
        {
            DataFolderConnection.AppendLogLine($"UnityPyConnection.RunArtBridge: could not stop the art script: {problem.Message}");
        }
    }

    // Progress lines are reported at once; the last result line is returned. Lines that are not JSON objects (a library printing) are skipped.
    private static string? ReadLines(StreamReader output, IProgress<ProgressLine>? progress)
    {
        string? resultLine = null;
        for (string? line = output.ReadLine(); line is not null; line = output.ReadLine())
        {
            JsonElement? parsed = ParseObject(line);
            string? type = parsed is JsonElement element && element.TryGetProperty("type", out JsonElement kind) ? kind.GetString() : null;
            if (type == "progress" && ProgressOf(parsed!.Value) is ProgressLine report)
            {
                progress?.Report(report);
            }
            else if (type == "result")
            {
                resultLine = line;
            }
        }
        return resultLine;
    }

    private static JsonElement? ParseObject(string line)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ProgressLine? ProgressOf(JsonElement line)
    {
        if (line.TryGetProperty("step", out JsonElement step) && step.ValueKind == JsonValueKind.String
            && line.TryGetProperty("done", out JsonElement done) && done.TryGetInt32(out int doneCount)
            && line.TryGetProperty("total", out JsonElement total) && total.TryGetInt32(out int totalCount))
        {
            return new ProgressLine(step.GetString()!, doneCount, totalCount);
        }
        return null;
    }

    // The bridge's result line as an ActionResult with typed data; an unreadable line or an unknown error code is ART_EXTRACTION_FAILED.
    private static ActionResult Interpret(string? resultLine, int exitCode, bool timedOut, IReadOnlyList<string> errorTail)
    {
        if (timedOut)
        {
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, $"The art script took longer than {RunLimit.TotalSeconds:0} seconds and was stopped.");
        }
        if (resultLine is null)
        {
            string last = errorTail.Count > 0 ? $": {errorTail[^1]}" : ".";
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, $"The art script ended (exit code {exitCode}) without a result{last}");
        }
        try
        {
            using JsonDocument document = JsonDocument.Parse(resultLine);
            JsonElement root = document.RootElement;
            return root.GetProperty("ok").GetBoolean() ? Succeeded(root.GetProperty("data")) : Failed(root.GetProperty("error"));
        }
        catch (Exception problem) when (problem is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, $"The art script printed a result the launcher cannot read: {problem.Message}");
        }
    }

    private static ActionResult Succeeded(JsonElement data)
    {
        ArtSource source = data.GetProperty(SourceKey).Deserialize<ArtSource>();
        List<string> files = data.GetProperty(FilesKey).EnumerateArray().Select(file => file.GetString()!).ToList();
        return ActionResult.Success(new Dictionary<string, object?> { [SourceKey] = source, [FilesKey] = files });
    }

    private static ActionResult Failed(JsonElement error)
    {
        ErrorCode code = error.GetProperty("code").Deserialize<ErrorCode>();
        return ActionResult.Failure(code, error.GetProperty("message").GetString() ?? "The art script failed.");
    }

    private static void LogRun(string program, string output, int exitCode, double seconds, ActionResult result, IReadOnlyList<string> errorTail)
    {
        string outcome = result.Ok ? "ok" : $"{result.Error!.Code}: {result.Error.Message}";
        string tail = result.Ok || errorTail.Count == 0 ? string.Empty : $"; stderr: {string.Join(" | ", errorTail)}";
        DataFolderConnection.AppendLogLine($"UnityPyConnection.RunArtBridge: {program} {ArtScriptName} into {output} exited {exitCode} after {seconds:0.0} s: {outcome}{tail}");
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ToolsActions.cs)
}
