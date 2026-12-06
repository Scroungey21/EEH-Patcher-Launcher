// FILE: launcher/Core/Actions/PatchEvidenceActions.cs
// WHAT: Gathers everything the patch-state rules read (BUILD_PROMPT 7.4), internal with no CLI command of its own: the hashes of the three game DLLs, the restoration folder's staged build, newest verify run, baseline and deploy backups (only those that open as the assembly they are named for count as known builds), the data folder's verify records, the shipped patcher and helper, and a left-over journal of this install.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/BaselineEntry.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchVerifyRecord.cs, launcher/Core/Shapes/VerifyRun.cs, launcher/Core/Rules/BackupRules.cs, launcher/Core/Rules/FileCheckRules.cs, launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/IlPatcherConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Connections/RestorationFolderConnection.cs
// EDIT HERE: which hashes count as earlier builds is KnownBuilds; the state table itself is launcher/Core/Rules/PatchStateRules.cs Decide. Split from launcher/Core/Actions/PatchActions.cs so neither file passes 400 lines.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class PatchEvidenceActions
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Everything the state rules read, plus the sentence that replaces the Phase 1 proof when there is no restoration folder. The launcher's own backups
    // add no known build: what was live before a repair may be any DLL, so it is judged by its hash and the records like any other.
    internal static (PatchEvidence Evidence, string? ProofOverride) EvidenceOf(Install install)
    {
        PatchEvidence evidence = GatherEvidence(install);
        IReadOnlyList<PatchVerifyRecord> records = PatchFolderConnection.ReadVerifyRecords()
            .Where(record => string.Equals(record.OriginalSha256, evidence.OriginalSha256, StringComparison.OrdinalIgnoreCase))
            .ToList();
        evidence = evidence with
        {
            VerifyRecords = records,
            ShippedPatcherSha256 = IlPatcherConnection.PatcherIdentity(IlPatcherConnection.ShippedPatcherPath),
            ShippedHelperSha256 = FileSystemConnection.Sha256OfFile(IlPatcherConnection.ShippedHelperPath),
            Journal = InterruptedJournal(install),
        };
        return (evidence, install.RestorationFolder is null ? PatchStateRules.NoRestorationFolder : null);
    }

    // The journal of an operation on this install that did not finish: one exists and no operation holds the lock (a held lock means it is still running).
    private static PatchJournal? InterruptedJournal(Install install)
    {
        PatchJournal? journal = PatchFolderConnection.ReadJournal();
        bool ours = journal is not null
            && BackupRules.SameFolder(FileSystemConnection.FinalPath(journal.InstallFolder), FileSystemConnection.FinalPath(install.Folder));
        return ours && !PatchFolderConnection.IsOperationLocked() ? journal : null;
    }

    internal static string? NewestRunName(string restoration)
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

    // Assembly-CSharp.dll hashes of the newest baseline manifest and of every deploy backup whose DLL opens as the assembly Assembly-CSharp (a truncated or
    // foreign file is no known build); a broken baseline is skipped here (check-files reports it).
    private static IReadOnlyList<string> KnownBuilds(string restoration)
    {
        string assemblyName = BackupRules.AssemblyNameFor(GameFolderConnection.FileNameOf(GameFolderConnection.LiveAssemblyPath));
        var known = RestorationFolderConnection.DeployBackupDlls(restoration).Where(dll => dll.AssemblyName == assemblyName).Select(dll => dll.Sha256).ToList();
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

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchActions.cs and launcher/Core/Actions/BackupActions.cs)
}
