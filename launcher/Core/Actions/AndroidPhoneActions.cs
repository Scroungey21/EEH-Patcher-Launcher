// FILE: launcher/Core/Actions/AndroidPhoneActions.cs
// WHAT: The phone source of an Android import (BUILD_PROMPT 5.1 source 5), internal, no CLI command of its own: adb.exe found and checked with "adb version", the phone chosen from "adb devices -l", "pm path" for the game's APKs, "stat" for their sizes (an absurd size refused), "ls" of the OBB folder, the free space checked, every APK pulled into the import folder with polled progress and its size checked, the manifests read from the copies, the pairing, the early "already imported" check, then the chosen OBBs pulled. Only read-only adb commands run; AndroidStoreActions does the rest.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AndroidTransferActions.cs, launcher/Core/Rules/AndroidDebugBridgeRules.cs, launcher/Core/Rules/AndroidImportRules.cs, launcher/Core/Rules/AndroidPairingRules.cs, launcher/Core/Rules/ExpansionFileRules.cs, launcher/Core/Connections/AndroidDebugBridgeConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidFill.cs, launcher/Core/Shapes/AndroidCandidate.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDebugBridgeRun.cs, launcher/Core/Shapes/AndroidPairing.cs, launcher/Core/Shapes/AndroidPlannedFile.cs, launcher/Core/Shapes/AndroidImportedFile.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidSource.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs, launcher/Core/Shapes/TransferOutcome.cs
// EDIT HERE: the commands, their labels in sentences, the timeouts and the sentences are in launcher/Core/Rules/AndroidDebugBridgeRules.cs; never add a command that writes to the phone.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AndroidPhoneActions
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The first adb.exe that answers "adb version" in the search order (a given argument alone; else PATH, then settings.json adbPath), as an SdkTool row.
    internal static SdkTool FindAdb(string? argument)
    {
        string? settingsPath = argument is null ? DataFolderConnection.ReadSettings().AdbPath : null;
        foreach ((string path, SdkToolOrigin origin) in AndroidDebugBridgeConnection.Candidates(argument, settingsPath, AndroidDebugBridgeRules.ProgramName))
        {
            AndroidDebugBridgeRun run = AndroidDebugBridgeConnection.Run(path, AndroidDebugBridgeRules.VersionArguments(), AndroidDebugBridgeRules.VersionTimeout, CancellationToken.None);
            if (run.ExitCode == 0 && AndroidDebugBridgeRules.IsVersionLine(run.Output))
            {
                return new SdkTool(AndroidDebugBridgeRules.ToolId, AndroidDebugBridgeRules.ToolName, true, path, AndroidDebugBridgeRules.FirstLine(run.Output), origin);
            }
        }
        return new SdkTool(AndroidDebugBridgeRules.ToolId, AndroidDebugBridgeRules.ToolName, false);
    }

    // "adb devices -l" parsed; ADB_FAILED when adb did not answer.
    internal static (IReadOnlyList<AndroidDevice>? Devices, ActionResult? Failure) ListDevices(string adb, CancellationToken cancellation)
    {
        IReadOnlyList<string> arguments = AndroidDebugBridgeRules.DevicesArguments();
        AndroidDebugBridgeRun run = AndroidDebugBridgeConnection.Run(adb, arguments, AndroidDebugBridgeRules.DevicesTimeout, cancellation);
        return Answered(run) ? (AndroidDebugBridgeRules.Devices(run.Output), null) : (null, Failed(arguments, run, AndroidDebugBridgeRules.DevicesTimeout));
    }

    // The adb source step: the phone, its APKs and OBB folder, the pulls and the pairing.
    internal static (AndroidFill? Fill, ActionResult? Failure) Fill(AndroidImportArguments arguments, AndroidTransferActions.ImportContext context)
    {
        SdkTool adb = FindAdb(arguments.Adb);
        if (!adb.Found)
        {
            return (null, ActionResult.Failure(ErrorCode.AdbNotFound, AndroidDebugBridgeRules.NotFound));
        }
        AndroidTransferActions.Report(context, AndroidImportRules.ReadingStep, 0, 1);
        var phone = ChoosePhone(adb.Path!, arguments.Serial, context.Cancellation);
        if (phone.Device is not AndroidDevice device)
        {
            return (null, phone.Failure);
        }
        var remote = RemoteFiles(adb.Path!, device, context.Cancellation);
        if (remote.Failure is not null)
        {
            return (null, remote.Failure);
        }
        AndroidTransferActions.Report(context, AndroidImportRules.ReadingStep, 1, 1);
        List<long> sizes = remote.Apks.Concat(remote.Obbs).Select(item => item.Size).ToList();
        if (AndroidTransferActions.SpaceProblem(sizes, context) is ActionResult full)
        {
            return (null, full);
        }
        return PullAll(adb.Path!, device, remote, sizes.Sum(), context);
    }

    // The phone named by serial, or the only one; the ADB_* refusal otherwise.
    private static (AndroidDevice? Device, ActionResult? Failure) ChoosePhone(string adb, string? serial, CancellationToken cancellation)
    {
        var listed = ListDevices(adb, cancellation);
        if (listed.Devices is null)
        {
            return (null, listed.Failure);
        }
        (AndroidDevice? device, ErrorCode? code, string? problem) = AndroidDebugBridgeRules.Choose(listed.Devices, serial);
        return device is null ? (null, ActionResult.Failure(code!.Value, problem!)) : (device, null);
    }

    // The game's APKs (pm path) and the OBB folder's files (ls), each of the game's with its size (stat); names that are not the game's OBBs come along
    // with size 0 to be named in files_ignored.
    private static (IReadOnlyList<AndroidCandidate> Apks, IReadOnlyList<AndroidCandidate> Obbs, string? Unreadable, ActionResult? Failure) RemoteFiles(string adb, AndroidDevice device, CancellationToken cancellation)
    {
        IReadOnlyList<string> packageArguments = AndroidDebugBridgeRules.PackageArguments(device.Serial, AndroidPairingRules.GamePackage);
        AndroidDebugBridgeRun listed = Shell(adb, packageArguments, AndroidDebugBridgeRules.PackageTimeout, cancellation);
        IReadOnlyList<string> paths = AndroidDebugBridgeRules.PackagePaths(listed.Output);
        ActionResult? refused = !listed.Started || listed.TimedOut || listed.Cancelled ? Failed(packageArguments, listed, AndroidDebugBridgeRules.PackageTimeout)
            : paths.Count == 0 ? ActionResult.Failure(ErrorCode.AdbPackageNotInstalled, AndroidDebugBridgeRules.NotInstalledOn(device))
            : null;
        if (refused is not null)
        {
            return ([], [], null, refused);
        }
        var apks = Sized(adb, device, paths.Select(path => new AndroidCandidate(path, AndroidImportRules.NameOf(path), 0)).ToList(), cancellation);
        IReadOnlyList<string> listArguments = AndroidDebugBridgeRules.ListArguments(device.Serial);
        AndroidDebugBridgeRun folder = Shell(adb, listArguments, AndroidDebugBridgeRules.ShellTimeout, cancellation);
        if (apks.Failure is not null || !folder.Started || folder.TimedOut || folder.Cancelled)
        {
            return ([], [], null, apks.Failure ?? Failed(listArguments, folder, AndroidDebugBridgeRules.ShellTimeout));
        }
        (IReadOnlyList<string> names, _, string? unreadable) = AndroidDebugBridgeRules.ObbListing(folder.Output, folder.Error, folder.ExitCode);
        List<AndroidCandidate> listedObbs = names.Select(name => new AndroidCandidate(AndroidDebugBridgeRules.ObbFolder + name, name, 0, Expansion: ExpansionFileRules.Parse(name))).ToList();
        var game = Sized(adb, device, listedObbs.Where(IsGameObb).ToList(), cancellation);
        List<AndroidCandidate> obbs = [.. game.Items, .. listedObbs.Where(item => !IsGameObb(item))];
        return (apks.Items, obbs, unreadable, game.Failure);
    }

    private static bool IsGameObb(AndroidCandidate item) => item.Expansion?.Package == AndroidPairingRules.GamePackage && AndroidDebugBridgeRules.Quoted(item.Source) is not null;

    // Each remote file with the size "stat -c %s" gives; ADB_FAILED for a path that cannot be quoted, a size adb does not give, or an absurd size.
    private static (IReadOnlyList<AndroidCandidate> Items, ActionResult? Failure) Sized(string adb, AndroidDevice device, IReadOnlyList<AndroidCandidate> items, CancellationToken cancellation)
    {
        var sized = new List<AndroidCandidate>();
        foreach (AndroidCandidate item in items)
        {
            string? quoted = AndroidDebugBridgeRules.Quoted(item.Source);
            if (quoted is null)
            {
                return ([], ActionResult.Failure(ErrorCode.AdbFailed, AndroidDebugBridgeRules.UnquotableSentence(item.Source)));
            }
            IReadOnlyList<string> arguments = AndroidDebugBridgeRules.SizeArguments(device.Serial, quoted);
            AndroidDebugBridgeRun run = Shell(adb, arguments, AndroidDebugBridgeRules.ShellTimeout, cancellation);
            long? size = Answered(run) ? AndroidDebugBridgeRules.Size(run.Output) : null;
            string? absurd = size is long reported ? AndroidDebugBridgeRules.SizeProblem(arguments, reported) : null;
            if (size is null || absurd is not null)
            {
                return ([], absurd is not null ? ActionResult.Failure(ErrorCode.AdbFailed, absurd) : Failed(arguments, run, AndroidDebugBridgeRules.ShellTimeout));
            }
            sized.Add(item with { Size = size.Value });
        }
        return (sized, null);
    }

    // The APKs pulled and read, the pairing (strict APKs, lenient OBBs), the early check, then the chosen OBBs pulled; progress "pulling" over every byte.
    private static (AndroidFill? Fill, ActionResult? Failure) PullAll(string adb, AndroidDevice device,
        (IReadOnlyList<AndroidCandidate> Apks, IReadOnlyList<AndroidCandidate> Obbs, string? Unreadable, ActionResult? Failure) remote, long total, AndroidTransferActions.ImportContext context)
    {
        var pulledApks = AndroidTransferActions.Transfer(remote.Apks, AndroidImportRules.PullingStep, (0, total, 0), ErrorCode.AdbFailed, Puller(adb, device, context), context);
        if (pulledApks.Done is null)
        {
            return (null, pulledApks.Failure);
        }
        var outcomes = pulledApks.Done.ToDictionary(item => item.Local, item => item.Outcome, StringComparer.Ordinal);
        List<AndroidCandidate> copies = pulledApks.Done.Select(item => AndroidTransferActions.CandidateOf(item.Local, item.Item.SourceName, item.Outcome.Size)).ToList();
        var paired = AndroidPairingRules.ForPhone(copies, remote.Obbs, remote.Unreadable);
        if (paired.Pairing is not AndroidPairing pairing)
        {
            return (null, ActionResult.Failure(paired.Code!.Value, paired.Problem!));
        }
        if (AndroidTransferActions.EarlyRefusal(pairing, context) is ActionResult refused)
        {
            return (null, refused);
        }
        List<AndroidPlannedFile> plannedObbs = pairing.Files.Where(file => file.Role is AndroidFileRole.MainObb or AndroidFileRole.PatchObb).ToList();
        var span = (remote.Apks.Sum(item => item.Size), total, remote.Apks.Count);
        var pulledObbs = AndroidTransferActions.Transfer(plannedObbs.Select(file => file.Candidate).ToList(), AndroidImportRules.PullingStep, span, ErrorCode.AdbFailed, Puller(adb, device, context), context);
        if (pulledObbs.Done is null)
        {
            return (null, pulledObbs.Failure);
        }
        List<AndroidImportedFile> files = pairing.Files.Where(file => !plannedObbs.Contains(file)).Select(file => AndroidTransferActions.Imported(file, file.Candidate.Source, outcomes[file.Candidate.Source])).ToList();
        files.AddRange(plannedObbs.Zip(pulledObbs.Done, (file, done) => AndroidTransferActions.Imported(file, done.Local, done.Outcome)));
        return (new AndroidFill(pairing, files, new AndroidSource(AndroidSourceKind.Adb, AndroidImportRules.DescriptionOf(AndroidSourceKind.Adb, [], null, device.Model))), null);
    }

    // One pull into the import folder: polled progress, then the size the phone reported checked and the copy hashed.
    private static Func<AndroidCandidate, string, Action<long>, TransferOutcome> Puller(string adb, AndroidDevice device, AndroidTransferActions.ImportContext context)
    {
        return (item, local, progress) =>
        {
            TimeSpan timeout = AndroidDebugBridgeRules.PullTimeout(item.Size);
            IReadOnlyList<string> arguments = AndroidDebugBridgeRules.PullArguments(device.Serial, item.Source, local);
            AndroidDebugBridgeRun run = AndroidDebugBridgeConnection.Pull(adb, arguments, local, timeout, progress, context.Cancellation);
            long size = FileSystemConnection.SizeOf(local) ?? 0;
            string? sha256 = Answered(run) && size == item.Size ? FileSystemConnection.Sha256OfFile(local) : null;
            return run.Cancelled ? new TransferOutcome(false, size, null, Cancelled: true)
                : !Answered(run) ? new TransferOutcome(false, size, null, Problem: AndroidDebugBridgeRules.FailedSentence(AndroidDebugBridgeRules.Label(arguments), run, timeout))
                : size != item.Size ? new TransferOutcome(false, size, null, Problem: AndroidDebugBridgeRules.SizeSentence(item.Source, size, item.Size))
                : sha256 is null ? new TransferOutcome(false, size, null, Problem: AndroidDebugBridgeRules.UnreadableCopySentence(item.Source))
                : new TransferOutcome(true, size, sha256);
        };
    }

    private static AndroidDebugBridgeRun Shell(string adb, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellation)
    {
        return AndroidDebugBridgeConnection.Run(adb, arguments, timeout, cancellation);
    }

    private static bool Answered(AndroidDebugBridgeRun run) => run.Started && !run.TimedOut && !run.Cancelled && run.ExitCode == 0;

    private static ActionResult Failed(IReadOnlyList<string> arguments, AndroidDebugBridgeRun run, TimeSpan timeout)
    {
        return run.Cancelled ? ActionResult.Failure(ErrorCode.Cancelled, AndroidImportRules.Cancelled)
            : ActionResult.Failure(ErrorCode.AdbFailed, AndroidDebugBridgeRules.FailedSentence(AndroidDebugBridgeRules.Label(arguments), run, timeout));
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidStoreActions.cs, and FindAdb and ListDevices by launcher/Core/Actions/AndroidActions.cs and launcher/Core/Actions/ToolsActions.cs)
}
