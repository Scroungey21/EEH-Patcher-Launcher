// FILE: launcher/Core/Actions/AndroidStoreActions.cs
// WHAT: The import pipeline every Android source shares (BUILD_PROMPT 5.1.1), internal, no CLI command of its own: the arguments and the source checked, android\import.lock held, leftovers swept, a fresh android\.importing-* folder, the source step (AndroidSourceActions or AndroidPhoneActions) filling it, then the files renamed to their stored names, build.json built, the stored files checked against their build.json, the outcome decided against the stored build, and the folder moved into place (or set aside for replace, complete and repair); the import folder is always removed at the end, so a refusal, a cancel or a failure leaves no half build.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AndroidSourceActions.cs, launcher/Core/Actions/AndroidPhoneActions.cs, launcher/Core/Actions/AndroidTransferActions.cs, launcher/Core/Rules/AndroidImportRules.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidFill.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/AndroidImportResult.cs
// EDIT HERE: the result key is ImportKey in SETUP (AndroidActions repeats it for its callers); the sentences are in launcher/Core/Rules/AndroidImportRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AndroidStoreActions
{
    internal const string ImportKey = "import";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // android-import: refusals before the lock (arguments, missing source), then everything under the lock. Data: {"import": AndroidImportResult}.
    internal static ActionResult Import(AndroidImportArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation, Func<long?> freeBytes)
    {
        if (AndroidImportRules.ArgumentsProblem(arguments) is (ErrorCode code, string message))
        {
            return ActionResult.Failure(code, message);
        }
        if (arguments.Source != AndroidSourceKind.Adb && AndroidSourceActions.MissingSource(arguments) is ActionResult missing)
        {
            return missing;
        }
        using IDisposable? held = AndroidFolderConnection.LockImports();
        if (held is null)
        {
            return ActionResult.Failure(ErrorCode.OperationInProgress, AndroidImportRules.Busy);
        }
        AndroidFolderConnection.SweepLeftovers();
        string? folder = AndroidFolderConnection.CreateImportFolder();
        if (folder is null)
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(AndroidImportRules.FolderFailed, AndroidFolderConnection.Folder));
        }
        try
        {
            return ImportInto(arguments, new AndroidTransferActions.ImportContext(folder, progress, cancellation, freeBytes, arguments.Replace));
        }
        finally
        {
            AndroidFolderConnection.RemoveImportFolder(folder);
        }
    }

    private static ActionResult ImportInto(AndroidImportArguments arguments, AndroidTransferActions.ImportContext context)
    {
        if (context.Cancellation.IsCancellationRequested)
        {
            return ActionResult.Failure(ErrorCode.Cancelled, AndroidImportRules.Cancelled);
        }
        (AndroidFill? fill, ActionResult? failure) = arguments.Source == AndroidSourceKind.Adb
            ? AndroidPhoneActions.Fill(arguments, context)
            : AndroidSourceActions.Fill(arguments, context);
        ActionResult result = failure ?? Finish(fill!, context);
        DataFolderConnection.AppendLogLine($"AndroidStoreActions.Import: {AndroidImportRules.KindName(arguments.Source!.Value)}: {(result.Ok ? "done" : result.Error!.Code + " " + result.Error.Message)}");
        return result;
    }

    // Stored names, build.json, the stored files checked, the outcome, and the placement of the folder (nothing is placed for unchanged or a refusal).
    private static ActionResult Finish(AndroidFill fill, AndroidTransferActions.ImportContext context)
    {
        AndroidTransferActions.Report(context, AndroidImportRules.CheckingStep, 0, 1);
        if (!fill.Files.All(file => AndroidFolderConnection.RenameInside(context.ImportFolder, AndroidImportRules.NameOf(file.LocalPath), file.BuildFile.Name)))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(AndroidImportRules.StoreFailed, context.ImportFolder, AndroidImportRules.RenameFailed));
        }
        AndroidBuild build = AndroidImportRules.BuildOf(fill.Pairing, fill.Files.Select(file => file.BuildFile).ToList(), fill.Source, DateTimeOffset.UtcNow);
        string target = AndroidFolderConnection.BuildFolder(build.VersionCode);
        AndroidBuild? stored = AndroidFolderConnection.ReadBuild(target, out bool unreadable);
        bool intact = stored is not null && AndroidFolderConnection.StoredFilesMatch(target, stored);
        (AndroidImportOutcome? outcome, string? refusal) = AndroidImportRules.OutcomeOf(stored, unreadable, build, context.Replace, intact);
        AndroidTransferActions.Report(context, AndroidImportRules.CheckingStep, 1, 1);
        if (refusal is not null)
        {
            return ActionResult.Failure(ErrorCode.AndroidVersionExists, refusal);
        }
        if (outcome == AndroidImportOutcome.Unchanged)
        {
            return Imported(AndroidImportOutcome.Unchanged, target, stored!);
        }
        return context.Cancellation.IsCancellationRequested
            ? ActionResult.Failure(ErrorCode.Cancelled, AndroidImportRules.Cancelled)
            : Place(outcome!.Value, build, target, context);
    }

    // build.json written into the import folder, then one move into place (imported) or the replace sequence (completed, replaced, repaired).
    private static ActionResult Place(AndroidImportOutcome outcome, AndroidBuild build, string target, AndroidTransferActions.ImportContext context)
    {
        AndroidTransferActions.Report(context, AndroidImportRules.StoringStep, 0, 1);
        bool placed = AndroidFolderConnection.WriteBuild(context.ImportFolder, build)
            && (outcome == AndroidImportOutcome.Imported
                ? AndroidFolderConnection.MoveIntoPlace(context.ImportFolder, build.VersionCode)
                : AndroidFolderConnection.ReplaceInPlace(context.ImportFolder, build.VersionCode));
        if (!placed)
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(AndroidImportRules.StoreFailed, target, AndroidImportRules.SeeLog));
        }
        AndroidTransferActions.Report(context, AndroidImportRules.StoringStep, 1, 1);
        DataFolderConnection.AppendLogLine($"AndroidStoreActions.Import: {outcome.ToString().ToLowerInvariant()} {build.Package} {build.VersionName} ({build.VersionCode}) in {target}");
        return Imported(outcome, target, build);
    }

    private static ActionResult Imported(AndroidImportOutcome outcome, string folder, AndroidBuild build)
    {
        return ActionResult.Success(new Dictionary<string, object?> { [ImportKey] = new AndroidImportResult(outcome, folder, build) });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidActions.cs)
}
