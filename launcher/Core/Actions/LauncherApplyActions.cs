// FILE: launcher/Core/Actions/LauncherApplyActions.cs
// WHAT: The swap of the launcher's own files (2026-12-13; CLI update-apply, run by the incoming release's eeh-core.exe from its own folder, never from the launcher's folder): a swap an earlier crash left is rolled back first, then it waits for the launcher that started it to exit, refuses while the game runs, checks both release manifests, writes updates\swap.json, moves every file of either release (and the manifest) aside into updates\previous\<old version>-<stamp>\, writes the incoming release's files through hashed temporary copies, and records how it ended in updates\outcome.json. Any failure rolls back: every set-aside file whose bytes are not in place goes back, every written file that was not there before is deleted, and what cannot be put back is named. Then EEH.Launcher.exe starts again when asked (the new one, or the old one after a rollback). Only files the manifests list are touched.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LauncherApplyArguments.cs, launcher/Core/Shapes/LauncherFile.cs, launcher/Core/Shapes/LauncherManifest.cs, launcher/Core/Shapes/LauncherSwapJournal.cs, launcher/Core/Shapes/LauncherUpdateOutcome.cs, launcher/Core/Rules/LauncherSwapRules.cs, launcher/Core/Rules/LauncherVersionRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/LauncherInstallConnection.cs, launcher/Core/Connections/LauncherUpdateStoreConnection.cs, launcher/Core/Actions/LauncherDownloadActions.cs, launcher/Core/Actions/LauncherUpdateActions.cs
// EDIT HERE: the wait and the sentences are the constants in SETUP; which files move is LauncherSwapRules.Plan and .Rollback.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class LauncherApplyActions
{
    public const string OutcomeKey = "outcome";
    public const string RestartedKey = "restarted";
    public const string RecoveredKey = "recovered";
    private const string UpdateKind = "update";
    private const string BackKind = "back";
    private static readonly TimeSpan WaitLimit = TimeSpan.FromMinutes(2);
    private const string ArgumentsMessage = "update-apply needs the launcher's folder and the release folder as full paths that exist.";
    private const string RunningMessage = "The launcher (process {0}) did not close within {1} s, so its files were not replaced. Nothing was changed.";
    private const string BusyMessage = "Another launcher download or swap is running. Nothing was changed.";
    private const string SameMessage = "The release folder is the launcher's own folder. Nothing was changed.";
    private const string StuckMessage = "An earlier launcher update was interrupted and could not be put back completely, so no new swap starts. Reinstall the launcher from its release page. Nothing was changed.";
    private const string WorkMessage = "The launcher could not make its set-aside folder or swap record in its data folder. Nothing was changed.";
    private const string RolledBackMessage = "The launcher's files could not be replaced ({0}); every file was put back as it was.";
    private const string ElevatedMessage = "The updater runs as administrator, and it does not copy files from your own data folder into the launcher's folder with those rights. Start the launcher without \"Run as administrator\". Nothing was changed.";
    private const string RecoveryNote = "if this swap is interrupted, the launcher puts the old files back at its next start, or run \"{0}\" update-apply with the same arguments";
    private const string LostMessage = "The launcher's files could not be replaced ({0}), and these could not be put back: {1}. Reinstall the launcher from its release page.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // update-apply: {"outcome", "restarted"}, or a refusal (INVALID_ARGUMENT, OPERATION_IN_PROGRESS, UPDATE_NOT_MANAGED, UPDATE_INVALID, GAME_RUNNING,
    // UPDATE_APPLY_FAILED). waitLimit is for tests; gameRunning replaces the game check in tests.
    public static ActionResult Apply(LauncherApplyArguments arguments, TimeSpan? waitLimit = null, Func<bool>? gameRunning = null)
    {
        string? install = LauncherInstallConnection.FullFolderOf(arguments.LauncherFolder);
        string? source = LauncherInstallConnection.FullFolderOf(arguments.Source);
        if (install is null || source is null || !LauncherInstallConnection.FolderExists(install) || !LauncherInstallConnection.FolderExists(source))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, ArgumentsMessage);
        }
        if (string.Equals(install, source, StringComparison.OrdinalIgnoreCase))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, SameMessage);
        }
        if (LauncherInstallConnection.IsElevated)
        {
            return ActionResult.Failure(ErrorCode.UpdateApplyFailed, ElevatedMessage);
        }
        TimeSpan limit = waitLimit ?? WaitLimit;
        if (arguments.Pid is int pid && !LauncherInstallConnection.WaitForExit(pid, limit))
        {
            return ActionResult.Failure(ErrorCode.UpdateApplyFailed, string.Format(RunningMessage, pid, (int)limit.TotalSeconds));
        }
        ActionResult result;
        using (IDisposable? held = LauncherUpdateStoreConnection.LockOperation())
        {
            result = held is null ? ActionResult.Failure(ErrorCode.OperationInProgress, BusyMessage) : Locked(install, source, gameRunning, arguments.RecoverOnly);
        }
        return Restarted(result, install, arguments.Restart);
    }

    // Under the lock: a left swap rolled back ({"recovered": true} and nothing more in the recover-only mode the app's start uses), the refusals, then
    // the swap.
    private static ActionResult Locked(string install, string source, Func<bool>? gameRunning, bool recoverOnly)
    {
        RecoverInterrupted();
        if (LauncherUpdateStoreConnection.JournalExists() || recoverOnly)
        {
            return LauncherUpdateStoreConnection.JournalExists() ? ActionResult.Failure(ErrorCode.UpdateApplyFailed, StuckMessage)
                : ActionResult.Success(new Dictionary<string, object?> { [RecoveredKey] = true });
        }
        ActionResult? refused = LauncherDownloadActions.GameRefusal(gameRunning);
        LauncherManifest? current = LauncherInstallConnection.ReadManifest(install).Manifest;
        LauncherManifest? incoming = LauncherInstallConnection.ReadManifest(source).Manifest;
        string? whole = LauncherUpdateActions.SourceProblem(source, null) ?? (current is null ? null : LauncherSwapRules.PathsProblem(current.Files));
        if (refused is not null || current is null || incoming is null || whole is not null)
        {
            return refused ?? (current is null ? ActionResult.Failure(ErrorCode.UpdateNotManaged, $"{install} has no readable {LauncherManifest.FileName}. Nothing was changed.")
                : ActionResult.Failure(ErrorCode.UpdateInvalid, $"The release folder {source} is not whole: {whole} Nothing was changed."));
        }
        return Swap(install, source, current, incoming);
    }

    // The swap itself (fix stage, 2026-12-13, so a crash never leaves the folder without its programs): plan, journal, every set-aside file copied
    // aside and checked (the install untouched), every replacement staged beside its target and checked, then each committed by one rename (the
    // programs last), the dropped files deleted and the manifest committed last; the outcome.
    private static ActionResult Swap(string install, string source, LauncherManifest current, LauncherManifest incoming)
    {
        IEnumerable<string> paths = current.Files.Concat(incoming.Files).Select(file => file.Path).Append(LauncherManifest.FileName);
        IReadOnlyDictionary<string, LauncherFile?> readings = LauncherInstallConnection.Readings(install, paths);
        (IReadOnlyList<LauncherFile> setAside, IReadOnlyList<string> written) = LauncherSwapRules.Plan(current, incoming, readings);
        (IReadOnlyList<string> replace, IReadOnlyList<string> remove) = LauncherSwapRules.CommitOrder(current, incoming, readings);
        string kind = LauncherVersionRules.IsLater(incoming.Version, current.Version) ? UpdateKind : BackKind;
        string? aside = LauncherUpdateStoreConnection.CreatePrevious(current.Version);
        var journal = aside is null ? null : new LauncherSwapJournal(install, source, aside, current.Version, incoming.Version, kind, setAside, written, DateTimeOffset.UtcNow);
        if (journal is null || !LauncherUpdateStoreConnection.WriteJournal(journal))
        {
            return ActionResult.Failure(ErrorCode.Internal, WorkMessage);
        }
        DataFolderConnection.AppendLogLine($"LauncherApplyActions.Swap: started {current.Version} -> {incoming.Version} in {install}; {string.Format(RecoveryNote, LauncherInstallConnection.ProgramIn(source, LauncherSwapRules.CoreProgram))}");
        string? problem = CopyAside(install, aside!, setAside) ?? StageAll(source, install, incoming, replace) ?? CommitAll(install, replace, remove);
        if (problem is not null)
        {
            return RollBack(journal, problem);
        }
        LauncherInstallConnection.RemoveEmptyFolders(install, remove);
        var outcome = new LauncherUpdateOutcome(kind, current.Version, incoming.Version, true, null, LauncherUpdateStoreConnection.NameOf(aside!), DateTimeOffset.UtcNow);
        LauncherUpdateStoreConnection.WriteOutcome(outcome);
        LauncherUpdateStoreConnection.DeleteJournal();
        DataFolderConnection.AppendLogLine($"LauncherApplyActions.Swap: {current.Version} -> {incoming.Version} in {install}; the old files are in {aside}");
        return ActionResult.Success(new Dictionary<string, object?> { [OutcomeKey] = outcome });
    }

    // Every set-aside file copied into the kept folder and checked against the bytes the plan read; the first reason, or null. The install is untouched.
    private static string? CopyAside(string install, string aside, IReadOnlyList<LauncherFile> setAside)
    {
        foreach (LauncherFile file in setAside)
        {
            (LauncherFile? copied, string? problem) = LauncherInstallConnection.Write(install, aside, file.Path);
            if (copied is null || !Same(copied, file))
            {
                return problem ?? $"{file.Path}: its bytes changed while it was set aside";
            }
        }
        return null;
    }

    // Every replacement (and the manifest) staged as <file>.eeh-update beside its target, each checked against its listed bytes; the first reason, or null.
    private static string? StageAll(string source, string install, LauncherManifest incoming, IReadOnlyList<string> replace)
    {
        foreach (LauncherFile file in replace.Select(path => incoming.Files.First(listed => string.Equals(listed.Path, path, StringComparison.OrdinalIgnoreCase))))
        {
            (LauncherFile? staged, string? problem) = LauncherInstallConnection.Stage(source, install, file.Path);
            if (staged is null || !Same(staged, file))
            {
                return problem ?? $"{file.Path}: its bytes changed while it was copied";
            }
        }
        return LauncherInstallConnection.Stage(source, install, LauncherManifest.FileName).Problem;
    }

    // Each staged file renamed over its target in order, the dropped files deleted, the manifest last; the first reason, or null.
    private static string? CommitAll(string install, IReadOnlyList<string> replace, IReadOnlyList<string> remove) =>
        replace.Select(path => LauncherInstallConnection.Commit(install, path)).FirstOrDefault(reason => reason is not null)
        ?? remove.Select(path => LauncherInstallConnection.Delete(install, path)).FirstOrDefault(reason => reason is not null)
        ?? LauncherInstallConnection.Commit(install, LauncherManifest.FileName);

    private static bool Same(LauncherFile reading, LauncherFile listed) => reading.Size == listed.Size && string.Equals(reading.Sha256, listed.Sha256, StringComparison.OrdinalIgnoreCase);

    // The install put back from the journal; UPDATE_APPLY_FAILED naming what happened. The journal stays only while something could not be put back.
    private static ActionResult RollBack(LauncherSwapJournal journal, string reason)
    {
        IReadOnlyList<string> lost = PutBack(journal);
        string message = lost.Count == 0 ? string.Format(RolledBackMessage, reason) : string.Format(LostMessage, reason, string.Join(", ", lost));
        LauncherUpdateStoreConnection.WriteOutcome(new LauncherUpdateOutcome(journal.Kind, journal.From, journal.To, false, message, null, DateTimeOffset.UtcNow));
        DataFolderConnection.AppendLogLine($"LauncherApplyActions.RollBack: {message}");
        return ActionResult.Failure(ErrorCode.UpdateApplyFailed, message);
    }

    // The rollback steps from the readings now: set-aside files moved back, new files deleted; the paths still not as they were.
    private static IReadOnlyList<string> PutBack(LauncherSwapJournal journal)
    {
        foreach (string path in journal.Written)
        {
            LauncherInstallConnection.RemoveStaged(journal.LauncherFolder, path);
        }
        IEnumerable<string> paths = journal.SetAside.Select(file => file.Path).Concat(journal.Written);
        var installNow = LauncherInstallConnection.Readings(journal.LauncherFolder, paths);
        var asideNow = LauncherInstallConnection.Readings(journal.Aside, journal.SetAside.Select(file => file.Path));
        (IReadOnlyList<string> restore, IReadOnlyList<string> delete, IReadOnlyList<string> lost) = LauncherSwapRules.Rollback(journal.SetAside, journal.Written, installNow, asideNow);
        List<string> failed = [.. lost];
        failed.AddRange(delete.Where(path => LauncherInstallConnection.Delete(journal.LauncherFolder, path) is not null));
        failed.AddRange(restore.Where(path => LauncherInstallConnection.Move(journal.Aside, journal.LauncherFolder, path) is not null));
        LauncherInstallConnection.RemoveEmptyFolders(journal.LauncherFolder, journal.Written);
        LauncherInstallConnection.RemoveEmptyFolders(journal.Aside, journal.SetAside.Select(file => file.Path));
        if (failed.Count == 0)
        {
            LauncherUpdateStoreConnection.DeleteJournal();
            LauncherUpdateStoreConnection.Remove(journal.Aside);
        }
        return failed;
    }

    // A swap.json an interrupted swap left: rolled back now (logged); nothing when there is none.
    internal static void RecoverInterrupted()
    {
        LauncherSwapJournal? journal = LauncherUpdateStoreConnection.ReadJournal();
        if (journal is not null)
        {
            RollBack(journal, "an earlier swap was interrupted");
        }
    }

    // After the swap or its refusal: EEH.Launcher.exe started again from the launcher's folder when asked; {"restarted"} added to a success.
    private static ActionResult Restarted(ActionResult result, string install, bool restart)
    {
        bool restarted = restart && LauncherInstallConnection.Start(LauncherInstallConnection.ProgramIn(install, LauncherSwapRules.LauncherProgram), [], install);
        if (!result.Ok || result.Data is null)
        {
            return result;
        }
        return ActionResult.Success(new Dictionary<string, object?>(result.Data) { [RestartedKey] = restarted });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs (update-apply), which the launcher starts through LauncherUpdateActions.StartApply)
}
