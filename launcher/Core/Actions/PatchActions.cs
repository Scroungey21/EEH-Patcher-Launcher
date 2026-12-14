// FILE: launcher/Core/Actions/PatchActions.cs
// WHAT: The Patch action group (BUILD_PROMPT 5.2, 7.4): patch-state decides the state from hashes and the evidence (verify records, the restoration folder, the backups, a left-over journal); verify re-patches the original into a work folder and compares bytes; repair re-patches and puts the fresh patch and the shipped helper in place; remove-patch puts the original back and removes the helper (Phase 5: then the switch file eeh_flags.json; Phase 6: with revertMods every mod is reverted first, critique H5). PatcherLogPath finds the last patcher log for the Logs screen; HostPatcher (2026-12-13) is eeh-core's patcher-host.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PatcherRun.cs, launcher/Core/Shapes/PatchVerifyRecord.cs, launcher/Core/Shapes/PatchWriteTarget.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/VerifyArguments.cs, launcher/Core/Shapes/VerifyResult.cs, launcher/Core/Rules/BackupRules.cs, launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Rules/PatchOperationRules.cs, launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/RestorationFolderConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/FlagFileConnection.cs, launcher/Core/Connections/IlPatcherConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchEvidenceActions.cs, launcher/Core/Actions/PatchWriteActions.cs, launcher/Core/Actions/FlagFileActions.cs, launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Shapes/RemovePatchArguments.cs
// EDIT HERE: the evidence (which hashes count as earlier builds) is launcher/Core/Actions/PatchEvidenceActions.cs; the state table is PatchStateRules.Decide; the shared write sequence is launcher/Core/Actions/PatchWriteActions.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class PatchActions
{
    public const string PatchKey = "patch";
    public const string VerifyKey = "verify";
    public const string OperationKey = "operation";
    public const string WarningKey = "warning";
    // The progress step names of verify, repair, remove-patch and rollback, for the Game files screen (Screens may not import Rules).
    public const string PatchingStep = PatchOperationRules.Patching;
    public const string ComparingStep = PatchOperationRules.Comparing;
    public const string CheckingBackupStep = PatchOperationRules.CheckingBackup;
    public const string BackingUpStep = PatchOperationRules.BackingUp;
    public const string WritingStep = PatchOperationRules.Writing;
    public const string VerifyingStep = PatchOperationRules.Verifying;
    public const string RestoringStep = PatchOperationRules.Restoring;
    // The patch status the Game files screen counts as failed (one place: the rules).
    public const string FailedStatus = PatchStateRules.FailedStatus;
    private const int ShortHashLength = 8;
    private const string OriginalMissingMessage = "There is no readable Assembly-CSharp.dll.orig in epic_Data\\Managed, so there is nothing to patch or put back. Nothing was changed.";
    private const string PatcherMissingMessage = "The patcher or the helper is missing: {0} and {1} must both exist.";
    private const string WorkFolderMessage = "No work folder could be made in {0} for the patcher. Nothing was changed.";
    private const string FlagsLeftMessage = "The switch file {0} could not be deleted (another program may hold it open; see launcher.log). It does nothing without the patch; remove the patch again once it is free, or delete it by hand.";

    // The patcher program, the helper, the install and its .orig hash, checked before anything runs.
    private sealed record PatchTools(Install Install, string Patcher, string Helper, string HelperSha256, string OriginalSha256);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The file names and operation words the Game files screen shows, from the game folder's layout and the rules (Screens may not import either).
    public static string AssemblyFileName => GameFolderConnection.FileNameOf(GameFolderConnection.LiveAssemblyPath);

    public static string HelperFileName => GameFolderConnection.FileNameOf(GameFolderConnection.HelperPath);

    public static string OriginalFileName => GameFolderConnection.FileNameOf(GameFolderConnection.OriginalAssemblyPath);

    public static string OperationWords(PatchOperation operation) => PatchStateRules.OperationWords(operation);

    // "Assembly-CSharp" for Assembly-CSharp.dll: the name the screen puts before a short hash.
    public static string AssemblyNameOf(string fileName) => BackupRules.AssemblyNameFor(fileName);

    // Detects the install (as detect does), then decides the patch state from hashes. Data: {"install": Install, "patch": PatchStatus}.
    public static ActionResult GetPatchState(string? path)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        PatchStatus status = StatusOf(install);
        DataFolderConnection.AppendLogLine(
            $"PatchActions.GetPatchState: {status.State}, live {Short(status.LiveSha256)}, original {Short(status.OriginalSha256)}, helper {Short(status.HelperSha256)}, " +
            $"proof {(status.VerifiedUtc is not null ? "verify record" : status.ProofRun ?? "none")}{(status.Interrupted is null ? string.Empty : $", interrupted {status.Interrupted.Operation}")}");
        return ActionResult.Success(new Dictionary<string, object?> { [InstallActions.InstallKey] = install, [PatchKey] = status });
    }

    // Re-patches Assembly-CSharp.dll.orig with the patcher (the shipped one, or arguments.Patcher) into a work folder (or arguments.OutputFolder, kept) and
    // compares the fresh DLL with the live one and the live helper with the reference helper, byte for byte. ok whenever the patcher ran: the verdict is in
    // data.verify. A clean run leaves a verify record (patch-state's evidence). runPatcher: a test seam; null runs IlPatcher.
    public static ActionResult Verify(VerifyArguments arguments, IProgress<ProgressLine>? progress, Func<string, string, string, PatcherRun>? runPatcher = null)
    {
        (PatchTools? tools, ActionResult? problem) = PrepareTools(arguments.Path, arguments.Patcher, arguments.Helper);
        if (problem is not null)
        {
            return problem;
        }
        (string? output, ActionResult? folderProblem) = ChooseOutputFolder(tools!.Install, arguments.OutputFolder);
        if (folderProblem is not null)
        {
            return folderProblem;
        }
        try
        {
            return VerifyInto(tools, output!, arguments.OutputFolder is null ? null : output, progress, runPatcher ?? RunnerOf(tools, arguments.Patcher));
        }
        finally
        {
            if (arguments.OutputFolder is null)
            {
                PatchFolderConnection.RemoveWorkFolder(output!);
            }
        }
    }

    private static ActionResult VerifyInto(PatchTools tools, string output, string? keptFolder, IProgress<ProgressLine>? progress, Func<string, string, string, PatcherRun> runPatcher)
    {
        var clock = Stopwatch.StartNew();
        PatcherRun run = Patch(tools, output, progress, runPatcher);
        if (!run.Started || (run.Patches is null && run.OutputSha256 is null))
        {
            return ActionResult.Failure(ErrorCode.PatchFailed, PatchOperationRules.RunProblem(run, tools.OriginalSha256) ?? "IlPatcher wrote neither a report nor a DLL.");
        }
        progress?.Report(new ProgressLine(PatchOperationRules.Comparing, 0, 1));
        string folder = tools.Install.Folder;
        string? live = GameFolderConnection.Sha256OfGameFile(folder, GameFolderConnection.LiveAssemblyPath);
        string? helperLive = GameFolderConnection.Sha256OfGameFile(folder, GameFolderConnection.HelperPath);
        VerifyResult verdict = PatchOperationRules.Verdict(run, tools.OriginalSha256, live, tools.HelperSha256, helperLive, keptFolder, clock.Elapsed.TotalSeconds);
        progress?.Report(new ProgressLine(PatchOperationRules.Comparing, 1, 1));
        bool recorded = Record(run, tools.OriginalSha256, tools.HelperSha256);
        DataFolderConnection.AppendLogLine(
            $"PatchActions.Verify: {folder}: fresh {Short(verdict.FreshSha256)}, live {Short(live)}, patched matches live {verdict.PatchedMatchesLive}, helper matches {verdict.HelperMatchesLive}, " +
            $"counts {verdict.Counts?.Applied ?? 0}/{verdict.Counts?.NoOp ?? 0}/{verdict.Counts?.Failed ?? 0}, record {(recorded ? "written" : "not written")}, {verdict.Seconds:0.0} s");
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [InstallActions.InstallKey] = tools.Install, [PatchKey] = StatusOf(tools.Install), [VerifyKey] = verdict,
        });
    }

    // Re-patches the original into a work folder; when the patch is clean, backs up the live files and puts the fresh patch and the helper (the shipped
    // ones, or arguments.Patcher / Helper) in place, checks them and leaves a verify record. PATCH_FAILED writes nothing. Data {"install", "patch", "operation"}.
    public static ActionResult Repair(
        RepairArguments arguments, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning = null, Func<string, string, string, PatcherRun>? runPatcher = null)
    {
        (PatchTools? tools, ActionResult? problem) = PrepareTools(arguments.Path, arguments.Patcher, arguments.Helper);
        if (problem is not null)
        {
            return problem;
        }
        PatchWriteActions.OperationContext context = ContextOf(tools!.Install, progress, gameRunning);
        return PatchWriteActions.Guarded(context, PatchOperation.Repair, PatchOperationRules.Patching,
            journal => RepairLocked(context, journal, tools, runPatcher ?? RunnerOf(tools, arguments.Patcher)));
    }

    private static (ActionResult Result, bool KeepJournal) RepairLocked(
        PatchWriteActions.OperationContext context, PatchJournal journal, PatchTools tools, Func<string, string, string, PatcherRun> runPatcher)
    {
        string? work = NewWorkFolder();
        if (work is null)
        {
            return (ActionResult.Failure(ErrorCode.PatchFailed, string.Format(WorkFolderMessage, PatchFolderConnection.Folder)), false);
        }
        try
        {
            return RepairFrom(context, journal, tools, work, runPatcher);
        }
        finally
        {
            PatchFolderConnection.RemoveWorkFolder(work);
        }
    }

    // The patcher run into the work folder, then (only when the run is clean) the write of the fresh DLL and the helper, then the verify record.
    private static (ActionResult Result, bool KeepJournal) RepairFrom(
        PatchWriteActions.OperationContext context, PatchJournal journal, PatchTools tools, string work, Func<string, string, string, PatcherRun> runPatcher)
    {
        PatcherRun run = Patch(tools, work, context.Progress, runPatcher);
        string? problem = PatchOperationRules.RunProblem(run, tools.OriginalSha256);
        if (problem is not null)
        {
            return (ActionResult.Failure(ErrorCode.PatchFailed, problem + " Nothing in the game was changed."), false);
        }
        PatchWriteTarget[] targets =
        [
            new(GameFolderConnection.LiveAssemblyPath, IlPatcherConnection.OutputAssemblyPath(work), run.OutputSha256),
            new(GameFolderConnection.HelperPath, tools.Helper, tools.HelperSha256),
        ];
        var outcome = PatchWriteActions.WriteFiles(context, journal, targets, null);
        if (outcome.Failure is not null)
        {
            return (outcome.Failure, outcome.KeepJournal);
        }
        Record(run, tools.OriginalSha256, tools.HelperSha256);
        return (Done(context.Install, outcome.Operation!), false);
    }

    // Puts Assembly-CSharp.dll.orig back as Assembly-CSharp.dll (a copy; the .orig is only read) and removes EEHOffline.dll, after backing both up.
    // Already original without the helper: changed false, nothing written. Phase 5: once that succeeded, the switch file eeh_flags.json is deleted too
    // (its bytes kept in backups\flags; rollback and repair leave it). Data {"install", "patch", "operation"}, plus "warning" when the switch file
    // could not be deleted (held open, or no copy could be kept): the patch is still removed, so the result stays ok and says so.
    // remove-patch's command form (Phase 6): with revertMods every file the mods own is put back first (ModApplyActions.WithModsReverted, critique H5);
    // a failed revert returns before the patch is touched.
    public static ActionResult RemovePatch(RemovePatchArguments arguments, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning = null)
    {
        return arguments.RevertMods
            ? ModApplyActions.WithModsReverted(arguments.Path, progress, gameRunning, () => RemovePatch(arguments.Path, progress, gameRunning))
            : RemovePatch(arguments.Path, progress, gameRunning);
    }

    public static ActionResult RemovePatch(string? path, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning = null)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        PatchWriteActions.OperationContext context = ContextOf(install, progress, gameRunning);
        string? original = context.Evidence.OriginalSha256;
        if (original is null)
        {
            return ActionResult.Failure(ErrorCode.OriginalMissing, OriginalMissingMessage);
        }
        PatchWriteTarget[] targets =
        [
            new(GameFolderConnection.LiveAssemblyPath, GameFolderConnection.OriginalPath(install.Folder), original),
            new(GameFolderConnection.HelperPath, null, null),
        ];
        return PatchWriteActions.Guarded(context, PatchOperation.RemovePatch, PatchOperationRules.BackingUp, journal =>
        {
            var outcome = PatchWriteActions.WriteFiles(context, journal, targets, null);
            if (outcome.Failure is not null)
            {
                return (outcome.Failure, outcome.KeepJournal);
            }
            string? warning = FlagFileActions.DeleteFile(install.Folder) ? null : string.Format(FlagsLeftMessage, FlagFileConnection.PathOf(install.Folder));
            return (Done(install, outcome.Operation!, warning), false);
        });
    }

    // The success data of repair, remove-patch and rollback: the install, the state after, and what the operation did; "warning" only when given.
    internal static ActionResult Done(Install install, PatchOperationResult operation, string? warning = null)
    {
        var data = new Dictionary<string, object?> { [InstallActions.InstallKey] = install, [PatchKey] = StatusOf(install), [OperationKey] = operation };
        if (warning is not null)
        {
            data[WarningKey] = warning;
        }
        return ActionResult.Success(data);
    }

    // The patch state of an install now (times shown in local time).
    internal static PatchStatus StatusOf(Install install)
    {
        (PatchEvidence evidence, string? proofOverride) = PatchEvidenceActions.EvidenceOf(install);
        return PatchStateRules.Decide(evidence, proofOverride, TimeZoneInfo.Local);
    }


    // The last patcher run's log: the launcher's own patch\patcher.log once verify or repair has run, else the newest restoration verify run's patcher.log.
    public static string? PatcherLogPath(string? installFolder)
    {
        if (FileSystemConnection.Exists(PatchFolderConnection.LastPatcherLogPath))
        {
            return PatchFolderConnection.LastPatcherLogPath;
        }
        string? restoration = installFolder is null ? null : GameFolderConnection.RestorationFolder(installFolder);
        string? run = restoration is null ? null : PatchEvidenceActions.NewestRunName(restoration);
        return run is null ? null : RestorationFolderConnection.PatcherLogPath(restoration!, run);
    }

    // Detect, then the checks every patching command makes first: a readable .orig (ORIGINAL_MISSING), the patcher and the helper (PATCHER_MISSING).
    private static (PatchTools? Tools, ActionResult? Problem) PrepareTools(string? path, string? patcher, string? helper)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok)
        {
            return (null, detected);
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        string? original = GameFolderConnection.Sha256OfGameFile(install.Folder, GameFolderConnection.OriginalAssemblyPath);
        if (original is null)
        {
            return (null, ActionResult.Failure(ErrorCode.OriginalMissing, OriginalMissingMessage));
        }
        string patcherProgram = patcher ?? IlPatcherConnection.ShippedPatcherPath;
        string helperFile = helper ?? IlPatcherConnection.ShippedHelperPath;
        string? helperHash = IlPatcherConnection.ToolsPresent(patcherProgram, helperFile) ? FileSystemConnection.Sha256OfFile(helperFile) : null;
        if (helperHash is null)
        {
            return (null, ActionResult.Failure(ErrorCode.PatcherMissing, string.Format(PatcherMissingMessage, patcherProgram, helperFile)));
        }
        return (new PatchTools(install, patcherProgram, helperFile, helperHash, original), null);
    }

    // The requested output folder (outside epic_Data, created when needed; INVALID_ARGUMENT otherwise) or a new work folder in the data folder.
    private static (string? Folder, ActionResult? Problem) ChooseOutputFolder(Install install, string? requested)
    {
        if (requested is null)
        {
            string? work = NewWorkFolder();
            return work is null ? (null, ActionResult.Failure(ErrorCode.PatchFailed, string.Format(WorkFolderMessage, PatchFolderConnection.Folder))) : (work, null);
        }
        string? full = string.IsNullOrWhiteSpace(requested) ? null : GameFolderConnection.FullFolder(requested);
        if (full is null)
        {
            return (null, ActionResult.Failure(ErrorCode.InvalidArgument, $"Not a usable output folder: \"{requested}\"."));
        }
        string gameData = GameFolderConnection.DataFolder(install.Folder);
        string managed = GameFolderConnection.ManagedFolder(install.Folder);
        string[] gameFolders = [gameData, FileSystemConnection.FinalPath(gameData), managed, FileSystemConnection.FinalPath(managed)];
        string? problem = PatchOperationRules.OutputFolderProblem(full, FileSystemConnection.FinalPath(full), gameFolders);
        problem ??= IlPatcherConnection.PrepareOutputFolder(full) ? null : $"The output folder {full} cannot be created.";
        return problem is null ? (full, null) : (null, ActionResult.Failure(ErrorCode.InvalidArgument, problem));
    }

    private static PatchWriteActions.OperationContext ContextOf(Install install, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning)
    {
        (PatchEvidence evidence, string? proofOverride) = PatchEvidenceActions.EvidenceOf(install);
        return PatchWriteActions.ContextOf(install, evidence, proofOverride, progress, gameRunning);
    }

    // A new work folder for one patcher run, after deleting the work folders that killed runs left (older than the rules' limit, so a verify running
    // at the same time keeps its own).
    private static string? NewWorkFolder()
    {
        DateTime now = DateTime.Now;
        foreach (string name in PatchFolderConnection.WorkFolderNames().Where(name => PatchOperationRules.IsStaleWorkFolder(name, now)))
        {
            PatchFolderConnection.RemoveWorkFolder(PatchFolderConnection.WorkFolderPath(name));
        }
        return PatchFolderConnection.CreateWorkFolder(now);
    }

    // The patcher run of verify and repair: the shipped IlPatcher gets --helper (Phase 5: it checks every helper member and switch key the patch uses
    // against the helper that will be put in place); a patcher given by path runs without it (an earlier IlPatcher does not know the option).
    private static Func<string, string, string, PatcherRun> RunnerOf(PatchTools tools, string? patcherOverride)
    {
        return patcherOverride is null
            ? (patcher, original, output) => IlPatcherConnection.Run(patcher, original, output, tools.Helper)
            : (patcher, original, output) => IlPatcherConnection.Run(patcher, original, output);
    }

    // One patcher run on the .orig where it sits, into outputFolder, between the ("patching", 0, 1) and ("patching", 1, 1) progress lines.
    private static PatcherRun Patch(PatchTools tools, string outputFolder, IProgress<ProgressLine>? progress, Func<string, string, string, PatcherRun> runPatcher)
    {
        progress?.Report(new ProgressLine(PatchOperationRules.Patching, 0, 1));
        PatcherRun run = runPatcher(tools.Patcher, GameFolderConnection.OriginalPath(tools.Install.Folder), outputFolder);
        if (run.Started)
        {
            PatchFolderConnection.WriteLastPatcherLog(run.Output);
        }
        progress?.Report(new ProgressLine(PatchOperationRules.Patching, 1, 1));
        return run;
    }

    // Leaves the verify record of a clean run (PatchOperationRules.RecordOf); false when the run is not recordable or the record could not be written.
    private static bool Record(PatcherRun run, string originalSha256, string helperSha256)
    {
        PatchVerifyRecord? record = PatchOperationRules.RecordOf(run, originalSha256, helperSha256, DateTimeOffset.UtcNow);
        return record is not null && PatchFolderConnection.UpdateVerifyRecords(records => PatchOperationRules.WithRecord(records, record));
    }


    private static string Short(string? hash)
    {
        return hash is null ? "none" : hash[..Math.Min(ShortHashLength, hash.Length)];
    }

    // 2026-12-13, eeh-core patcher-host (the self-contained release's way to run IlPatcher.dll on its own runtime; launcher/Core/Connections/IlPatcherConnection.cs
    // starts it): the patcher's exit code. Not a JSON-lines command: the patcher's own output is the output.
    public const string HostCommand = IlPatcherConnection.HostCommand;

    public static int HostPatcher(IReadOnlyList<string> arguments) => IlPatcherConnection.RunHosted(arguments);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs, by the app's stage and screens, and PatcherLogPath by launcher/Core/Actions/LogsActions.cs)
}
