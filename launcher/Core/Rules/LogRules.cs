// FILE: launcher/Core/Rules/LogRules.cs
// WHAT: Pure decisions for the Logs screen (BUILD_PROMPT 5.8): the text of a log's raw end (its encoding), the kind of a log line (plain, ok, warn, dim), the last lines of a log text with each line's length capped, and where a filter matches in a line.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/LogLine.cs, launcher/Core/Shapes/LogLineKind.cs
// EDIT HERE: the words that make a line dim, ok or warn are the lists in SETUP, checked in that order (the first match wins); the byte and line limits are the constants there.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class LogRules
{
    public const int MaximumLines = 2000;
    public const int MaximumBytes = 2 * 1024 * 1024;          // only the end of a log is read, whatever its size
    public const int MaximumLineLength = 4096;                // a longer line is cut and ends with an ellipsis
    private const char Ellipsis = '…';
    private static readonly string[] DimStarts = ["Platform assembly:", "Loading ", "(Filename:"];
    private static readonly string[] OkMarks = ["[validate] all", "verified"];
    private const string ReportMark = "[report]";
    private const string NoneFailed = " 0 failed";
    // ": no-op" is the wording of a patch that changed nothing (the concept's ISS-003 line); "-> no-op" is a patch that deliberately makes a method do nothing.
    private static readonly string[] WarnMarks = ["error", "exception", "warning", "[NetGuard] blocked", "failed", ": no-op"];
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The text of a log's raw end (FileSystemConnection.ReadEnd): the byte-order mark of head picks UTF-8 or UTF-16; without one, many zero bytes mean
    // UTF-16, valid UTF-8 is UTF-8 and anything else is read as Latin-1. When the end does not start at the beginning of the file (whole false), its
    // first, partial line is dropped.
    public static string Decode(byte[] head, byte[] tail, bool whole)
    {
        Encoding encoding = EncodingOf(head, tail, out int markLength);
        byte[] body = whole ? tail[Math.Min(markLength, tail.Length)..] : AfterFirstLineBreak(tail, encoding);
        if (encoding is not UTF8Encoding)
        {
            return encoding.GetString(body);
        }
        try
        {
            return StrictUtf8.GetString(body);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(body);
        }
    }

    private static Encoding EncodingOf(byte[] head, byte[] tail, out int markLength)
    {
        markLength = head is [0xEF, 0xBB, 0xBF, ..] ? 3 : head is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] ? 2 : 0;
        if (head is [0xFF, 0xFE, ..])
        {
            return Encoding.Unicode;
        }
        if (head is [0xFE, 0xFF, ..])
        {
            return Encoding.BigEndianUnicode;
        }
        if (markLength > 0 || tail.Length < 2)
        {
            return Encoding.UTF8;
        }
        int oddZeros = Enumerable.Range(0, tail.Length).Count(index => index % 2 == 1 && tail[index] == 0);
        int evenZeros = Enumerable.Range(0, tail.Length).Count(index => index % 2 == 0 && tail[index] == 0);
        return oddZeros > tail.Length / 4 ? Encoding.Unicode : evenZeros > tail.Length / 4 ? Encoding.BigEndianUnicode : Encoding.UTF8;
    }

    // The bytes after the first line break (a line feed, two bytes wide in UTF-16 and aligned to them); empty when there is none.
    private static byte[] AfterFirstLineBreak(byte[] tail, Encoding encoding)
    {
        int width = encoding is UnicodeEncoding ? 2 : 1;
        int high = encoding.Equals(Encoding.BigEndianUnicode) ? 1 : 0;
        for (int index = 0; index + width <= tail.Length; index += width)
        {
            bool lineFeed = width == 1 ? tail[index] == 0x0A : tail[index + high] == 0x0A && tail[index + 1 - high] == 0;
            if (lineFeed)
            {
                return tail[(index + width)..];
            }
        }
        return [];
    }

    // Dim (Unity's assembly and loading noise, blank lines), then ok (a clean patcher report or validation, "verified"), then warn, else plain.
    public static LogLineKind Classify(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || DimStarts.Any(start => line.StartsWith(start, StringComparison.Ordinal)))
        {
            return LogLineKind.Dim;
        }
        bool cleanReport = line.Contains(ReportMark, StringComparison.Ordinal) && line.Contains(NoneFailed, StringComparison.Ordinal);
        if (cleanReport || OkMarks.Any(mark => line.Contains(mark, StringComparison.OrdinalIgnoreCase)))
        {
            return LogLineKind.Ok;
        }
        return WarnMarks.Any(mark => line.Contains(mark, StringComparison.OrdinalIgnoreCase)) ? LogLineKind.Warn : LogLineKind.Plain;
    }

    // The last maximumLines lines of the text (split on \n, a trailing \r removed, the empty piece after a final newline dropped), each cut to
    // MaximumLineLength characters and classified.
    public static (IReadOnlyList<LogLine> Lines, bool Truncated) Lines(string text, int maximumLines)
    {
        var pieces = text.Split('\n').Select(piece => piece.TrimEnd('\r')).ToList();
        if (pieces.Count > 0 && pieces[^1].Length == 0)
        {
            pieces.RemoveAt(pieces.Count - 1);
        }
        bool truncated = pieces.Count > maximumLines;
        var kept = truncated ? pieces.Skip(pieces.Count - maximumLines) : pieces;
        return (kept.Select(Capped).Select(piece => new LogLine(Classify(piece), piece)).ToList(), truncated);
    }

    private static string Capped(string line)
    {
        return line.Length <= MaximumLineLength ? line : line[..(MaximumLineLength - 1)] + Ellipsis;
    }

    // Every (start, length) where the filter occurs in the line, case-insensitive and non-overlapping, left to right; none for an empty filter.
    public static IReadOnlyList<(int Start, int Length)> Matches(string line, string filter)
    {
        var found = new List<(int Start, int Length)>();
        if (filter.Length == 0)
        {
            return found;
        }
        int at = line.IndexOf(filter, StringComparison.OrdinalIgnoreCase);
        while (at >= 0)
        {
            found.Add((at, filter.Length));
            at = line.IndexOf(filter, at + filter.Length, StringComparison.OrdinalIgnoreCase);
        }
        return found;
    }

    // The lines that contain the filter (all of them for an empty filter), in order, each with its match ranges.
    public static IReadOnlyList<(LogLine Line, IReadOnlyList<(int Start, int Length)> Matches)> Filter(IReadOnlyList<LogLine> lines, string filter)
    {
        return lines
            .Select(line => (Line: line, Matches: Matches(line.Text, filter)))
            .Where(pair => filter.Length == 0 || pair.Matches.Count > 0)
            .ToList();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LogsActions.cs)
}
