// FILE: launcher/Core/Actions/AssetExtractRun.cs
// WHAT: Tracks one extraction's plan, progress, files and problems under its output lock.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AssetConvertActions.cs, launcher/Core/Actions/AssetExtractActions.cs, launcher/Core/Actions/AssetReadActions.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Rules/ExtractPlanRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AssetExtraction.cs, launcher/Core/Shapes/AssetFileIndex.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ConvertedAsset.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ExistingFilePolicy.cs, launcher/Core/Shapes/ExtractDecision.cs, launcher/Core/Shapes/ExtractKindCount.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/ExtractProblem.cs, launcher/Core/Shapes/ExtractWorkItem.cs, launcher/Core/Shapes/ExtractedItem.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal sealed class AssetExtractRun(string install, string data, string folder, IReadOnlyList<AssetKind> kinds,
    ExistingFilePolicy policy, IProgress<ProgressLine>? progress, CancellationToken cancellation, string? platform = null)
{
    private const string ManifestName = ExtractPlanRules.ManifestFileName;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private long lastProgress = -100;
    private readonly List<ExtractProblem> problems = [];
    private readonly List<ExtractedItem> written = [];
    private readonly List<AssetFileIndex> indices = [];
    private readonly Dictionary<AssetKind, ExtractKindCount> counts = kinds.ToDictionary(kind => kind, _ => new ExtractKindCount(0, 0, 0, 0));
    private readonly Dictionary<string, string> hashes = new(StringComparer.OrdinalIgnoreCase);
    private int problemCount;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ActionResult Execute(IReadOnlyList<string> sources)
    {
        ReadIndices(sources);
        if (cancellation.IsCancellationRequested)
        {
            return Cancelled();
        }
        if (indices.Count == 0)
        {
            return ActionResult.Failure(ErrorCode.AssetFileUnreadable, "None of the selected game files could be read as Unity format 9.");
        }
        List<ExtractWorkItem> work = Plan();
        if (cancellation.IsCancellationRequested)
        {
            return Cancelled();
        }
        if (ExtractOutputConnection.FreeBytes(folder) is long free && work.Count > 0 && free < ExtractPlanRules.SpaceEstimate(work))
        {
            return ActionResult.Failure(ErrorCode.DiskFull, $"Extraction needs about {ExtractPlanRules.SpaceEstimate(work) / 1048576} MiB and the drive has {free / 1048576} MiB available.");
        }
        if (!ExtractOutputConnection.CreateFolder(folder))
        {
            return ActionResult.Failure(ErrorCode.ExtractWriteFailed, $"The output folder could not be created: {folder}.");
        }
        return Write(work);
    }

    private void ReadIndices(IReadOnlyList<string> sources)
    {
        for (int index = 0; index < sources.Count && !cancellation.IsCancellationRequested; index++)
        {
            Report("indexing", index, sources.Count);
            string source = sources[index];
            (AssetFileIndex? file, string? problem) = AssetReadActions.Index(data, source);
            if (file is null)
            {
                Record(new ExtractProblem(source, null, null, null, problem!));
            }
            else
            {
                indices.Add(file);
            }
        }
        Report("indexing", sources.Count, sources.Count);
    }

    private List<ExtractWorkItem> Plan()
    {
        var work = new List<ExtractWorkItem>();
        foreach (AssetKind kind in kinds)
        {
            foreach (AssetFileIndex file in indices)
            {
                if (cancellation.IsCancellationRequested)
                {
                    return work;
                }
                AddFileWork(work, kind, file);
            }
        }
        return work;
    }

    private void AddFileWork(List<ExtractWorkItem> work, AssetKind kind, AssetFileIndex file)
    {
        int classId = ExtractPlanRules.ClassIdOf(kind);
        var entries = file.Objects.Where(entry => entry.ClassId == classId)
            .TakeWhile(_ => !cancellation.IsCancellationRequested)
            .Select(entry => (entry, AssetReadActions.NameOf(data, file.Name, entry) ?? "")).ToArray();
        (IReadOnlyList<ExtractWorkItem>? items, string? problem) = ExtractPlanRules.Items(kind, file.Name, entries, folder.Length);
        if (items is null)
        {
            Record(new ExtractProblem(file.Name, null, null, kind, problem!));
            counts[kind] = counts[kind] with { Failed = counts[kind].Failed + entries.Length };
            return;
        }
        work.AddRange(items);
    }

    private ActionResult Write(List<ExtractWorkItem> work)
    {
        string? manifestHash = ExtractOutputConnection.ExistingSha256(folder, ManifestName);
        ExtractManifest? previous = ExtractOutputConnection.ReadManifest(folder, ManifestName);
        if (manifestHash is not null && previous is null)
        {
            return WriteFailure($"The existing {ManifestName} could not be read. Choose another output folder.", "");
        }
        IReadOnlyList<ExtractedItem> earlier = previous?.Items ?? [];
        foreach (ExtractedItem entry in earlier)
        {
            hashes.TryAdd(entry.RelativePath, entry.Sha256);
        }
        ActionResult? stopped = WriteKinds(work);
        Report("manifest", 0, 1, force: true);
        var manifest = new ExtractManifest(ExtractPlanRules.ManifestVersion, ExtractOutputConnection.Engine, install,
            indices[0].UnityVersion, DateTimeOffset.UtcNow.ToString("O"), ExtractPlanRules.Merge(earlier, written), platform);
        string? problem = ExtractOutputConnection.WriteManifest(folder, ManifestName, manifest, manifestHash);
        if (problem is not null)
        {
            string detail = stopped?.Error is { } error ? $"{error.Message} The manifest could not be saved. " : "The manifest could not be saved. ";
            return WriteFailure(problem, detail);
        }
        Report("manifest", 1, 1);
        DataFolderConnection.AppendLogLine($"Extract: {written.Count} written to {folder}, {problemCount} problems.");
        return stopped ?? Result();
    }

    private ActionResult? WriteKinds(List<ExtractWorkItem> work)
    {
        foreach (var group in work.GroupBy(item => item.Kind))
        {
            int done = 0;
            int total = group.Count();
            string step = group.Key.ToString().ToLowerInvariant();
            foreach (ExtractWorkItem item in group)
            {
                if (cancellation.IsCancellationRequested)
                {
                    return Cancelled();
                }
                Report(step, done++, total);
                string? problem = WriteItem(item);
                if (problem is not null)
                {
                    return WriteFailure(problem, $"{written.Count} files were written and remain in the output folder. ");
                }
            }
            Report(step, total, total);
        }
        return cancellation.IsCancellationRequested ? Cancelled() : null;
    }

    private string? WriteItem(ExtractWorkItem item)
    {
        ExtractKindCount count = counts[item.Kind];
        string? fixedExtension = ExtractPlanRules.FixedExtension(item.Kind);
        string? existing = fixedExtension is null ? null : ExtractOutputConnection.ExistingSha256(folder, item.RelativeStem + fixedExtension);
        if (existing == ExtractOutputConnection.Blocked)
        {
            return $"The output path is unsafe: {item.RelativeStem}{fixedExtension}.";
        }
        if (policy == ExistingFilePolicy.Skip && existing is not null)
        {
            counts[item.Kind] = count with { Skipped = count.Skipped + 1 };
            return null;
        }
        ConvertedAsset converted = AssetConvertActions.Convert(data, item);
        if (converted.Bytes is null)
        {
            RecordItem(item, converted.Problem!);
            counts[item.Kind] = converted.Empty ? count with { Skipped = count.Skipped + 1 } : count with { Failed = count.Failed + 1 };
            return null;
        }
        return SaveItem(item, converted, count);
    }

    private string? SaveItem(ExtractWorkItem item, ConvertedAsset converted, ExtractKindCount count)
    {
        string relative = item.RelativeStem + converted.Extension;
        string? existing = ExtractOutputConnection.ExistingSha256(folder, relative);
        if (existing == ExtractOutputConnection.Blocked)
        {
            return $"The output path is unsafe: {relative}.";
        }
        ExtractDecision decision = ExtractPlanRules.Decide(policy, existing, hashes.GetValueOrDefault(relative));
        if (decision == ExtractDecision.Skip)
        {
            counts[item.Kind] = count with { Skipped = count.Skipped + 1 };
            return null;
        }
        if (decision == ExtractDecision.Keep)
        {
            RecordItem(item, ExtractPlanRules.ChangedSinceExtracted);
            counts[item.Kind] = count with { Kept = count.Kept + 1 };
            return null;
        }
        byte[] bytes = converted.Bytes!;
        string? problem = ExtractOutputConnection.WriteFile(folder, relative, bytes, decision == ExtractDecision.Replace, existing);
        if (problem is null)
        {
            written.Add(new ExtractedItem(item.Kind, relative, item.Source, item.Entry.PathId, item.Name, converted.Format,
                converted.Width, converted.Height, bytes.LongLength, ExtractOutputConnection.Hash(bytes), converted.Vertices));
            counts[item.Kind] = count with { Written = count.Written + 1 };
        }
        return problem;
    }

    private void RecordItem(ExtractWorkItem item, string reason) => Record(new ExtractProblem(item.Source, item.Entry.PathId, item.Name, item.Kind, reason));

    private void Record(ExtractProblem problem)
    {
        problemCount++;
        if (problems.Count < ExtractPlanRules.MaximumProblems)
        {
            problems.Add(problem);
            DataFolderConnection.AppendLogLine($"Extract: {problem.Source} {problem.PathId} {problem.Reason}");
        }
    }

    private void Report(string step, int done, int total, bool force = false)
    {
        long now = elapsed.ElapsedMilliseconds;
        if (force || done == total || now - lastProgress >= 100)
        {
            progress?.Report(new ProgressLine(step, done, total));
            lastProgress = now;
        }
    }

    private ActionResult Result()
    {
        var result = new AssetExtraction(folder, ExtractOutputConnection.ManifestPath(folder, ManifestName), elapsed.Elapsed.TotalSeconds,
            counts, problems, problemCount);
        return ActionResult.Success(new Dictionary<string, object?> { [AssetExtractActions.ExtractionKey] = result });
    }

    private ActionResult Cancelled() =>
        ActionResult.Failure(ErrorCode.Cancelled, $"Extraction cancelled. {written.Count} written files remain in the output folder.");

    private static ActionResult WriteFailure(string problem, string detail) => problem == ExtractOutputConnection.DiskFull
        ? ActionResult.Failure(ErrorCode.DiskFull, detail + "The output drive is full.")
        : ActionResult.Failure(ErrorCode.ExtractWriteFailed, detail + problem);

    // ===== 3. RUN: what executes when this file is used =====
    // Called for one extraction from the public action.
}
