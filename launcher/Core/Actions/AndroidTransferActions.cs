// FILE: launcher/Core/Actions/AndroidTransferActions.cs
// WHAT: The pieces every step of one Android import shares (BUILD_PROMPT 5.1.1), internal, no CLI command of its own: the import's context (folder, progress, cancel, free space, replace), its progress lines, the free-space check, the early "already imported with other files" check made as soon as the pairing is known (before the big copies), the streamed transfer loop with its throttled progress, the candidate of an APK or OBB file (an APK's manifest read), and the imported-file row. It calls no other Android action file, so the action files form no cycle.
// ROLE: Actions
// TALKS TO: launcher/Core/Rules/AndroidImportRules.cs, launcher/Core/Rules/AndroidManifestRules.cs, launcher/Core/Rules/AndroidPairingRules.cs, launcher/Core/Rules/ExpansionFileRules.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Connections/AndroidArchiveConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/AndroidCandidate.cs, launcher/Core/Shapes/AndroidManifestFacts.cs, launcher/Core/Shapes/AndroidPairing.cs, launcher/Core/Shapes/AndroidPlannedFile.cs, launcher/Core/Shapes/AndroidImportedFile.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/TransferOutcome.cs
// EDIT HERE: the temporary file prefix is the constant in SETUP; the sentences are in launcher/Core/Rules/AndroidImportRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AndroidTransferActions
{
    private const string TemporaryPrefix = "incoming-";

    // One running import: the android\.importing-<stamp>-<id>\ folder it fills, where its progress lines go, its cancel, how it reads the free space of
    // the data folder's drive (a test's own answer: the disk-full seam) and whether the caller allowed a replace. Made by AndroidStoreActions once the
    // lock is held; never serialized (the same habit as SaveWriteActions.SaveContext and PlayActions.PlayContext).
    internal sealed record ImportContext(string ImportFolder, IProgress<ProgressLine>? Progress, CancellationToken Cancellation, Func<long?> FreeBytes, bool Replace);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    internal static void Report(ImportContext context, string step, int done, int total)
    {
        context.Progress?.Report(new ProgressLine(step, done, total));
    }

    // DISK_FULL when the data folder's drive has less than every byte to copy plus the margin; null when it has room or the free space is unknown.
    internal static ActionResult? SpaceProblem(IEnumerable<long> sizes, ImportContext context)
    {
        long needed = AndroidImportRules.NeededBytes(sizes);
        long? free = context.FreeBytes();
        return free is long available && available < needed
            ? ActionResult.Failure(ErrorCode.DiskFull, string.Format(AndroidImportRules.DiskFull, AndroidFolderConnection.DriveName, AndroidImportRules.SizeText(available), AndroidImportRules.SizeText(needed)))
            : null;
    }

    // ANDROID_VERSION_EXISTS before the big copies, when the names and sizes of the planned files already prove they differ from the stored build of the
    // same version code (never with replace). The hash-based outcome after the copies stays the authority: this only refuses what it would refuse too.
    internal static ActionResult? EarlyRefusal(AndroidPairing pairing, ImportContext context)
    {
        AndroidManifestFacts facts = pairing.Base;
        AndroidBuild? stored = AndroidFolderConnection.ReadBuild(AndroidFolderConnection.BuildFolder(facts.VersionCode), out bool unreadable);
        var planned = pairing.Files.Select(file => new AndroidBuildFile(file.Role, file.StoredName, file.Candidate.Size, string.Empty)).ToList();
        string? refusal = AndroidImportRules.EarlyRefusal(stored, unreadable, facts, planned, context.Replace);
        return refusal is null ? null : ActionResult.Failure(ErrorCode.AndroidVersionExists, refusal);
    }

    // Transfers each item into the import folder under a temporary name (first index span.FirstIndex), reporting step lines in KiB over Before..Total.
    // A failed item stops the loop: CANCELLED, DISK_FULL, or failureCode with the item's problem. Returns each item's local path and outcome.
    internal static (IReadOnlyList<(AndroidCandidate Item, string Local, TransferOutcome Outcome)>? Done, ActionResult? Failure) Transfer(
        IReadOnlyList<AndroidCandidate> items, string step, (long Before, long Total, int FirstIndex) span, ErrorCode failureCode,
        Func<AndroidCandidate, string, Action<long>, TransferOutcome> transfer, ImportContext context)
    {
        var done = new List<(AndroidCandidate, string, TransferOutcome)>();
        long before = span.Before;
        long reported = before;
        Report(context, step, AndroidImportRules.Kibibytes(before), AndroidImportRules.Kibibytes(span.Total));
        foreach (AndroidCandidate item in items)
        {
            string local = AndroidFolderConnection.PathInside(context.ImportFolder, TemporaryPrefix + (span.FirstIndex + done.Count));
            long start = before;
            TransferOutcome outcome = transfer(item, local, bytes => reported = Throttled(context, step, reported, start + bytes, span.Total));
            if (FailureOf(outcome, item, failureCode) is ActionResult failure)
            {
                return (null, failure);
            }
            done.Add((item, local, outcome));
            before += outcome.Size;
        }
        if (reported != before)
        {
            Report(context, step, AndroidImportRules.Kibibytes(before), AndroidImportRules.Kibibytes(span.Total));
        }
        return (done, null);
    }

    private static long Throttled(ImportContext context, string step, long reported, long done, long total)
    {
        if (!AndroidImportRules.ShouldReport(reported, done, total))
        {
            return reported;
        }
        Report(context, step, AndroidImportRules.Kibibytes(done), AndroidImportRules.Kibibytes(total));
        return done;
    }

    private static ActionResult? FailureOf(TransferOutcome outcome, AndroidCandidate item, ErrorCode failureCode)
    {
        return outcome.Ok ? null
            : outcome.Cancelled ? ActionResult.Failure(ErrorCode.Cancelled, AndroidImportRules.Cancelled)
            : outcome.DiskFull ? ActionResult.Failure(ErrorCode.DiskFull, AndroidImportRules.DiskFilled)
            : failureCode == ErrorCode.AndroidSourceInvalid ? ActionResult.Failure(failureCode, string.Format(AndroidImportRules.DamagedEntry, item.SourceName, outcome.Problem))
            : ActionResult.Failure(failureCode, outcome.Problem ?? item.SourceName);
    }

    // An APK (by its name, or any file when asApk: the chosen file of the apk source) with its manifest facts or the problem, an OBB with its parsed
    // name, anything else as it is.
    internal static AndroidCandidate CandidateOf(string path, string name, long size, bool asApk = false)
    {
        if (!asApk && !AndroidPairingRules.IsApk(name))
        {
            return new AndroidCandidate(path, name, size, Expansion: AndroidPairingRules.IsObb(name) ? ExpansionFileRules.Parse(name) : null);
        }
        (byte[]? bytes, string? problem) = AndroidArchiveConnection.ReadManifestBytes(path, AndroidManifestRules.MaximumBytes);
        (AndroidManifestFacts? facts, string? unreadable) = bytes is null ? (null, problem) : AndroidManifestRules.Read(bytes);
        return new AndroidCandidate(path, name, size, facts, Problem: unreadable);
    }

    // One stored file of the build: its local copy and its build.json row (stored name, measured size and SHA-256).
    internal static AndroidImportedFile Imported(AndroidPlannedFile file, string local, TransferOutcome outcome)
    {
        return new AndroidImportedFile(local, new AndroidBuildFile(file.Role, file.StoredName, outcome.Size, outcome.Sha256!));
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidStoreActions.cs, launcher/Core/Actions/AndroidSourceActions.cs and launcher/Core/Actions/AndroidPhoneActions.cs)
}
