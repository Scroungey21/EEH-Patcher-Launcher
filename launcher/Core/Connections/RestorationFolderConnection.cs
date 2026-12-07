// FILE: launcher/Core/Connections/RestorationFolderConnection.cs
// WHAT: The development copy's <install>\restoration folder, read only: the baseline manifests, the deploy backups (backups\live_*), the staged build and helper with their write times, and the verify runs (runs\*_verify_build), the test ledger (data\results.jsonl, for Save integrity) and the patch classes (data\patch_classes.json, for the Gameplay and graphics lists). Never writes there.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/BaselineEntry.cs, launcher/Core/Shapes/BackupFile.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the folder and file names are the constants in SETUP; they follow restoration/tools/deploy.py and verify_build.py.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class RestorationFolderConnection
{
    private const string BackupsFolder = "backups";
    private const string RunsFolder = "runs";
    private const string StagingFolder = "staging";
    private const string ManifestFile = "game_files_manifest.json";
    private const string DeployBackupPrefix = "live_";
    private const string AssemblyFile = "Assembly-CSharp.dll";
    private const string ResultFile = "result.json";
    private const string ReportFile = "patch_report.json";
    private const string PatcherLogFile = "patcher.log";
    private const string HelperBuildFolder = "helper-bin";
    private const string HelperFile = "EEHOffline.dll";
    private const string DataFolder = "data";
    private const string LedgerFile = "results.jsonl";
    private const string PatchClassesFile = "patch_classes.json";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Phase 3: the test ledger data\results.jsonl (BUILD_PROMPT 7.5) as text, read with shared reading; null when missing or unreadable.
    public static string? ReadLedgerText(string restoration)
    {
        return FileSystemConnection.ReadSharedText(Path.Combine(restoration, DataFolder, LedgerFile));
    }

    // Phase 4: data\patch_classes.json (the class of every patch: the Gameplay and graphics lists) as text, shared reading; null when missing or unreadable.
    public static string? ReadPatchClassesText(string restoration)
    {
        string? text = FileSystemConnection.ReadSharedText(Path.Combine(restoration, DataFolder, PatchClassesFile));
        DataFolderConnection.AppendLogLine($"RestorationFolderConnection.ReadPatchClassesText: {(text is null ? "no" : "read")} {Path.Combine(restoration, DataFolder, PatchClassesFile)}");
        return text;
    }

    public static IReadOnlyList<string> BaselineFolderNames(string restoration)
    {
        return FileSystemConnection.FolderNames(Path.Combine(restoration, BackupsFolder));
    }

    public static bool BaselineExists(string restoration, string folderName)
    {
        return File.Exists(Path.Combine(restoration, BackupsFolder, folderName, ManifestFile));
    }

    // The manifest rows in file order (BOM or not; a JSON null row stays null for FileCheckRules.BaselineProblem); null when it cannot be read or is not a
    // JSON list of rows (the action says BASELINE_INVALID).
    public static IReadOnlyList<BaselineEntry?>? ReadBaseline(string restoration, string folderName)
    {
        string path = Path.Combine(restoration, BackupsFolder, folderName, ManifestFile);
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            List<BaselineEntry?>? entries = text is null ? null : JsonSerializer.Deserialize<List<BaselineEntry?>>(text);
            DataFolderConnection.AppendLogLine($"RestorationFolderConnection.ReadBaseline: {entries?.Count ?? 0} rows from {path}");
            return entries;
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"RestorationFolderConnection.ReadBaseline: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // The names of the backups\live_* deploy backups (folders only; listed, read and rolled back to, never written, moved or pruned).
    public static IReadOnlyList<string> DeployBackupNames(string restoration)
    {
        return FileSystemConnection.FolderNames(Path.Combine(restoration, BackupsFolder))
            .Where(name => name.StartsWith(DeployBackupPrefix, StringComparison.Ordinal))
            .ToList();
    }

    public static string DeployBackupFolder(string restoration, string name)
    {
        return Path.Combine(restoration, BackupsFolder, name);
    }

    // A file inside a deploy backup (a bare file name such as EEHOffline.dll).
    public static string DeployBackupFilePath(string restoration, string name, string fileName)
    {
        return Path.Combine(restoration, BackupsFolder, name, fileName);
    }

    // The named files of a deploy backup as they are now (present, size, SHA-256), with one log line.
    public static IReadOnlyList<BackupFile> DeployBackupFiles(string restoration, string name, IReadOnlyList<string> fileNames)
    {
        var files = fileNames.Select(fileName =>
        {
            string path = DeployBackupFilePath(restoration, name, fileName);
            bool present = FileSystemConnection.Exists(path);
            return new BackupFile(fileName, present, present ? FileSystemConnection.SizeOf(path) : null, present ? FileSystemConnection.Sha256OfFile(path) : null);
        }).ToList();
        DataFolderConnection.AppendLogLine($"RestorationFolderConnection.DeployBackupFiles: hashed {files.Count(file => file.Present)} files of {name}");
        return files;
    }

    // Every readable backups\live_*\Assembly-CSharp.dll (the builds that deploys replaced): its SHA-256 and the name in its .NET metadata (null when it is not
    // a whole .NET assembly, a truncated copy for example). The caller decides which of them count as known builds.
    public static IReadOnlyList<(string Sha256, string? AssemblyName)> DeployBackupDlls(string restoration)
    {
        string backups = Path.Combine(restoration, BackupsFolder);
        var found = FileSystemConnection.FolderNames(backups)
            .Where(name => name.StartsWith(DeployBackupPrefix, StringComparison.Ordinal))
            .Select(name => Path.Combine(backups, name, AssemblyFile))
            .Select(path => (Sha256: FileSystemConnection.Sha256OfFile(path), AssemblyName: FileSystemConnection.AssemblyNameOf(path)))
            .Where(dll => dll.Sha256 is not null)
            .Select(dll => (dll.Sha256!, dll.AssemblyName))
            .ToList();
        DataFolderConnection.AppendLogLine($"RestorationFolderConnection.DeployBackupDlls: {found.Count} deploy backups in {backups}, {found.Count(dll => dll.AssemblyName is null)} not a .NET assembly");
        return found;
    }

    public static string? StagedDllHash(string restoration)
    {
        return FileSystemConnection.Sha256OfFile(Path.Combine(restoration, StagingFolder, AssemblyFile));
    }

    // staging\helper-bin\EEHOffline.dll, the helper verify_build.py built from source (deploy copies it into the game).
    public static string? StagedHelperHash(string restoration)
    {
        return FileSystemConnection.Sha256OfFile(Path.Combine(restoration, StagingFolder, HelperBuildFolder, HelperFile));
    }

    // Write times (UTC) of the staged DLL and of staging\patch_report.json; null when missing.
    public static (DateTimeOffset? Dll, DateTimeOffset? Report) StagedWrittenUtc(string restoration)
    {
        return (FileSystemConnection.WrittenUtc(Path.Combine(restoration, StagingFolder, AssemblyFile)),
            FileSystemConnection.WrittenUtc(Path.Combine(restoration, StagingFolder, ReportFile)));
    }

    public static DateTimeOffset? ResultWrittenUtc(string restoration, string runName)
    {
        return FileSystemConnection.WrittenUtc(Path.Combine(restoration, RunsFolder, runName, ResultFile));
    }

    public static IReadOnlyList<string> VerifyRunNames(string restoration)
    {
        return FileSystemConnection.FolderNames(Path.Combine(restoration, RunsFolder));
    }

    // Every top-level true/false value of the run's result.json by name (the nested "patches" object is skipped); empty when missing or unreadable.
    public static IReadOnlyDictionary<string, bool> ReadVerifyRunChecks(string restoration, string runName)
    {
        var checks = new Dictionary<string, bool>();
        using JsonDocument? document = ReadJson(Path.Combine(restoration, RunsFolder, runName, ResultFile));
        if (document?.RootElement.ValueKind != JsonValueKind.Object)
        {
            return checks;
        }
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                checks[property.Name] = property.Value.GetBoolean();
            }
        }
        return checks;
    }

    // patches[].status of the run's patch_report.json in order; null when the report is missing or has no patches list.
    public static IReadOnlyList<string>? ReadReportStatuses(string restoration, string runName)
    {
        using JsonDocument? document = ReadJson(Path.Combine(restoration, RunsFolder, runName, ReportFile));
        if (document?.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("patches", out JsonElement patches) || patches.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        return patches.EnumerateArray()
            .Select(patch => patch.ValueKind == JsonValueKind.Object && patch.TryGetProperty("status", out JsonElement status) ? status.GetString() ?? "" : "")
            .ToList();
    }

    // The report's sourceSha256 (the original it patched), upper-cased; null when missing.
    public static string? ReadReportSourceSha256(string restoration, string runName)
    {
        using JsonDocument? document = ReadJson(Path.Combine(restoration, RunsFolder, runName, ReportFile));
        return document?.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("sourceSha256", out JsonElement source) && source.ValueKind == JsonValueKind.String
            ? source.GetString()?.ToUpperInvariant()
            : null;
    }

    // The run's patch_report.json and staging\patch_report.json hold the same bytes. On its own this does not tie the staged DLL to the run (the report
    // holds no output hash); PatchStateRules adds the write times and the helper.
    public static bool ReportMatchesStaging(string restoration, string runName)
    {
        return FileSystemConnection.SameBytes(
            Path.Combine(restoration, RunsFolder, runName, ReportFile),
            Path.Combine(restoration, StagingFolder, ReportFile));
    }

    public static string? PatcherLogPath(string restoration, string runName)
    {
        string path = Path.Combine(restoration, RunsFolder, runName, PatcherLogFile);
        return File.Exists(path) ? path : null;
    }

    // Parses a JSON file (BOM or not); null when it is missing or not JSON, with one log line.
    private static JsonDocument? ReadJson(string path)
    {
        string? text = FileSystemConnection.ReadSharedText(path);
        if (text is null)
        {
            return null;
        }
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"RestorationFolderConnection.ReadJson: {path} is not JSON: {problem.Message}");
            return null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/BackupActions.cs and launcher/Core/Actions/SavesActions.cs)
}
