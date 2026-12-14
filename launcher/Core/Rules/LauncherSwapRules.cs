// FILE: launcher/Core/Rules/LauncherSwapRules.cs
// WHAT: Pure decisions for swapping one launcher release folder for another (2026-12-13, the launcher's own updates and "Go back"): the release manifest's checks (safe relative paths, each once, both programs present, the expected version, every file holding its listed bytes), the swap plan (which files of the install are set aside: every path either manifest names that is there now, with the bytes it holds; which files are written: the incoming manifest's files and the manifest itself), the commit order (only files whose bytes change are replaced, the two programs last, then the dropped files removed), and the rollback, decided from what the install and the set-aside folder hold now (so it also finishes a swap a crash interrupted): a set-aside file whose bytes are not back is moved back, a written file that was not there before is deleted, anything that cannot be put back is named.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/LauncherFile.cs, launcher/Core/Shapes/LauncherVersion.cs, launcher/Core/Shapes/LauncherManifest.cs, launcher/Core/Rules/LauncherVersionRules.cs, launcher/Core/Rules/ZipArchiveRules.cs
// EDIT HERE: the file names and sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class LauncherSwapRules
{
    public const string LauncherProgram = "EEH.Launcher.exe";
    public const string CoreProgram = "eeh-core.exe";
    private const string UnreadableMessage = "The release manifest eeh-launcher-files.json cannot be read.";
    private const string EmptyMessage = "The release manifest lists no files.";
    private const string PathMessage = "The release manifest lists \"{0}\", which is not a safe path inside the launcher's folder ({1}).";
    private const string TwiceMessage = "The release manifest lists \"{0}\" more than once.";
    private const string ProgramMessage = "The release manifest does not list {0}.";
    private const string VersionMessage = "The release manifest is for version {0}, not {1}.";
    private const string BytesMessage = "{0} does not hold the bytes the release manifest lists.";
    private const string SelfMessage = "The release manifest lists itself.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // A release manifest's bytes read (unknown keys refused), or the sentence.
    public static (LauncherManifest? Manifest, string? Problem) ManifestOf(byte[] bytes)
    {
        try
        {
            LauncherManifest? manifest = JsonSerializer.Deserialize<LauncherManifest>(bytes);
            return manifest?.Files is null || manifest.Version is null ? (null, UnreadableMessage) : (manifest, null);
        }
        catch (JsonException)
        {
            return (null, UnreadableMessage);
        }
    }
    // Why a release folder's manifest cannot be used, or null. expectedVersion (when not null) must equal the manifest's; readings are each listed
    // path's reading now (null: absent), keys case ignored.
    public static string? ManifestProblem(LauncherManifest manifest, string? expectedVersion, IReadOnlyDictionary<string, LauncherFile?> readings)
    {
        (LauncherVersion? version, string? unreadable) = LauncherVersionRules.Parse(manifest.Version);
        if (version is null || (expectedVersion is not null && LauncherVersionRules.TextOf(version) != expectedVersion))
        {
            return unreadable ?? Format(VersionMessage, manifest.Version, expectedVersion ?? string.Empty);
        }
        if (manifest.Files.Count == 0)
        {
            return EmptyMessage;
        }
        string? shape = PathsProblem(manifest.Files);
        if (shape is not null)
        {
            return shape;
        }
        LauncherFile? wrong = manifest.Files.FirstOrDefault(file => readings.GetValueOrDefault(file.Path) is not { } now || !SameBytes(now, file));
        return wrong is null ? null : Format(BytesMessage, wrong.Path);
    }

    // The listed paths: safe, each once (case ignored), not the manifest itself, and both programs present.
    public static string? PathsProblem(IReadOnlyList<LauncherFile> files)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (LauncherFile file in files)
        {
            string? unsafePath = file.Path.EndsWith('/') ? "a folder" : ZipArchiveRules.EntryNameProblem(file.Path);
            if (unsafePath is not null)
            {
                return Format(PathMessage, file.Path, unsafePath);
            }
            if (string.Equals(file.Path, LauncherManifest.FileName, StringComparison.OrdinalIgnoreCase))
            {
                return SelfMessage;
            }
            if (!seen.Add(file.Path))
            {
                return Format(TwiceMessage, file.Path);
            }
        }
        string? missing = new[] { LauncherProgram, CoreProgram }.FirstOrDefault(program => !seen.Contains(program));
        return missing is null ? null : Format(ProgramMessage, missing);
    }

    private static bool SameBytes(LauncherFile reading, LauncherFile listed) =>
        reading.Size == listed.Size && string.Equals(reading.Sha256, listed.Sha256, StringComparison.OrdinalIgnoreCase);

    // The swap: every path of either manifest (and the manifest itself) that the install holds now, with its reading (set aside first), and every
    // path written from the incoming folder (its files, then its manifest last).
    public static (IReadOnlyList<LauncherFile> SetAside, IReadOnlyList<string> Written) Plan(LauncherManifest current, LauncherManifest incoming, IReadOnlyDictionary<string, LauncherFile?> installReadings)
    {
        IEnumerable<string> paths = current.Files.Select(file => file.Path).Concat(incoming.Files.Select(file => file.Path)).Append(LauncherManifest.FileName)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<LauncherFile> setAside = paths.Select(path => installReadings.GetValueOrDefault(path)).OfType<LauncherFile>().ToList();
        return (setAside, [.. incoming.Files.Select(file => file.Path), LauncherManifest.FileName]);
    }

    // The commit order (fix stage, 2026-12-13): Replace, the incoming files whose bytes differ from the install's now with the two programs last (so a
    // launcher that starts after an interruption is whole old or new), and Remove, the install's files the incoming release drops. The caller copies
    // every set-aside file first, stages every replacement beside its target, and commits the manifest after both lists.
    public static (IReadOnlyList<string> Replace, IReadOnlyList<string> Remove) CommitOrder(LauncherManifest current, LauncherManifest incoming,
        IReadOnlyDictionary<string, LauncherFile?> installReadings)
    {
        var programs = new HashSet<string>([LauncherProgram, CoreProgram], StringComparer.OrdinalIgnoreCase);
        var kept = new HashSet<string>(incoming.Files.Select(file => file.Path), StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string> replace = incoming.Files.Where(file => installReadings.GetValueOrDefault(file.Path) is not { } now || !SameBytes(now, file))
            .OrderBy(file => programs.Contains(file.Path)).Select(file => file.Path).ToList();
        IReadOnlyList<string> remove = current.Files.Select(file => file.Path).Where(path => !kept.Contains(path) && installReadings.GetValueOrDefault(path) is not null).ToList();
        return (replace, remove);
    }

    // What puts the install back as it was before the swap, from the readings now: Restore (move the set-aside copy back over whatever is there),
    // Delete (a written file at a path that held nothing before) and Lost (a file whose earlier bytes are neither in place nor set aside).
    public static (IReadOnlyList<string> Restore, IReadOnlyList<string> Delete, IReadOnlyList<string> Lost) Rollback(
        IReadOnlyList<LauncherFile> setAside, IReadOnlyList<string> written, IReadOnlyDictionary<string, LauncherFile?> installNow, IReadOnlyDictionary<string, LauncherFile?> asideNow)
    {
        var restore = new List<string>();
        var lost = new List<string>();
        foreach (LauncherFile earlier in setAside)
        {
            bool inPlace = installNow.GetValueOrDefault(earlier.Path) is { } now && SameBytes(now, earlier);
            bool keptAside = asideNow.GetValueOrDefault(earlier.Path) is { } kept && SameBytes(kept, earlier);
            if (!inPlace)
            {
                (keptAside ? restore : lost).Add(earlier.Path);
            }
        }
        var held = new HashSet<string>(setAside.Select(file => file.Path), StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string> delete = written.Where(path => !held.Contains(path) && installNow.GetValueOrDefault(path) is not null).ToList();
        return (restore, delete, lost);
    }

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LauncherApplyActions.cs, launcher/Core/Actions/LauncherDownloadActions.cs and launcher/Tests/Rules/LauncherSwapRulesTests.cs)
}
