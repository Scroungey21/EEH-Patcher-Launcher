// FILE: launcher/Core/Connections/SaveRegistryConnection.cs
// WHAT: The save's registry key, reached only through reg.exe (launcher/ARCHITECTURE.md section 7, Phase 3 registry access): whether a key exists, export to a .reg file, delete, and import of an already rewritten .reg text into a chosen key through a work copy (an original export is never imported, because a .reg file names its own key; the rewrite is launcher/Core/Rules/SaveRules.cs Retargeted). The only file that runs reg.exe; it refuses to delete or import into any key not below HKCU\Software\.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ProcessJobConnection.cs
// EDIT HERE: the reg.exe path, the time limit and the variable name are the constants in SETUP. The last-resort guard of an import is Import (the decision is SaveRules.Retargeted; launcher/DECISIONS.md, Phase 3 fix stage).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace EEH.Core.Connections;

public static class SaveRegistryConnection
{
    private const string KeyVariable = "EEH_SAVE_KEY";
    private const string ProgramName = "reg.exe";
    private const string ShortSoftware = @"HKCU\Software\";
    private const string LongSoftware = @"HKEY_CURRENT_USER\Software\";
    private const string MissingText = "unable to find";
    private const string CopyPrefix = "import-";
    private static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(60);
    private static readonly Encoding FileEncoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: false);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The raw EEH_SAVE_KEY, read once (null when not set); launcher/Core/Rules/SaveLocationRules.cs decides whether it is usable.
    public static string? RequestedKey { get; } = Environment.GetEnvironmentVariable(KeyVariable);

    // True when the key exists, false when reg.exe says it cannot find it, null when reg.exe failed otherwise.
    public static bool? KeyExists(string key)
    {
        (int? exit, string error) = Run("query", key);
        return exit == 0 ? true : exit == 1 && error.Contains(MissingText, StringComparison.OrdinalIgnoreCase) ? false : null;
    }

    // "reg export <key> <file> /y": the exact bytes reg.exe writes (UTF-16 LE with BOM). Problem is reg.exe's message when it failed.
    public static (bool Ok, string? Problem) Export(string key, string file)
    {
        (int? exit, string error) = Run("export", key, file, "/y");
        return exit == 0 && File.Exists(file) ? (true, null) : (false, ProblemOf(exit, error));
    }

    // "reg delete <key> /f", refused for a key not below HKCU\Software\.
    public static (bool Ok, string? Problem) Delete(string key)
    {
        if (!IsWritable(key))
        {
            return (false, Refuse($"refused to delete {key}: it is not below {ShortSoftware}"));
        }
        (int? exit, string error) = Run("delete", key, "/f");
        return exit == 0 ? (true, null) : (false, ProblemOf(exit, error));
    }

    // Imports text (already rewritten and checked by launcher/Core/Rules/SaveRules.cs Retargeted) into targetFullKey: a last-resort guard (the target
    // is below HKEY_CURRENT_USER\Software\, and every key line of the text is the target or below it, none deleting a key), then the text written into
    // workFolder as UTF-16 LE with BOM, imported and deleted. The guard is a deliberate second check in the one file that runs reg.exe
    // (launcher/DECISIONS.md, Phase 3 fix stage): the decision itself lives in the Rules.
    public static (bool Ok, string? Problem) Import(string text, string targetFullKey, string workFolder)
    {
        if (!IsWritable(targetFullKey) || !targetFullKey.Trim().StartsWith(LongSoftware, StringComparison.OrdinalIgnoreCase))
        {
            return (false, Refuse($"refused to import into {targetFullKey}: it is not below {LongSoftware}"));
        }
        bool contained = text.Split('\r', '\n').Where(line => line.StartsWith('['))
            .All(line => !line.StartsWith("[-", StringComparison.Ordinal) && IsAtOrBelow(line.TrimEnd()[1..^1], targetFullKey.Trim()));
        if (!contained)
        {
            return (false, Refuse($"refused to import: a key line lies outside {targetFullKey}"));
        }
        string copy = Path.Combine(workFolder, $"{CopyPrefix}{Guid.NewGuid():N}.reg");
        try
        {
            Directory.CreateDirectory(workFolder);
            File.WriteAllText(copy, text, FileEncoding);
            (int? exit, string error) = Run("import", copy);
            return exit == 0 ? (true, null) : (false, ProblemOf(exit, error));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return (false, Refuse($"the work copy {copy} could not be written: {problem.Message}"));
        }
        finally
        {
            DeleteQuietly(copy);
        }
    }
    // The text of a .reg file: UTF-16 by its byte-order mark (little endian without one), invalid sequences replaced; null when it cannot be read.
    public static string? ReadText(string regFile)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(regFile);
            bool bigEndian = bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF;
            bool mark = bigEndian || (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE);
            Encoding encoding = new UnicodeEncoding(bigEndian, false, false);
            return encoding.GetString(bytes, mark ? 2 : 0, bytes.Length - (mark ? 2 : 0));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SaveRegistryConnection.ReadText: could not read {regFile}: {problem.Message}");
            return null;
        }
    }

    private static bool IsWritable(string key)
    {
        string trimmed = key.Trim();
        bool shortForm = trimmed.StartsWith(ShortSoftware, StringComparison.OrdinalIgnoreCase) && trimmed.Length > ShortSoftware.Length;
        bool longForm = trimmed.StartsWith(LongSoftware, StringComparison.OrdinalIgnoreCase) && trimmed.Length > LongSoftware.Length;
        return (shortForm || longForm) && !trimmed.Contains('[') && !trimmed.Contains(']') && !trimmed.EndsWith('\\');
    }

    private static bool IsAtOrBelow(string key, string root)
    {
        return string.Equals(key, root, StringComparison.OrdinalIgnoreCase) || key.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
    }

    // Runs reg.exe from the system folder with an argument list (no shell), tied to this process; one launcher.log line per call. Exit null when it
    // could not start or passed RunLimit (it is then stopped).
    private static (int? Exit, string Error) Run(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, ProgramName))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        (int? exit, string error) = Execute(start);
        DataFolderConnection.AppendLogLine($"SaveRegistryConnection: reg {string.Join(' ', arguments)}: exit {exit?.ToString() ?? "none"}{(error.Length == 0 ? string.Empty : $": {FirstLine(error)}")}");
        return (exit, error);
    }

    private static (int? Exit, string Error) Execute(ProcessStartInfo start)
    {
        try
        {
            using Process process = Process.Start(start)!;
            using SafeFileHandle? job = ProcessJobConnection.TieToLauncher(process);
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(RunLimit))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                return (null, $"reg.exe took longer than {RunLimit.TotalSeconds:0} seconds and was stopped");
            }
            process.WaitForExit();
            _ = output.Result;
            return (process.ExitCode, error.Result.Trim());
        }
        catch (Exception problem) when (problem is Win32Exception or InvalidOperationException)
        {
            return (null, $"reg.exe could not be started: {problem.Message}");
        }
    }

    private static string ProblemOf(int? exit, string error)
    {
        return error.Length > 0 ? FirstLine(error) : $"reg.exe ended with exit code {exit?.ToString() ?? "none"}";
    }

    private static string FirstLine(string text) => text.Split('\n')[0].Trim();

    private static string Refuse(string problem)
    {
        DataFolderConnection.AppendLogLine($"SaveRegistryConnection: {problem}");
        return problem;
    }

    private static void DeleteQuietly(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SaveRegistryConnection: could not delete the work copy {file}: {problem.Message}");
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SaveExportActions.cs and launcher/Core/Actions/SaveWriteActions.cs)
}
