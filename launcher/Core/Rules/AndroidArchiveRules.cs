// FILE: launcher/Core/Rules/AndroidArchiveRules.cs
// WHAT: Safety of an XAPK before anything is extracted (BUILD_PROMPT 5.1 source 2, 5.1.1): unsafe entry names (zip-slip: .., absolute paths, drive letters, backslashes, control characters), duplicates, too many entries, absurd sizes and compression ratios; which entries are extracted (root-level *.apk plus the expansions manifest.json lists) and which listed entries are missing. Pure: entry lists in, sentences out.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/XapkManifest.cs, launcher/Core/Rules/XapkManifestRules.cs
// EDIT HERE: the limits and the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class AndroidArchiveRules
{
    public const int MaximumEntries = 10000;
    public const long MaximumEntryBytes = 4L * 1024 * 1024 * 1024;
    public const long MaximumExpansionRatio = 200;
    public const long RatioCheckAbove = 1024 * 1024;
    private const string ApkExtension = ".apk";
    private const string Refused = "{0} holds an entry the launcher will not extract ({1}: {2}). Nothing was imported.";
    private const string TooManyEntries = "{0} holds {1} entries, more than the {2} the launcher reads. Nothing was imported.";
    private const string EmptyName = "an empty name";
    private const string Backslash = "a backslash in the name";
    private const string Absolute = "an absolute path";
    private const string Colon = "a drive letter or a stream name";
    private const string Control = "a control character in the name";
    private const string DotSegment = "an empty, . or .. folder in the path";
    private const string Duplicate = "the name appears twice";
    private const string TooBig = "larger than 4 GiB";
    private const string TooCompressed = "it would expand more than 200 times";
    private const string ManifestTooBig = "larger than 1 MiB";
    private const string EntriesMissing = "{0}'s manifest.json lists {1}, which the archive does not hold. Nothing was imported.";
    private const string SplitNotAtTop = "{0}'s manifest.json lists the split APK {1}, which is not at the top of the archive (the launcher reads APKs only there). Nothing was imported.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Why one entry name is unsafe, or null. A single trailing "/" (a folder entry, never extracted) is allowed.
    public static string? EntryNameProblem(string name)
    {
        string trimmed = name.EndsWith('/') ? name[..^1] : name;
        return trimmed.Length == 0 ? EmptyName
            : trimmed.Contains('\\') ? Backslash
            : trimmed.StartsWith('/') ? Absolute
            : trimmed.Contains(':') ? Colon
            : trimmed.Any(character => char.IsControl(character)) ? Control
            : trimmed.Split('/').Any(segment => segment is "" or "." or "..") ? DotSegment
            : null;
    }

    // The refusal sentence for the archive as a whole (count, every name, duplicates ordinal and case ignored), or null. archiveName is the XAPK's file name.
    public static string? ArchiveProblem(string archiveName, IReadOnlyList<ArchiveEntry> entries)
    {
        if (entries.Count > MaximumEntries)
        {
            return string.Format(CultureInfo.InvariantCulture, TooManyEntries, archiveName, entries.Count, MaximumEntries);
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ArchiveEntry entry in entries)
        {
            string? problem = EntryNameProblem(entry.Name) ?? (seen.Add(entry.Name) ? null : Duplicate);
            if (problem is not null)
            {
                return string.Format(CultureInfo.InvariantCulture, Refused, archiveName, entry.Name, problem);
            }
        }
        return null;
    }

    // The refusal sentence for the sizes of the entries that will be read or extracted (manifest.json over 1 MiB, an entry over 4 GiB, a deflated
    // entry over 1 MiB expanding more than 200 times), or null.
    public static string? ExtractionProblem(string archiveName, IReadOnlyList<ArchiveEntry> entries, IReadOnlyCollection<string> extracted)
    {
        foreach (ArchiveEntry entry in entries)
        {
            bool manifest = string.Equals(entry.Name, XapkManifestRules.EntryName, StringComparison.Ordinal);
            string? problem = manifest && entry.Length > XapkManifestRules.MaximumBytes ? ManifestTooBig
                : !extracted.Contains(entry.Name) ? null
                : entry.Length > MaximumEntryBytes ? TooBig
                : entry.Length > RatioCheckAbove && entry.Length > Math.Max(1, entry.CompressedLength) * MaximumExpansionRatio ? TooCompressed
                : null;
            if (problem is not null)
            {
                return string.Format(CultureInfo.InvariantCulture, Refused, archiveName, entry.Name, problem);
            }
        }
        return null;
    }

    // The entries to extract, in archive order: every root-level *.apk (case ignored) and every expansion file manifest.json lists that the archive holds.
    public static IReadOnlyList<string> EntriesToExtract(IReadOnlyList<ArchiveEntry> entries, XapkManifest manifest)
    {
        var listed = new HashSet<string>(manifest.Expansions.Select(expansion => expansion.File), StringComparer.Ordinal);
        return entries
            .Where(entry => IsRootApk(entry.Name) || listed.Contains(entry.Name))
            .Select(entry => entry.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    // The expansion files and split APK files manifest.json lists that the archive does not hold.
    public static IReadOnlyList<string> MissingEntries(IReadOnlyList<ArchiveEntry> entries, XapkManifest manifest)
    {
        var names = new HashSet<string>(entries.Select(entry => entry.Name), StringComparer.Ordinal);
        IEnumerable<string> expansions = manifest.Expansions.Select(expansion => expansion.File).Where(file => !names.Contains(file));
        IEnumerable<string> splits = manifest.SplitApks.Select(split => split.File).Where(file => !names.Contains(file));
        return expansions.Concat(splits).Distinct(StringComparer.Ordinal).ToList();
    }

    // The split APK files manifest.json lists that the archive holds, but not as a root-level .apk (the only APKs the launcher extracts).
    public static IReadOnlyList<string> NestedSplits(IReadOnlyList<ArchiveEntry> entries, XapkManifest manifest)
    {
        var names = new HashSet<string>(entries.Select(entry => entry.Name), StringComparer.Ordinal);
        return manifest.SplitApks.Select(split => split.File).Where(file => names.Contains(file) && !IsRootApk(file)).Distinct(StringComparer.Ordinal).ToList();
    }

    // The refusal sentence for what manifest.json lists: entries the archive does not hold, then split APKs that are not at the top of the archive; or null.
    public static string? ListedProblem(string archiveName, IReadOnlyList<ArchiveEntry> entries, XapkManifest manifest)
    {
        IReadOnlyList<string> missing = MissingEntries(entries, manifest);
        IReadOnlyList<string> nested = NestedSplits(entries, manifest);
        return missing.Count > 0 ? string.Format(CultureInfo.InvariantCulture, EntriesMissing, archiveName, string.Join(", ", missing))
            : nested.Count > 0 ? string.Format(CultureInfo.InvariantCulture, SplitNotAtTop, archiveName, string.Join(", ", nested))
            : null;
    }

    public static bool IsRootApk(string name)
    {
        return !name.Contains('/') && name.EndsWith(ApkExtension, StringComparison.OrdinalIgnoreCase) && name.Length > ApkExtension.Length;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidSourceActions.cs)
}
