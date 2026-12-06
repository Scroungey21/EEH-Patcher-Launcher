// FILE: launcher/Core/Actions/PatchActions.cs
// WHAT: The Patch action group (BUILD_PROMPT 5.2, 7.4): patch-state hashes the live, original and helper DLLs, gathers the restoration folder's evidence and asks the state machine; PatcherLogPath finds the newest verify run's patcher.log for the Logs screen. Phase 1 is read only (Verify, Repair and Remove patch arrive in Phase 2).
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/BaselineEntry.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/VerifyRun.cs, launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Rules/FileCheckRules.cs, launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/RestorationFolderConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Actions/InstallActions.cs
// EDIT HERE: which hashes count as earlier builds is KnownBuilds; the proof itself is PatchStateRules.ProofProblem; which run is "the newest" is NewestRunName, the one place for it.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class PatchActions
{
    public const string PatchKey = "patch";
    private const int ShortHashLength = 8;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Detects the install (as detect does), then decides the patch state from hashes. Data: {"install": Install, "patch": PatchStatus}.
    public static ActionResult GetPatchState(string? path)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        PatchEvidence evidence = GatherEvidence(install);
        PatchStatus status = PatchStateRules.Decide(evidence, install.RestorationFolder is null ? PatchStateRules.NoRestorationFolder : null);
        DataFolderConnection.AppendLogLine(
            $"PatchActions.GetPatchState: {status.State}, live {Short(status.LiveSha256)}, original {Short(status.OriginalSha256)}, " +
            $"staged {Short(evidence.StagedSha256)}, helper {Short(status.HelperSha256)}, staged helper {Short(evidence.StagedHelperSha256)}, newest run {evidence.NewestRun?.Name ?? "none"}");
        return ActionResult.Success(new Dictionary<string, object?> { [InstallActions.InstallKey] = install, [PatchKey] = status });
    }

    // The patcher.log of the newest verify run of the install's restoration folder; null when there is none (a plain install, no run yet).
    public static string? PatcherLogPath(string? installFolder)
    {
        string? restoration = installFolder is null ? null : GameFolderConnection.RestorationFolder(installFolder);
        string? run = restoration is null ? null : NewestRunName(restoration);
        return run is null ? null : RestorationFolderConnection.PatcherLogPath(restoration!, run);
    }

    private static string? NewestRunName(string restoration)
    {
        return PatchStateRules.NewestVerifyRun(RestorationFolderConnection.VerifyRunNames(restoration), DateTime.Now);
    }

    private static PatchEvidence GatherEvidence(Install install)
    {
        string? live = GameFolderConnection.Sha256OfGameFile(install.Folder, GameFolderConnection.LiveAssemblyPath);
        string? original = GameFolderConnection.Sha256OfGameFile(install.Folder, GameFolderConnection.OriginalAssemblyPath);
        string? helper = GameFolderConnection.Sha256OfGameFile(install.Folder, GameFolderConnection.HelperPath);
        string? restoration = install.RestorationFolder;
        if (restoration is null)
        {
            return new PatchEvidence(live, original, helper, null, null, []);
        }
        (DateTimeOffset? stagedWritten, DateTimeOffset? reportWritten) = RestorationFolderConnection.StagedWrittenUtc(restoration);
        return new PatchEvidence(
            live, original, helper, RestorationFolderConnection.StagedDllHash(restoration), NewestRun(restoration), KnownBuilds(restoration),
            RestorationFolderConnection.StagedHelperHash(restoration), stagedWritten, reportWritten);
    }

    // Assembly-CSharp.dll hashes of the newest baseline manifest and of every deploy backup (a broken baseline is skipped here; check-files reports it).
    private static IReadOnlyList<string> KnownBuilds(string restoration)
    {
        var known = new List<string>(RestorationFolderConnection.DeployBackupDllHashes(restoration));
        string? baseline = FileCheckRules.NewestBaseline(RestorationFolderConnection.BaselineFolderNames(restoration), DateTime.Now);
        IReadOnlyList<BaselineEntry?>? entries = baseline is null ? null : RestorationFolderConnection.ReadBaseline(restoration, baseline);
        string? baselineHash = entries?.FirstOrDefault(entry =>
            string.Equals(entry?.Path, GameFolderConnection.LiveAssemblyPath, StringComparison.OrdinalIgnoreCase))?.Sha256;
        if (!string.IsNullOrEmpty(baselineHash))
        {
            known.Add(baselineHash.ToUpperInvariant());
        }
        return known;
    }

    // The newest runs\*_verify_build folder as read, or null when there is none.
    private static VerifyRun? NewestRun(string restoration)
    {
        string? name = NewestRunName(restoration);
        if (name is null)
        {
            return null;
        }
        IReadOnlyList<string>? statuses = RestorationFolderConnection.ReadReportStatuses(restoration, name);
        return new VerifyRun(
            name,
            RestorationFolderConnection.ReadVerifyRunChecks(restoration, name),
            statuses is null ? null : PatchStateRules.CountPatches(statuses),
            RestorationFolderConnection.ReadReportSourceSha256(restoration, name),
            RestorationFolderConnection.ReportMatchesStaging(restoration, name),
            RestorationFolderConnection.PatcherLogPath(restoration, name),
            RestorationFolderConnection.ResultWrittenUtc(restoration, name));
    }

    private static string Short(string? hash)
    {
        return hash is null ? "none" : hash[..Math.Min(ShortHashLength, hash.Length)];
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs, by the app's stage, and PatcherLogPath by launcher/Core/Actions/LogsActions.cs)
}
