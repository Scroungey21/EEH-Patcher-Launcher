// FILE: launcher/Core/Actions/ReshadeDownloadActions.cs
// WHAT: The network side of the optional ReShade add-on (2026-12-13), internal with no CLI command of its own: the newest release (the reshade.me page's ReShade_Setup_<version>.exe and the crosire/reshade-shaders slim commit from GitHub, kept in reshade\latest.json), and the downloads into a work folder: the official setup exe (at most 64 MiB, its appended ZIP found and ReShade32.dll taken out as d3d9.dll), the slim branch ZIP (at most 32 MiB, only Shaders/ and Textures/ taken), and the minimal ReShade.ini. Every download is hashed while it is written; every address and redirect passes the repository rule (https only, http only on this computer, no https to http). Nothing here touches the game folder.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ReshadeDownload.cs, launcher/Core/Shapes/ReshadeFile.cs, launcher/Core/Shapes/ReshadeRelease.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Rules/ReshadePackageRules.cs, launcher/Core/Rules/ReshadeReleaseRules.cs, launcher/Core/Rules/ZipArchiveRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/RepositoryConnection.cs, launcher/Core/Connections/ReshadeSourceConnection.cs, launcher/Core/Connections/ReshadeStoreConnection.cs, launcher/Core/Connections/ZipArchiveConnection.cs
// EDIT HERE: the progress steps and the sentences are the constants in SETUP; the limits and the addresses are ReshadeReleaseRules and ReshadeSourceConnection.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class ReshadeDownloadActions
{
    public const string CheckingStep = "checking";
    public const string DownloadingStep = "downloading";
    public const string ExtractingStep = "extracting";
    private const long ProgressBytes = 1024 * 1024;
    private const string SetupFile = "setup.exe";
    private const string ArchiveFile = "setup.zip";
    private const string ShadersFile = "shaders.zip";
    private const string DllFile = "d3d9.dll";
    private const string SettingsFile = "ReShade.ini";
    private const string ShaderPrefix = "shader-";
    private const string Ending = "Nothing was changed in the game folder.";
    private const string TooLargeMessage = "{0} sent more than {1} bytes, which the launcher refuses. " + Ending;
    private const string UnreachableMessage = "{0} " + Ending;
    private const string StoppedMessage = "The download was stopped. " + Ending;
    private const string DiskFullMessage = "The disk of the launcher's data folder filled up during the download. " + Ending;
    private const string NoArchiveMessage = "The ReShade setup from {0} holds no ZIP archive, so ReShade32.dll could not be taken out. " + Ending;
    private const string NoDllMessage = "The ReShade setup from {0} holds no usable ReShade32.dll (none, encrypted, or larger than 32 MiB). " + Ending;
    private const string ShadersSizeMessage = "The shaders ZIP from {0} would unpack to more than {1} files or {2} MiB, which the launcher refuses. " + Ending;
    private const string SharedPathMessage = "The shaders ZIP from {0} holds {1} more than once (two top folders). " + Ending;
    private const string NoShadersMessage = "The shaders ZIP from {0} holds no Shaders folder. " + Ending;
    private const string ArchiveMessage = "The archive {0} could not be read: {1}. " + Ending;
    private const string WorkMessage = "The launcher could not write in its work folder {0}. " + Ending;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The newest release: the page's highest ReShade_Setup_<version>.exe and the slim branch's commit, now, kept in reshade\latest.json (logged when it
    // cannot be kept). RESHADE_UNREACHABLE, RESHADE_PACKAGE_INVALID or CANCELLED otherwise.
    internal static (ReshadeRelease? Release, ActionResult? Failure) FetchRelease(IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        progress?.Report(new ProgressLine(CheckingStep, 0, 2));
        (byte[]? page, ActionResult? pageFailure) = Fetch(ReshadeSourceConnection.PageAddress, ReshadeReleaseRules.PageLimitBytes, cancellation);
        (string? version, string? noVersion) = page is null ? (null, null) : ReshadeReleaseRules.VersionOfPage(page);
        if (version is null)
        {
            return (null, pageFailure ?? ActionResult.Failure(ErrorCode.ReshadePackageInvalid, noVersion!));
        }
        progress?.Report(new ProgressLine(CheckingStep, 1, 2));
        (byte[]? branch, ActionResult? branchFailure) = Fetch(ReshadeSourceConnection.BranchAddress, ReshadeReleaseRules.BranchLimitBytes, cancellation);
        (string? commit, string? noCommit) = branch is null ? (null, null) : ReshadeReleaseRules.CommitOfBranch(branch);
        if (commit is null)
        {
            return (null, branchFailure ?? ActionResult.Failure(ErrorCode.ReshadePackageInvalid, noCommit!));
        }
        progress?.Report(new ProgressLine(CheckingStep, 2, 2));
        var release = new ReshadeRelease(version, commit, DateTimeOffset.UtcNow);
        bool kept = ReshadeStoreConnection.WriteLatest(release);
        DataFolderConnection.AppendLogLine($"ReshadeDownloadActions.FetchRelease: ReShade {version}, shaders {commit}{(kept ? "" : " (latest.json not written)")}");
        return (release, null);
    }

    // One small read (a page or JSON) with its limit: the bytes, or RESHADE_UNREACHABLE (more than the limit counts) or CANCELLED.
    private static (byte[]? Bytes, ActionResult? Failure) Fetch(Uri address, int limit, CancellationToken cancellation)
    {
        (byte[]? bytes, _, string? problem) = RepositoryConnection.FetchIndex(address, limit + 1, ReshadeReleaseRules.RedirectProblem, cancellation, null, ReshadeReleaseRules.LocationProblem);
        if (cancellation.IsCancellationRequested)
        {
            return (null, ActionResult.Failure(ErrorCode.Cancelled, StoppedMessage));
        }
        return bytes is null ? (null, ActionResult.Failure(ErrorCode.ReshadeUnreachable, string.Format(UnreachableMessage, problem)))
            : bytes.Length > limit ? (null, ActionResult.Failure(ErrorCode.ReshadeUnreachable, string.Format(TooLargeMessage, address.AbsoluteUri, limit)))
            : (bytes, null);
    }

    // Both downloads unpacked into work: the DLL, the minimal ReShade.ini and the shaders, each hashed; or the refusal (nothing in the game touched).
    internal static (ReshadeDownload? Download, ActionResult? Failure) Download(string work, ReshadeRelease release, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        Uri setup = ReshadeSourceConnection.SetupAddress(ReshadeReleaseRules.SetupFileName(release.Version));
        (TransferOutcome? setupOutcome, ActionResult? setupFailure) = Save(setup, ReshadeReleaseRules.SetupLimitBytes, ReshadeStoreConnection.WorkFile(work, SetupFile), progress, cancellation);
        (ReshadeFile? dll, ActionResult? dllFailure) = setupOutcome is null ? (null, setupFailure) : TakeDll(work, setup, cancellation);
        if (dll is null)
        {
            return (null, dllFailure);
        }
        Uri shaders = ReshadeSourceConnection.ArchiveAddress;
        (TransferOutcome? shadersOutcome, ActionResult? shadersFailure) = Save(shaders, ReshadeReleaseRules.ShadersLimitBytes, ReshadeStoreConnection.WorkFile(work, ShadersFile), progress, cancellation);
        (IReadOnlyList<(ReshadeFile Wanted, string Source)>? files, ActionResult? filesFailure) = shadersOutcome is null ? (null, shadersFailure) : TakeShaders(work, shaders, progress, cancellation);
        (ReshadeFile? settings, string? settingsSource) = files is null ? (null, null) : WriteSettings(work);
        if (files is null || settings is null)
        {
            return (null, filesFailure ?? ActionResult.Failure(ErrorCode.Internal, string.Format(WorkMessage, work)));
        }
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ReshadePackageRules.DllPath] = ReshadeStoreConnection.WorkFile(work, DllFile), [ReshadePackageRules.SettingsPath] = settingsSource!,
        };
        files.ToList().ForEach(pair => sources[pair.Wanted.Path] = pair.Source);
        IReadOnlyList<ReshadeFile> wanted = [dll, settings, .. files.Select(pair => pair.Wanted)];
        return (new ReshadeDownload(setup.AbsoluteUri, setupOutcome!.Sha256!, shaders.AbsoluteUri, shadersOutcome!.Sha256!, wanted, sources), null);
    }

    // One download streamed into a work file (at most limit + 1 bytes read), hashed; or RESHADE_UNREACHABLE, DISK_FULL or CANCELLED.
    private static (TransferOutcome? Outcome, ActionResult? Failure) Save(Uri address, long limit, string destination, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        TransferOutcome outcome = RepositoryConnection.Download(address, limit + 1, destination, ReshadeReleaseRules.RedirectProblem, Reporter(limit, progress), cancellation,
            ReshadeReleaseRules.LocationProblem);
        ActionResult? failure = outcome.Cancelled ? ActionResult.Failure(ErrorCode.Cancelled, StoppedMessage)
            : outcome.DiskFull ? ActionResult.Failure(ErrorCode.DiskFull, DiskFullMessage)
            : !outcome.Ok ? ActionResult.Failure(ErrorCode.ReshadeUnreachable, string.Format(UnreachableMessage, outcome.Problem))
            : outcome.Size > limit ? ActionResult.Failure(ErrorCode.ReshadeUnreachable, string.Format(TooLargeMessage, address.AbsoluteUri, limit))
            : null;
        return failure is null ? (outcome, null) : (null, failure);
    }

    // The "downloading" lines in KiB of the limit (the real size is not known before the end): the first at 0, then one per MiB received.
    private static Action<long>? Reporter(long limit, IProgress<ProgressLine>? progress)
    {
        if (progress is null)
        {
            return null;
        }
        int total = (int)Math.Min(int.MaxValue, (limit + 1023) / 1024);
        long reported = 0;
        progress.Report(new ProgressLine(DownloadingStep, 0, total));
        return received =>
        {
            if (received / ProgressBytes != reported / ProgressBytes)
            {
                reported = received;
                progress.Report(new ProgressLine(DownloadingStep, (int)Math.Min(total, received / 1024), total));
            }
        };
    }

    // The setup's appended ZIP written out (from its first local-file signature) and ReShade32.dll extracted from it as the work file d3d9.dll.
    private static (ReshadeFile? File, ActionResult? Failure) TakeDll(string work, Uri setup, CancellationToken cancellation)
    {
        byte[]? bytes = ReshadeStoreConnection.ReadBounded(ReshadeStoreConnection.WorkFile(work, SetupFile), ReshadeReleaseRules.SetupLimitBytes);
        int? start = bytes is null ? null : ReshadePackageRules.ArchiveStartOf(bytes);
        string archive = ReshadeStoreConnection.WorkFile(work, ArchiveFile);
        if (start is null || !ReshadeStoreConnection.WriteBytes(archive, bytes.AsSpan(start.Value)))
        {
            return (null, ActionResult.Failure(ErrorCode.ReshadePackageInvalid, string.Format(NoArchiveMessage, setup.AbsoluteUri)));
        }
        (IReadOnlyList<ArchiveEntry>? entries, string? problem) = ZipArchiveConnection.ListEntries(archive);
        ArchiveEntry? entry = entries?.FirstOrDefault(item => item.Name == ReshadePackageRules.DllEntryName);
        if (entry is null || entry.Encrypted || ZipArchiveRules.SizeProblem(entry) is not null || entry.Length > ReshadeReleaseRules.DllLimitBytes)
        {
            return (null, ActionResult.Failure(ErrorCode.ReshadePackageInvalid, entries is null ? string.Format(ArchiveMessage, setup.AbsoluteUri, problem) : string.Format(NoDllMessage, setup.AbsoluteUri)));
        }
        TransferOutcome outcome = ZipArchiveConnection.ExtractEntry(archive, entry.Name, ReshadeStoreConnection.WorkFile(work, DllFile), null, cancellation);
        return outcome.Ok ? (new ReshadeFile(ReshadePackageRules.DllPath, outcome.Sha256!, outcome.Size), null) : (null, Extraction(outcome, setup));
    }

    private static ActionResult Extraction(TransferOutcome outcome, Uri source) => outcome.Cancelled ? ActionResult.Failure(ErrorCode.Cancelled, StoppedMessage)
        : outcome.DiskFull ? ActionResult.Failure(ErrorCode.DiskFull, DiskFullMessage)
        : ActionResult.Failure(ErrorCode.ReshadePackageInvalid, string.Format(ArchiveMessage, source.AbsoluteUri, outcome.Problem));

    // The shaders ZIP checked as a whole (names, duplicates, count), then its Shaders/ and Textures/ files (under the top folder) extracted and hashed.
    private static (IReadOnlyList<(ReshadeFile Wanted, string Source)>? Files, ActionResult? Failure) TakeShaders(string work, Uri source, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        string archive = ReshadeStoreConnection.WorkFile(work, ShadersFile);
        (IReadOnlyList<ArchiveEntry>? entries, string? problem) = ZipArchiveConnection.ListEntries(archive);
        string? refused = entries is null ? string.Format(ArchiveMessage, source.AbsoluteUri, problem) : ZipArchiveRules.ArchiveProblem(ShadersFile, entries, Ending);
        IReadOnlyList<(ArchiveEntry Entry, string GamePath)> chosen = entries is null ? [] : entries.Select(entry => (entry, ReshadePackageRules.ShaderPathOf(entry.Name)))
            .Where(pair => pair.Item2 is not null).Select(pair => (pair.entry, pair.Item2!)).ToList();
        refused ??= ZipArchiveRules.ExtractionProblem(ShadersFile, chosen.Select(pair => pair.Entry).ToList(), Ending) ?? ShadersProblem(chosen, source);
        if (refused is not null)
        {
            return (null, ActionResult.Failure(ErrorCode.ReshadePackageInvalid, refused));
        }
        var files = new List<(ReshadeFile Wanted, string Source)>();
        for (int index = 0; index < chosen.Count; index++)
        {
            progress?.Report(new ProgressLine(ExtractingStep, index, chosen.Count));
            string destination = ReshadeStoreConnection.WorkFile(work, ShaderPrefix + index);
            TransferOutcome outcome = ZipArchiveConnection.ExtractEntry(archive, chosen[index].Entry.Name, destination, null, cancellation);
            if (!outcome.Ok)
            {
                return (null, Extraction(outcome, source));
            }
            files.Add((new ReshadeFile(chosen[index].GamePath, outcome.Sha256!, outcome.Size), destination));
        }
        return (files, null);
    }

    // The chosen shader files as a set: at most 4000 files and 128 MiB unpacked, no game path twice, and at least one under Shaders/; or the sentence.
    private static string? ShadersProblem(IReadOnlyList<(ArchiveEntry Entry, string GamePath)> chosen, Uri source)
    {
        long total = chosen.Sum(pair => Math.Max(0, pair.Entry.Length));
        string? shared = ReshadePackageRules.SharedGamePath(chosen.Select(pair => pair.GamePath));
        return chosen.Count > ReshadeReleaseRules.ShaderFilesLimit || total > ReshadeReleaseRules.ShaderFilesLimitBytes
                ? string.Format(ShadersSizeMessage, source.AbsoluteUri, ReshadeReleaseRules.ShaderFilesLimit, ReshadeReleaseRules.ShaderFilesLimitBytes / (1024 * 1024))
            : shared is not null ? string.Format(SharedPathMessage, source.AbsoluteUri, shared)
            : chosen.Any(pair => pair.GamePath.StartsWith(ReshadePackageRules.ShadersFolder + "/Shaders/", StringComparison.OrdinalIgnoreCase)) ? null : string.Format(NoShadersMessage, source.AbsoluteUri);
    }

    // The minimal ReShade.ini as a work file, hashed; (null, null) when it cannot be written.
    private static (ReshadeFile? File, string? Source) WriteSettings(string work)
    {
        string path = ReshadeStoreConnection.WorkFile(work, SettingsFile);
        byte[] bytes = Encoding.UTF8.GetBytes(ReshadePackageRules.SettingsContent());
        string? sha256 = ReshadeStoreConnection.WriteBytes(path, bytes) ? FileSystemConnection.Sha256OfFile(path) : null;
        return sha256 is null ? (null, null) : (new ReshadeFile(ReshadePackageRules.SettingsPath, sha256, bytes.Length), path);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ReshadeInstallActions.cs and launcher/Core/Actions/ReshadeActions.cs)
}
