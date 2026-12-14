// FILE: launcher/Core/Connections/IlPatcherConnection.cs
// WHAT: The repository's IlPatcher (BUILD_PROMPT 3, 5.2): where the shipped patcher, helper and switch catalogue are (Patcher\, Patcher\Helper\ and Patcher\flags.json next to the program), which patcher build a program is (the SHA-256 of its IlPatcher.dll), and one patcher run out of process (since 2026-12-13, in a self-contained release, inside eeh-core's patcher-host, which runs IlPatcher.dll on the release's own runtime) (Assembly-CSharp.dll.orig into an output folder, checked against the helper it will run with) with its report, output hash, IL check and patcher.log. Stops only the process it started.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/PatcherRun.cs, launcher/Core/Shapes/PatchOutcome.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ProcessJobConnection.cs
// EDIT HERE: the folder and file names, the validation line and the time limit are the constants in SETUP. IlPatcher runs out of process because its
//            Program keeps static state and calls Environment.Exit (launcher/DECISIONS.md); it must read the .orig where it sits (its resolver uses that folder).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using EEH.Core.Shapes;
using Microsoft.Win32.SafeHandles;

namespace EEH.Core.Connections;

public static class IlPatcherConnection
{
    public const string OutputAssemblyName = "Assembly-CSharp.dll";
    public const string ReportName = "patch_report.json";
    public const string LogName = "patcher.log";
    private const string PatcherFolderName = "Patcher";
    private const string HelperFolderName = "Helper";
    private const string PatcherProgramName = "IlPatcher.exe";
    private const string PatcherLibraryName = "IlPatcher.dll";
    private const string HelperName = "EEHOffline.dll";
    private const string CatalogueName = "flags.json";
    private const string ValidationMarker = "[validate] all branch/switch/handler targets present";
    // 2026-12-13, the self-contained release: IlPatcher.exe is a framework-dependent .NET host and finds no runtime on a PC without .NET, so where the
    // program's own folder holds the runtime (hostfxr.dll next to it) the shipped patcher runs inside "eeh-core patcher-host <IlPatcher.dll> ...",
    // which uses that runtime; IlPatcher.dll itself (and so the patcher's identity) is unchanged.
    public const string HostCommand = "patcher-host";
    private const string AppLocalRuntimeName = "hostfxr.dll";
    private const string HostProgramName = "eeh-core.exe";
    private static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(300);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string ShippedPatcherPath => Path.Combine(AppContext.BaseDirectory, PatcherFolderName, PatcherProgramName);

    public static string ShippedHelperPath => Path.Combine(AppContext.BaseDirectory, PatcherFolderName, HelperFolderName, HelperName);

    public static string ShippedAndroidHelperPath => Path.Combine(AppContext.BaseDirectory, PatcherFolderName, "Android", HelperName);

    public static (int? ExitCode, string Text, string? Problem) RunAndroid(string original, string unsignedApk, string? expansion = null) =>
        Execute(ShippedPatcherPath, expansion is null
            ? ["--android", original, ShippedAndroidHelperPath, unsignedApk]
            : ["--android", original, ShippedAndroidHelperPath, unsignedApk, expansion]);

    // Phase 5: the switch catalogue the build wrote next to the shipped patcher (Patcher\flags.json); its text, or null when missing or unreadable.
    public static string ShippedCataloguePath => Path.Combine(AppContext.BaseDirectory, PatcherFolderName, CatalogueName);

    public static string? ReadCatalogueText() => FileSystemConnection.ReadSharedText(ShippedCataloguePath);

    // The Assembly-CSharp.dll a run writes into its output folder.
    public static string OutputAssemblyPath(string outputFolder) => Path.Combine(outputFolder, OutputAssemblyName);

    // Which patcher build this is: the SHA-256 of the IlPatcher.dll next to the program (IlPatcher.exe is only the .NET host), else of the program; null when missing.
    public static string? PatcherIdentity(string patcherProgram)
    {
        string? folder = Path.GetDirectoryName(Path.GetFullPath(patcherProgram));
        string library = folder is null ? patcherProgram : Path.Combine(folder, PatcherLibraryName);
        return FileSystemConnection.Sha256OfFile(File.Exists(library) ? library : patcherProgram);
    }

    // True when both the patcher program and the helper are files.
    public static bool ToolsPresent(string patcherProgram, string helper)
    {
        return File.Exists(patcherProgram) && File.Exists(helper);
    }

    // Creates the output folder when needed; false when it cannot be made or is a file.
    public static bool PrepareOutputFolder(string outputFolder)
    {
        try
        {
            Directory.CreateDirectory(outputFolder);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"IlPatcherConnection.PrepareOutputFolder: could not create {outputFolder}: {problem.Message}");
            return false;
        }
    }

    // Runs "<patcher> <original> <output>\Assembly-CSharp.dll --report <output>\patch_report.json [--helper <helper>]" and reads what it left. The three
    // output files are deleted first, so a stale file never passes as fresh; nothing is written next to the original. With a helper (Phase 5) the patcher
    // proves every EEHOffline member the patched IL calls exists in that helper and its switch catalogue matches, before it writes (a patcher from before
    // Phase 5 does not know --helper and exits with its usage line). After RunLimit only this process (and its children) is stopped.
    public static PatcherRun Run(string patcherProgram, string originalPath, string outputFolder, string? helper = null)
    {
        string output = OutputAssemblyPath(outputFolder);
        string report = Path.Combine(outputFolder, ReportName);
        string? stale = DeleteOutputs(output, report, Path.Combine(outputFolder, LogName));
        if (stale is not null)
        {
            return NotStarted($"The old patcher output could not be removed: {stale}");
        }
        var clock = Stopwatch.StartNew();
        string[] arguments = helper is null ? [originalPath, output, "--report", report] : [originalPath, output, "--report", report, "--helper", helper];
        (int? exitCode, string text, string? problem) = Execute(patcherProgram, arguments);
        WriteLog(Path.Combine(outputFolder, LogName), text);
        (IReadOnlyList<PatchOutcome>? patches, string? source) = ReadReport(report);
        var run = new PatcherRun(
            exitCode is not null, exitCode, text, patches, source, FileSystemConnection.Sha256OfFile(output),
            text.Contains(ValidationMarker, StringComparison.Ordinal), PatcherIdentity(patcherProgram), problem);
        DataFolderConnection.AppendLogLine(
            $"IlPatcherConnection.Run: {patcherProgram} on {originalPath} into {outputFolder}: exit {exitCode?.ToString() ?? "none"} after {clock.Elapsed.TotalSeconds:0.0} s, " +
            $"{patches?.Count.ToString() ?? "no"} patches, output {run.OutputSha256?[..16] ?? "none"}, IL check {(run.IlValid ? "passed" : "not seen")}{(problem is null ? string.Empty : $": {problem}")}");
        return run;
    }

    private static PatcherRun NotStarted(string problem)
    {
        DataFolderConnection.AppendLogLine($"IlPatcherConnection.Run: {problem}");
        return new PatcherRun(false, null, string.Empty, null, null, null, false, null, problem);
    }

    private static string? DeleteOutputs(params string[] paths)
    {
        try
        {
            foreach (string path in paths)
            {
                File.Delete(path);
            }
            return null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return problem.Message;
        }
    }

    // Starts the patcher with an argument list (no shell), ties it to this process, collects stdout and stderr in the order they arrive. Exit code null
    // when it could not be started; a run past RunLimit is stopped and reported.
    private static (int? ExitCode, string Text, string? Problem) Execute(string program, IReadOnlyList<string> arguments)
    {
        (string started, IReadOnlyList<string> passed) = HostedOrDirect(program, arguments);
        var start = new ProcessStartInfo(started)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(program)) ?? AppContext.BaseDirectory,
        };
        foreach (string argument in passed)
        {
            start.ArgumentList.Add(argument);
        }
        try
        {
            using Process process = Process.Start(start)!;
            using SafeFileHandle? job = ProcessJobConnection.TieToLauncher(process);
            return Follow(process);
        }
        catch (Win32Exception problem)
        {
            return (null, string.Empty, $"IlPatcher could not be started ({program}): {problem.Message}");
        }
    }

    // The shipped patcher in a self-contained program folder runs through eeh-core's patcher-host (same arguments after the IlPatcher.dll path); any
    // other patcher (a test's, or one beside a framework-dependent build) runs as it is.
    private static (string Program, IReadOnlyList<string> Arguments) HostedOrDirect(string program, IReadOnlyList<string> arguments)
    {
        string host = Path.Combine(AppContext.BaseDirectory, HostProgramName);
        bool shipped = string.Equals(Path.GetFullPath(program), Path.GetFullPath(ShippedPatcherPath), StringComparison.OrdinalIgnoreCase);
        bool appLocal = File.Exists(Path.Combine(AppContext.BaseDirectory, AppLocalRuntimeName)) && File.Exists(host);
        string library = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(program))!, PatcherLibraryName);
        if (!shipped || !appLocal)
        {
            return (program, arguments);
        }
        DataFolderConnection.AppendLogLine($"IlPatcherConnection.Execute: the self-contained release runs the patcher through {host} {HostCommand}");
        return (host, [HostCommand, library, .. arguments]);
    }

    // eeh-core patcher-host: runs IlPatcher.dll's entry point in this process with the given arguments (its other assemblies, Mono.Cecil, are found
    // next to it), and returns its exit code; IlPatcher's own Environment.Exit ends this process with its code. arguments[0] is the IlPatcher.dll path.
    public static int RunHosted(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0 || !File.Exists(arguments[0]))
        {
            Console.Error.WriteLine($"usage: eeh-core {HostCommand} <IlPatcher.dll> <patcher arguments>");
            return 2;
        }
        string library = Path.GetFullPath(arguments[0]);
        string folder = Path.GetDirectoryName(library)!;
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            string candidate = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(candidate) ? context.LoadFromAssemblyPath(candidate) : null;
        };
        MethodInfo entry = AssemblyLoadContext.Default.LoadFromAssemblyPath(library).EntryPoint
            ?? throw new InvalidOperationException($"{library} has no entry point.");
        string[] passed = arguments.Skip(1).ToArray();
        object? returned = entry.Invoke(null, entry.GetParameters().Length == 0 ? null : [passed]);
        return returned is int code ? code : Environment.ExitCode;
    }

    private static (int? ExitCode, string Text, string? Problem) Follow(Process process)
    {
        var text = new StringBuilder();
        DataReceivedEventHandler keep = (_, line) =>
        {
            if (line.Data is not null)
            {
                lock (text)
                {
                    text.Append(line.Data).Append('\n');
                }
            }
        };
        process.OutputDataReceived += keep;
        process.ErrorDataReceived += keep;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        bool finished = process.WaitForExit(RunLimit);
        if (!finished)
        {
            Stop(process);
        }
        process.WaitForExit();
        lock (text)
        {
            return (process.ExitCode, text.ToString(), finished ? null : $"IlPatcher took longer than {RunLimit.TotalSeconds:0} seconds and was stopped.");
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
            DataFolderConnection.AppendLogLine($"IlPatcherConnection.Run: could not stop IlPatcher: {problem.Message}");
        }
    }

    private static void WriteLog(string path, string text)
    {
        try
        {
            File.WriteAllText(path, text);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"IlPatcherConnection.Run: could not write {path}: {problem.Message}");
        }
    }

    // The report's patches (name, status, error) and its sourceSha256 upper-cased; (null, null) when it is missing or not the expected JSON.
    private static (IReadOnlyList<PatchOutcome>? Patches, string? SourceSha256) ReadReport(string path)
    {
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            using JsonDocument? document = text is null ? null : JsonDocument.Parse(text);
            if (document?.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("patches", out JsonElement patches)
                || patches.ValueKind != JsonValueKind.Array)
            {
                return (null, null);
            }
            var outcomes = patches.EnumerateArray().Select(patch => new PatchOutcome(
                patch.GetProperty("name").GetString() ?? string.Empty,
                patch.GetProperty("status").GetString() ?? string.Empty,
                patch.TryGetProperty("error", out JsonElement error) && error.ValueKind == JsonValueKind.String ? error.GetString() : null)).ToList();
            string? source = document.RootElement.TryGetProperty("sourceSha256", out JsonElement hash) && hash.ValueKind == JsonValueKind.String
                ? hash.GetString()?.ToUpperInvariant() : null;
            return (outcomes, source);
        }
        catch (Exception problem) when (problem is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            DataFolderConnection.AppendLogLine($"IlPatcherConnection.Run: could not read {path}: {problem.Message}");
            return (null, null);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchActions.cs; RunHosted by eeh-core's patcher-host through PatchActions.HostPatcher)
}
