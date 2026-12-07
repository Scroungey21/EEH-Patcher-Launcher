// FILE: launcher/Core/Actions/AndroidSourceActions.cs
// WHAT: The file sources of an Android import (BUILD_PROMPT 5.1 sources 1-4), internal, no CLI command of its own: an APK file (its folder scanned for OBBs and splits; the chosen file is read as an APK whatever its extension), an XAPK (entries checked, manifest.json read, its root APKs extracted first and read, the pairing and the early "already imported" check made, then only the listed expansions extracted), separate files, and a folder (its top level and Android\obb\com.gamevil.elements\). Each reads the APK manifests, pairs the files, checks the free space and the stored build of the same version code before the big copies, and copies the build's files into the import folder with hashes; AndroidStoreActions does the rest. The source files are only read.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AndroidTransferActions.cs, launcher/Core/Rules/AndroidImportRules.cs, launcher/Core/Rules/AndroidPairingRules.cs, launcher/Core/Rules/AndroidArchiveRules.cs, launcher/Core/Rules/XapkManifestRules.cs, launcher/Core/Rules/ExpansionFileRules.cs, launcher/Core/Connections/AndroidSourceConnection.cs, launcher/Core/Connections/AndroidArchiveConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidFill.cs, launcher/Core/Shapes/AndroidCandidate.cs, launcher/Core/Shapes/AndroidPairing.cs, launcher/Core/Shapes/AndroidPlannedFile.cs, launcher/Core/Shapes/AndroidImportedFile.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidSource.cs, launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/XapkManifest.cs, launcher/Core/Shapes/TransferOutcome.cs
// EDIT HERE: the label of the chosen files in sentences is the constant in SETUP; the sentences themselves are in the Rules.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AndroidSourceActions
{
    private const string ChosenFiles = "The chosen files";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // NOT_FOUND for a source file or folder that does not exist (checked before the lock); null when every one exists.
    internal static ActionResult? MissingSource(AndroidImportArguments arguments)
    {
        if (arguments.Source == AndroidSourceKind.Folder)
        {
            string? folder = AndroidSourceConnection.FullPathOf(arguments.Path!);
            return folder is not null && AndroidSourceConnection.FolderExists(folder) ? null
                : ActionResult.Failure(ErrorCode.NotFound, string.Format(AndroidImportRules.NoFolder, arguments.Path));
        }
        IEnumerable<string> files = arguments.Source == AndroidSourceKind.Files ? arguments.Files! : [arguments.Path!];
        string? missing = files.FirstOrDefault(file => AndroidSourceConnection.FullPathOf(file) is not string full || !AndroidSourceConnection.FileExists(full));
        return missing is null ? null : ActionResult.Failure(ErrorCode.NotFound, string.Format(AndroidImportRules.NoFile, missing));
    }

    // The source step for apk, xapk, files and folder.
    internal static (AndroidFill? Fill, ActionResult? Failure) Fill(AndroidImportArguments arguments, AndroidTransferActions.ImportContext context)
    {
        return arguments.Source switch
        {
            AndroidSourceKind.Xapk => FromArchive(AndroidSourceConnection.FullPathOf(arguments.Path!)!, context),
            AndroidSourceKind.Apk => FromApk(AndroidSourceConnection.FullPathOf(arguments.Path!)!, context),
            AndroidSourceKind.Folder => FromFolder(AndroidSourceConnection.FullPathOf(arguments.Path!)!, context),
            _ => FromFiles(arguments.Files!.Select(file => AndroidSourceConnection.FullPathOf(file)!).ToList(), context),
        };
    }

    private static (AndroidFill? Fill, ActionResult? Failure) FromFiles(IReadOnlyList<string> paths, AndroidTransferActions.ImportContext context)
    {
        IReadOnlyList<AndroidCandidate> candidates = Read(paths.Select(path => (path, AndroidImportRules.NameOf(path), FileSystemConnection.SizeOf(path) ?? 0)).ToList(), false, context);
        var paired = AndroidPairingRules.ForFiles(candidates, ChosenFiles);
        string description = AndroidImportRules.DescriptionOf(AndroidSourceKind.Files, candidates.Select(item => item.SourceName).ToList(), null, null);
        return Planned(paired, new AndroidSource(AndroidSourceKind.Files, description), context);
    }

    private static (AndroidFill? Fill, ActionResult? Failure) FromFolder(string folder, AndroidTransferActions.ImportContext context)
    {
        var scan = AndroidSourceConnection.ScanFolder(folder, AndroidPairingRules.GamePackage);
        if (scan is null)
        {
            return (null, ActionResult.Failure(ErrorCode.NotFound, string.Format(AndroidImportRules.NoFolder, folder)));
        }
        string name = AndroidImportRules.NameOf(folder);
        var paired = AndroidPairingRules.ForFolder(Read(scan, false, context), name);
        return Planned(paired, new AndroidSource(AndroidSourceKind.Folder, AndroidImportRules.DescriptionOf(AndroidSourceKind.Folder, [], name, null)), context);
    }

    // The chosen APK fixed as the base (read as an APK whatever its extension); its folder is scanned like a folder import for OBBs and splits.
    private static (AndroidFill? Fill, ActionResult? Failure) FromApk(string apk, AndroidTransferActions.ImportContext context)
    {
        string? folder = AndroidSourceConnection.FolderOf(apk);
        var scan = (folder is null ? null : AndroidSourceConnection.ScanFolder(folder, AndroidPairingRules.GamePackage)) ?? [];
        var others = scan.Where(item => !string.Equals(item.Path, apk, StringComparison.OrdinalIgnoreCase)).ToList();
        IReadOnlyList<AndroidCandidate> candidates = Read([(apk, AndroidImportRules.NameOf(apk), FileSystemConnection.SizeOf(apk) ?? 0), .. others], true, context);
        var paired = AndroidPairingRules.ForApk(candidates[0], candidates.Skip(1).ToList());
        IReadOnlyList<string> names = paired.Pairing?.Files.Select(file => file.Candidate.SourceName).ToList() ?? [];
        return Planned(paired, new AndroidSource(AndroidSourceKind.Apk, AndroidImportRules.DescriptionOf(AndroidSourceKind.Apk, names, null, null)), context);
    }

    // Candidates of source files: an APK's manifest read from the file (the first one as an APK whatever its name when firstIsApk), an OBB's name
    // parsed; "reading" counts the files read.
    private static IReadOnlyList<AndroidCandidate> Read(IReadOnlyList<(string Path, string Name, long Size)> files, bool firstIsApk, AndroidTransferActions.ImportContext context)
    {
        var candidates = new List<AndroidCandidate>();
        AndroidTransferActions.Report(context, AndroidImportRules.ReadingStep, 0, files.Count);
        foreach ((string path, string name, long size) in files)
        {
            candidates.Add(AndroidTransferActions.CandidateOf(path, name, size, asApk: firstIsApk && candidates.Count == 0));
            AndroidTransferActions.Report(context, AndroidImportRules.ReadingStep, candidates.Count, files.Count);
        }
        return candidates;
    }

    // A pairing over source files: the refusal, or the stored build and the free space checked, then the planned files copied with hashes.
    private static (AndroidFill? Fill, ActionResult? Failure) Planned((AndroidPairing? Pairing, ErrorCode? Code, string? Problem) paired, AndroidSource source, AndroidTransferActions.ImportContext context)
    {
        if (paired.Pairing is not AndroidPairing pairing)
        {
            return (null, ActionResult.Failure(paired.Code!.Value, paired.Problem!));
        }
        List<AndroidCandidate> items = pairing.Files.Select(file => file.Candidate).ToList();
        if ((AndroidTransferActions.EarlyRefusal(pairing, context) ?? AndroidTransferActions.SpaceProblem(items.Select(item => item.Size), context)) is ActionResult refused)
        {
            return (null, refused);
        }
        var copied = AndroidTransferActions.Transfer(items, AndroidImportRules.CopyingStep, (0, items.Sum(item => item.Size), 0), ErrorCode.AndroidSourceInvalid,
            (item, local, progress) => AndroidSourceConnection.TransferFile(item.Source, local, progress, context.Cancellation), context);
        if (copied.Done is null)
        {
            return (null, copied.Failure);
        }
        var files = pairing.Files.Zip(copied.Done, (file, done) => AndroidTransferActions.Imported(file, done.Local, done.Outcome)).ToList();
        return (new AndroidFill(pairing, files, source), null);
    }

    // The XAPK: every check on the entry list and manifest.json before one byte is extracted and the free space for every entry; then the root APKs
    // extracted (CRC checked) and read, the strict pairing with the listed expansions, the early check, and only then the expansions extracted.
    private static (AndroidFill? Fill, ActionResult? Failure) FromArchive(string archive, AndroidTransferActions.ImportContext context)
    {
        string name = AndroidImportRules.NameOf(archive);
        AndroidTransferActions.Report(context, AndroidImportRules.ReadingStep, 0, 1);
        var opened = OpenArchive(archive, name);
        if (opened.Failure is not null)
        {
            return (null, opened.Failure);
        }
        AndroidTransferActions.Report(context, AndroidImportRules.ReadingStep, 1, 1);
        List<AndroidCandidate> items = opened.Extract.Select(entry => new AndroidCandidate(entry.Name, AndroidImportRules.NameOf(entry.Name), entry.Length)).ToList();
        if (AndroidTransferActions.SpaceProblem(items.Select(item => item.Size), context) is ActionResult full)
        {
            return (null, full);
        }
        List<AndroidCandidate> apkEntries = items.Where(item => AndroidArchiveRules.IsRootApk(item.Source)).ToList();
        long total = items.Sum(item => item.Size);
        var copied = AndroidTransferActions.Transfer(apkEntries, AndroidImportRules.CopyingStep, (0, total, 0), ErrorCode.AndroidSourceInvalid, Extractor(archive, context), context);
        if (copied.Done is null)
        {
            return (null, copied.Failure);
        }
        List<AndroidCandidate> obbEntries = items.Where(item => !AndroidArchiveRules.IsRootApk(item.Source))
            .Select(item => item with { Expansion = ExpansionFileRules.Parse(item.SourceName) }).ToList();
        return PairArchive(copied.Done, obbEntries, (opened.Manifest!, archive, name, total), context);
    }

    // The entry list, its safety, manifest.json, the listed entries that are missing or not where they belong, and the sizes of the entries to extract.
    private static (IReadOnlyList<ArchiveEntry> Extract, XapkManifest? Manifest, ActionResult? Failure) OpenArchive(string archive, string name)
    {
        (IReadOnlyList<ArchiveEntry>? entries, string? listProblem) = AndroidArchiveConnection.ListEntries(archive);
        if (entries is null)
        {
            string sentence = listProblem == AndroidSourceConnection.InUse ? string.Format(AndroidImportRules.NamedProblem, name, listProblem) : string.Format(AndroidImportRules.NotArchive, name);
            return ([], null, Invalid(sentence));
        }
        if (AndroidArchiveRules.ArchiveProblem(name, entries) is string unsafeEntry)
        {
            return ([], null, Invalid(unsafeEntry));
        }
        (string? text, string? textProblem) = AndroidArchiveConnection.ReadEntryText(archive, XapkManifestRules.EntryName, XapkManifestRules.MaximumBytes);
        (XapkManifest? manifest, string? manifestProblem) = text is null ? (null, textProblem ?? listProblem) : XapkManifestRules.Parse(text);
        if (manifest is null)
        {
            return ([], null, Invalid(string.Format(AndroidImportRules.NamedProblem, name, manifestProblem)));
        }
        IReadOnlyList<string> extract = AndroidArchiveRules.EntriesToExtract(entries, manifest);
        string? sizeProblem = AndroidArchiveRules.ListedProblem(name, entries, manifest)
            ?? AndroidArchiveRules.ExtractionProblem(name, entries, extract.ToHashSet(StringComparer.Ordinal));
        return sizeProblem is not null ? ([], null, Invalid(sizeProblem)) : (entries.Where(entry => extract.Contains(entry.Name)).ToList(), manifest, null);
    }

    // The APK copies become candidates (manifests read from the copies), the listed expansions are candidates by their entry names; then the XAPK's strict
    // pairing, the early check, and the planned expansions extracted after the APKs.
    private static (AndroidFill? Fill, ActionResult? Failure) PairArchive(IReadOnlyList<(AndroidCandidate Item, string Local, TransferOutcome Outcome)> apks,
        IReadOnlyList<AndroidCandidate> obbEntries, (XapkManifest Manifest, string Archive, string Name, long Total) archive, AndroidTransferActions.ImportContext context)
    {
        var outcomes = apks.ToDictionary(item => item.Local, item => item.Outcome, StringComparer.Ordinal);
        List<AndroidCandidate> copies = apks.Select(item => AndroidTransferActions.CandidateOf(item.Local, item.Item.SourceName, item.Outcome.Size)).ToList();
        var paired = AndroidPairingRules.ForArchive(copies, obbEntries, archive.Manifest, archive.Name);
        if (paired.Pairing is not AndroidPairing pairing)
        {
            return (null, ActionResult.Failure(paired.Code!.Value, paired.Problem!));
        }
        if (AndroidTransferActions.EarlyRefusal(pairing, context) is ActionResult refused)
        {
            return (null, refused);
        }
        List<AndroidPlannedFile> plannedObbs = pairing.Files.Where(file => file.Role is AndroidFileRole.MainObb or AndroidFileRole.PatchObb).ToList();
        var span = (apks.Sum(item => item.Outcome.Size), archive.Total, apks.Count);
        var extracted = AndroidTransferActions.Transfer(plannedObbs.Select(file => file.Candidate).ToList(), AndroidImportRules.CopyingStep, span, ErrorCode.AndroidSourceInvalid,
            Extractor(archive.Archive, context), context);
        if (extracted.Done is null)
        {
            return (null, extracted.Failure);
        }
        List<AndroidImportedFile> files = pairing.Files.Where(file => !plannedObbs.Contains(file))
            .Select(file => AndroidTransferActions.Imported(file, file.Candidate.Source, outcomes[file.Candidate.Source])).ToList();
        files.AddRange(plannedObbs.Zip(extracted.Done, (file, done) => AndroidTransferActions.Imported(file, done.Local, done.Outcome)));
        return (new AndroidFill(pairing, files, new AndroidSource(AndroidSourceKind.Xapk, archive.Name)), null);
    }

    // One archive entry (named by the candidate's Source) streamed into the import folder with its CRC-32 checked.
    private static Func<AndroidCandidate, string, Action<long>, TransferOutcome> Extractor(string archive, AndroidTransferActions.ImportContext context)
    {
        return (item, local, progress) => AndroidArchiveConnection.ExtractEntry(archive, item.Source, local, progress, context.Cancellation);
    }

    private static ActionResult Invalid(string message) => ActionResult.Failure(ErrorCode.AndroidSourceInvalid, message);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidStoreActions.cs)
}
