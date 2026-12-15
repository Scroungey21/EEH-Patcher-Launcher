// FILE: launcher/Core/Connections/AndroidUnityAssetsConnection.cs
// WHAT: Stages the Unity 4 containers from a user-selected APK and optional OBB for the local workspace reader.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/ZipArchiveConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

internal static class AndroidUnityAssetsConnection
{
    private const string DataPrefix = "assets/bin/Data/";
    private static readonly Regex MemberName = new(
        @"\A(?<file>[a-f0-9]{32}|mainData|level[0-9]+|resources\.assets|sharedassets[0-9]+\.assets|unity default resources|Resources/unity_builtin_extra)(?:\.split(?<part>[0-9]+))?\z",
        RegexOptions.CultureInvariant);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string SourceFolder(string staging) => Path.Combine(staging, ".android-source");

    // Reads the selected containers through the same checks as export. Only segments intersecting edits are opened for ZIP updates.
    public static int ApplyEdits(string apk, string folder, IReadOnlyCollection<string> sources,
        Func<string, string, IReadOnlyList<(long Offset, int Length)>> edit)
    {
        Directory.CreateDirectory(folder);
        var segments = new List<(string Entry, string Container, long Offset, long Length)>();
        byte[] buffer = new byte[128 * 1024];
        int edited = 0;
        using (ZipArchive archive = ZipArchiveConnection.Open(apk))
        {
            var groups = GroupMembers(archive.Entries, CancellationToken.None);
            foreach (string source in sources)
            {
                if (!groups.TryGetValue(source, out var members))
                {
                    throw new InvalidDataException($"The Android build has no Unity container named {source}.");
                }
                StageContainer(folder, source, members, buffer, CancellationToken.None);
                var ranges = edit(folder, source);
                edited += ranges.Count;
                segments.AddRange(EditedSegments(source, members, ranges));
            }
        }
        if (segments.Count > 0)
        {
            UpdateSegments(apk, folder, segments, buffer);
        }
        Directory.Delete(folder, recursive: true);
        return edited;
    }

    private static IEnumerable<(string Entry, string Container, long Offset, long Length)> EditedSegments(
        string source, List<(int Part, ZipArchiveEntry Entry)> members, IReadOnlyList<(long Offset, int Length)> ranges)
    {
        long offset = 0;
        foreach (var member in members.OrderBy(member => member.Part))
        {
            long length = member.Entry.Length;
            if (ranges.Any(range => range.Offset < offset + length && range.Offset + range.Length > offset))
            {
                yield return (member.Entry.FullName, source, offset, length);
            }
            offset += length;
        }
    }

    private static void UpdateSegments(string apk, string folder,
        List<(string Entry, string Container, long Offset, long Length)> segments, byte[] buffer)
    {
        using ZipArchive archive = ZipFile.Open(apk, ZipArchiveMode.Update);
        foreach (var segment in segments)
        {
            ZipArchiveEntry member = archive.GetEntry(segment.Entry)!;
            using Stream destination = member.Open();
            using FileStream source = File.OpenRead(Path.Combine(folder, segment.Container));
            source.Position = segment.Offset;
            long left = segment.Length;
            while (left > 0)
            {
                int count = (int)Math.Min(left, buffer.Length);
                source.ReadExactly(buffer.AsSpan(0, count));
                destination.Write(buffer.AsSpan(0, count));
                left -= count;
            }
        }
    }

    public static void WriteImagePayload(string folder, string source, long offset, byte[] pixels)
    {
        using var output = new FileStream(Path.Combine(folder, source), FileMode.Open, FileAccess.Write, FileShare.None);
        if (offset < 0 || pixels.LongLength > output.Length - offset)
        {
            throw new InvalidDataException("The texture image is outside the staged Unity container.");
        }
        output.Position = offset;
        output.Write(pixels);
    }

    public static (IReadOnlyList<string>? Sources, string? Problem) Stage(
        string apk, string? obb, string folder, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        try
        {
            using ZipArchive application = ZipArchiveConnection.Open(apk);
            using ZipArchive? expansion = obb is null ? null : ZipArchiveConnection.Open(obb);
            if (application.GetEntry("AndroidManifest.xml") is null)
            {
                return (null, "The selected APK has no Android manifest.");
            }
            if (expansion is null && RequiresExpansion(application.GetEntry(DataPrefix + "settings.xml")))
            {
                return (null, "This APK loads its assets from an expansion file. Choose its matching OBB or a standalone APK.");
            }
            var groups = GroupMembers(application.Entries.Concat(expansion is null ? Enumerable.Empty<ZipArchiveEntry>() : expansion.Entries), cancellation);
            return groups.Count == 0 ? (null, "The selected files contain no recognized Unity 4 asset containers.")
                : (StageGroups(groups, folder, progress, cancellation), null);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException or XmlException)
        {
            return (null, $"The Android asset containers could not be staged. {problem.Message}");
        }
    }

    private static bool RequiresExpansion(ZipArchiveEntry? settings)
    {
        if (settings is null)
        {
            return false;
        }
        using Stream contents = settings.Open();
        using XmlReader reader = XmlReader.Create(contents, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            MaxCharactersInDocument = 64 * 1024,
        });
        return XDocument.Load(reader).Descendants("bool").Any(element =>
            (string?)element.Attribute("name") == "useObb" && bool.TryParse(element.Value, out bool needsObb) && needsObb);
    }

    private static SortedDictionary<string, List<(int Part, ZipArchiveEntry Entry)>> GroupMembers(
        IEnumerable<ZipArchiveEntry> entries, CancellationToken cancellation)
    {
        var groups = new SortedDictionary<string, List<(int, ZipArchiveEntry)>>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in entries)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!entry.FullName.StartsWith(DataPrefix, StringComparison.Ordinal))
            {
                continue;
            }
            Match match = MemberName.Match(entry.FullName[DataPrefix.Length..]);
            if (!match.Success)
            {
                continue;
            }
            string source = match.Groups["file"].Value;
            Group partName = match.Groups["part"];
            int part = -1;
            if ((partName.Success && !int.TryParse(partName.Value, out part)) || entry.IsEncrypted)
            {
                throw new InvalidDataException($"The Android container entry is invalid: {entry.FullName}.");
            }
            if (!groups.TryGetValue(source, out var members))
            {
                groups.Add(source, members = []);
            }
            members.Add((part, entry));
        }
        return groups;
    }

    private static IReadOnlyList<string> StageGroups(SortedDictionary<string, List<(int Part, ZipArchiveEntry Entry)>> groups,
        string folder, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        long required = groups.Values.SelectMany(entries => entries).Sum(part => part.Entry.Length);
        if (ExtractOutputConnection.FreeBytes(folder) is long free && free < required)
        {
            throw new IOException($"Staging the Android containers needs {required / 1048576} MiB of free space.");
        }
        Directory.CreateDirectory(folder);
        byte[] buffer = new byte[128 * 1024];
        int done = 0;
        foreach (var group in groups)
        {
            cancellation.ThrowIfCancellationRequested();
            progress?.Report(new ProgressLine("Reading Android containers", done++, groups.Count));
            StageContainer(folder, group.Key, group.Value, buffer, cancellation);
        }
        return groups.Keys.ToArray();
    }

    private static void StageContainer(string folder, string source, List<(int Part, ZipArchiveEntry Entry)> members,
        byte[] buffer, CancellationToken cancellation)
    {
        var ordered = members.OrderBy(member => member.Part).ToArray();
        bool whole = ordered is [{ Part: -1 }];
        if (!whole && ordered.Where((member, index) => member.Part != index).Any())
        {
            throw new InvalidDataException($"The Android container {source} has missing or overlapping parts.");
        }
        string target = ExtractOutputConnection.SafeTarget(folder, source)
            ?? throw new InvalidDataException($"The Android container path is unsafe: {source}.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        foreach (var member in ordered)
        {
            ZipArchiveConnection.CopyCheckedEntry(member.Entry, output, buffer, cancellation);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Workspace export stages the original assets. Android APK export edits only its unsigned staging copy.
}
