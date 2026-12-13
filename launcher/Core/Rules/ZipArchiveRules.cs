// FILE: launcher/Core/Rules/ZipArchiveRules.cs
// WHAT: Safety of any ZIP before anything is extracted, shared by the Android import (XAPK) and mod ZIPs: unsafe entry names (zip-slip: .., absolute paths, drive letters, backslashes, control characters), names twice (case ignored), too many entries, an entry over 4 GiB, a total over 8 GiB, an absurd compression ratio, encrypted entries. Each refusal ends with the caller's sentence ("Nothing was imported.", "Nothing was installed.").
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ArchiveEntry.cs
// EDIT HERE: the limits and the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ZipArchiveRules
{
    public const int MaximumEntries = 10000;
    public const long MaximumEntryBytes = 4L * 1024 * 1024 * 1024;
    public const long MaximumTotalBytes = 8L * 1024 * 1024 * 1024;
    public const long MaximumExpansionRatio = 200;
    public const long RatioCheckAbove = 1024 * 1024;
    private const string Refused = "{0} holds an entry the launcher will not extract ({1}: {2}). {3}";
    private const string TooManyEntries = "{0} holds {1} entries, more than the {2} the launcher reads. {3}";
    private const string TooMuchInAll = "{0} would expand to more than 8 GiB in all. {1}";
    private const string EmptyName = "an empty name";
    private const string Backslash = "a backslash in the name";
    private const string Absolute = "an absolute path";
    private const string Colon = "a drive letter or a stream name";
    private const string Control = "a control character in the name";
    private const string DotSegment = "an empty, . or .. folder in the path";
    private const string Duplicate = "the name appears twice";
    private const string TooBig = "larger than 4 GiB";
    private const string TooCompressed = "it would expand more than 200 times";
    private const string Locked = "it is encrypted";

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

    // The refusal sentence for the archive as a whole (count, every name, duplicates ordinal and case ignored), or null. archiveName is the ZIP's
    // file name and ending the caller's closing sentence.
    public static string? ArchiveProblem(string archiveName, IReadOnlyList<ArchiveEntry> entries, string ending)
    {
        if (entries.Count > MaximumEntries)
        {
            return string.Format(CultureInfo.InvariantCulture, TooManyEntries, archiveName, entries.Count, MaximumEntries, ending);
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ArchiveEntry entry in entries)
        {
            string? problem = EntryNameProblem(entry.Name) ?? (seen.Add(entry.Name) ? null : Duplicate);
            if (problem is not null)
            {
                return RefusalOf(archiveName, entry, problem, ending);
            }
        }
        return null;
    }

    // Why one entry that will be extracted may not be: over 4 GiB, or a deflated entry over 1 MiB that expands more than 200 times; or null.
    public static string? SizeProblem(ArchiveEntry entry)
    {
        return entry.Length > MaximumEntryBytes ? TooBig
            : entry.Length > RatioCheckAbove && entry.Length > Math.Max(1, entry.CompressedLength) * MaximumExpansionRatio ? TooCompressed
            : null;
    }

    // The refusal sentence for the entries to extract (each size, encryption, the 8 GiB total), or null.
    public static string? ExtractionProblem(string archiveName, IReadOnlyList<ArchiveEntry> extracted, string ending)
    {
        foreach (ArchiveEntry entry in extracted)
        {
            string? problem = entry.Encrypted ? Locked : SizeProblem(entry);
            if (problem is not null)
            {
                return RefusalOf(archiveName, entry, problem, ending);
            }
        }
        long total = extracted.Sum(entry => Math.Max(0, entry.Length));
        return total > MaximumTotalBytes ? string.Format(CultureInfo.InvariantCulture, TooMuchInAll, archiveName, ending) : null;
    }

    public static string RefusalOf(string archiveName, ArchiveEntry entry, string problem, string ending)
    {
        return string.Format(CultureInfo.InvariantCulture, Refused, archiveName, entry.Name, problem, ending);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/AndroidArchiveRules.cs, launcher/Core/Rules/ModArchiveRules.cs and the tests)
}
