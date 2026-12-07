// FILE: launcher/Core/Rules/SaveRules.cs
// WHAT: Pure decisions about one save (launcher/ARCHITECTURE.md section 7, Phase 3 canonical comparison): the lines of a reg.exe export split as Python's str.splitlines (for the hashes) and as reg.exe reads them (for imports), the canonical sorted lines of restoration/tools/saveload.py _reg_lines, their SHA-256 (of text it is handed), the file's root key, whether a .reg file is a single-key export reg.exe can import back, the copy of it moved to another key, the key-independent values variant, the value count, a save's fingerprint, when two fingerprints are the same save, the had_key.txt text, the GAME_RUNNING refusal of a save write, and the progress step names of every save and profile operation.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/ErrorCode.cs
// EDIT HERE: the line breaks Python splits on are LineBreaks in SETUP; the step names are the constants in SETUP (mirrored in launcher/Core/Actions/SavesActions.cs for the screens).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class SaveRules
{
    public const string HeaderLine = "Windows Registry Editor Version 5.00";
    public const string AnyRoot = "*";
    // The progress steps of the save and profile operations (BUILD_PROMPT 7.1); the sentinel's step uses the same words.
    public const string BackingUp = "backing-up";
    public const string CheckingBackup = "checking-backup";
    public const string Exporting = "exporting";
    public const string WritingSave = "writing-save";
    public const string CheckingSave = "checking-save";
    public const string PuttingBack = "putting-back";
    public const string StoringSlot = "storing-slot";
    public const string Copying = "copying";
    private const string HadKeyYes = "1";
    private const string HadKeyNo = "0";
    private const string GameRunningMessage = "Close the game first: epic.exe is running. The save was not touched.";
    // Python's str.splitlines breaks on these (\r\n counts once): \n \r \v \f \x1c \x1d \x1e \x85 \u2028 \u2029.
    private static readonly char[] LineBreaks = ['\n', '\r', '\v', '\f', '\x1c', '\x1d', '\x1e', '\x85', '\u2028', '\u2029'];
    // reg.exe's own line breaks, without and with the break kept (Split with a group keeps the separators).
    private static readonly Regex RegistryBreak = new("\r\n|\r|\n");
    private static readonly Regex RegistryBreakKept = new("(\r\n|\r|\n)");

    // A first launch: no key, no eeh_local.db.
    public static SaveFingerprint FirstLaunch { get; } = new(false, 0, null, null, null);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The lines of a text exactly as Python's str.splitlines(): no line-break characters kept, "\r\n" is one break, no empty last line after a final break.
    public static IReadOnlyList<string> SplitLines(string text)
    {
        var lines = new List<string>();
        int start = 0;
        int index = 0;
        while (index < text.Length)
        {
            char current = text[index];
            if (Array.IndexOf(LineBreaks, current) < 0)
            {
                index++;
                continue;
            }
            lines.Add(text[start..index]);
            index += current == '\r' && index + 1 < text.Length && text[index + 1] == '\n' ? 2 : 1;
            start = index;
        }
        if (start < text.Length)
        {
            lines.Add(text[start..]);
        }
        return lines;
    }

    // saveload.py _reg_lines: sorted(l for l in text.splitlines()[1:] if l.strip()), with ordinal sorting (Python compares code points).
    public static IReadOnlyList<string> CanonicalLines(string registryText)
    {
        return SplitLines(registryText).Skip(1).Where(line => !IsBlank(line)).OrderBy(line => line, StringComparer.Ordinal).ToList();
    }

    // Python's str.strip() whitespace: .NET white space plus the four separators \x1c to \x1f.
    private static bool IsBlank(string line)
    {
        return line.All(character => char.IsWhiteSpace(character) || character is >= '\x1c' and <= '\x1f');
    }

    // SHA-256 of the lines joined with "\n", UTF-8, upper-case hex (the hash restoration/tools and the core both print).
    public static string LinesSha256(IReadOnlyList<string> lines)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
    }

    // The lines as reg.exe reads a .reg file: broken at "\r\n", "\r" and "\n" only (a U+2028 or U+0085 inside a value is not a break for reg.exe;
    // proved on a scratch key in the Phase 3 fix stage).
    public static IReadOnlyList<string> RegistryLines(string registryText) => RegistryBreak.Split(registryText);

    // The key named by the file's first bracket line ("[HKEY_CURRENT_USER\...]" gives "HKEY_CURRENT_USER\..."); null when there is none.
    public static string? RootKeyOf(string registryText)
    {
        string? first = RegistryLines(registryText).Skip(1).FirstOrDefault(IsBracketLine);
        return first is null ? null : KeyOf(first);
    }

    // Why the core must not import this text, or null: the first line must be the reg.exe header, there must be a key line, no key line may delete a
    // key ("[-..."), every key line must be the root key or below it (backslash boundary, case ignored), and every other line must be a whole value
    // line or a continuation (LineProblem): reg.exe exports a text value holding a line break as it is, and cannot import it back.
    public static string? RegistryProblem(string registryText)
    {
        IReadOnlyList<string> lines = RegistryLines(registryText);
        if (lines.Count == 0 || lines[0].Trim() != HeaderLine)
        {
            return "It is not a reg.exe export (the first line is not \"" + HeaderLine + "\").";
        }
        List<string> keys = lines.Skip(1).Where(IsBracketLine).Select(KeyOf).ToList();
        if (keys.Count == 0)
        {
            return "It names no registry key.";
        }
        if (keys.Any(key => key.StartsWith('-')))
        {
            return "It holds a line that deletes a registry key.";
        }
        string root = keys[0];
        return keys.All(key => IsAtOrBelow(key, root)) ? LineProblem(lines) : "It names a registry key outside its first key " + root + ".";
    }

    // The first line that is not a key line, a whole value line ("name"=data or @=data, a text value closed on its own line) or the continuation of
    // a hex value ending in "\"; blank lines pass.
    private static string? LineProblem(IReadOnlyList<string> lines)
    {
        bool continuing = false;
        for (int index = 1; index < lines.Count; index++)
        {
            string line = lines[index];
            bool indented = line.Length > 0 && char.IsWhiteSpace(line[0]);
            if (continuing ? !indented : !(string.IsNullOrWhiteSpace(line) || IsWholeKeyLine(line) || IsWholeValueLine(line)))
            {
                return $"Line {index + 1} is not a whole registry line: a text value holds a line break, which reg.exe cannot import back.";
            }
            continuing = (continuing || line.StartsWith('"') || line.StartsWith("@=", StringComparison.Ordinal)) && line.TrimEnd().EndsWith('\\');
        }
        return null;
    }

    private static bool IsWholeKeyLine(string line) => IsBracketLine(line) && line.TrimEnd().EndsWith(']');

    // "name"=data or @=data, where a text data ("...") closes exactly at the end of the line.
    private static bool IsWholeValueLine(string line)
    {
        int equals = line.StartsWith("@=", StringComparison.Ordinal) ? 1 : line.StartsWith('"') ? ClosingQuote(line) + 1 : -1;
        if (equals <= 0 || equals >= line.Length || line[equals] != '=')
        {
            return false;
        }
        string data = line[(equals + 1)..];
        return !data.StartsWith('"') || ClosingQuote(data) == data.Length - 1;
    }

    // The index of the quote that closes the quoted text starting at index 0 (\" and \\ are escapes); -1 when it does not close.
    private static int ClosingQuote(string text)
    {
        for (int index = 1; index < text.Length; index++)
        {
            if (text[index] == '\\')
            {
                index++;
            }
            else if (text[index] == '"')
            {
                return index;
            }
        }
        return -1;
    }

    // The text to import into targetFullKey (HKEY_CURRENT_USER\...): the checked export with every key line moved from its root to the target, line
    // endings kept; or why there is none (RegistryProblem of the source, or a copy that does not name the target).
    public static (string? Text, string? Problem) Retargeted(string registryText, string targetFullKey)
    {
        string? problem = RegistryProblem(registryText);
        if (problem is not null)
        {
            return (null, problem);
        }
        string root = RootKeyOf(registryText)!;
        string[] pieces = RegistryBreakKept.Split(registryText);
        for (int index = 2; index < pieces.Length; index += 2)
        {
            pieces[index] = IsBracketLine(pieces[index]) ? "[" + targetFullKey + KeyOf(pieces[index])[root.Length..] + "]" : pieces[index];
        }
        string copy = string.Concat(pieces);
        bool named = RegistryProblem(copy) is null && string.Equals(RootKeyOf(copy), targetFullKey, StringComparison.OrdinalIgnoreCase);
        return named ? (copy, null) : (null, "The rewritten copy does not name only the key " + targetFullKey + ".");
    }

    // The refusal of every save write while any epic.exe runs (the save is per Windows user, so any copy of the game writes it).
    public static (ErrorCode Code, string Message) GameRunningRefusal => (ErrorCode.GameRunning, GameRunningMessage);

    public static bool IsAtOrBelow(string key, string root)
    {
        return string.Equals(key, root, StringComparison.OrdinalIgnoreCase) || key.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
    }

    // The lines with each key line's root replaced ("[root\Sub]" with root "*" gives "[*\Sub]"), sorted again ordinally.
    public static IReadOnlyList<string> RootReplaced(IReadOnlyList<string> lines, string root, string replacement)
    {
        return lines.Select(line => IsBracketLine(line) && IsAtOrBelow(KeyOf(line), root) ? "[" + replacement + KeyOf(line)[root.Length..] + "]" : line)
            .OrderBy(line => line, StringComparer.Ordinal)
            .ToList();
    }

    // Value lines: a quoted name or the default value "@="; continuation lines start with spaces and key lines with "[".
    public static int ValueCount(IReadOnlyList<string> lines)
    {
        return lines.Count(line => line.StartsWith('"') || line.StartsWith("@=", StringComparison.Ordinal));
    }

    // The fingerprint of a save: registryText null means the key did not exist; databaseSha256 null means no eeh_local.db.
    public static SaveFingerprint FingerprintOf(string? registryText, string? databaseSha256)
    {
        if (registryText is null)
        {
            return FirstLaunch with { DatabaseSha256 = databaseSha256 };
        }
        IReadOnlyList<string> lines = CanonicalLines(registryText);
        string root = RootKeyOf(registryText) ?? string.Empty;
        string values = LinesSha256(root.Length == 0 ? lines : RootReplaced(lines, root, AnyRoot));
        return new SaveFingerprint(true, ValueCount(lines), LinesSha256(lines), values, databaseSha256);
    }

    // Same save: key presence, the key-independent registry hash and the eeh_local.db hash (or its absence) are equal.
    public static bool SameSave(SaveFingerprint expected, SaveFingerprint actual)
    {
        return expected.HadKey == actual.HadKey
            && string.Equals(expected.RegistryValuesSha256, actual.RegistryValuesSha256, StringComparison.OrdinalIgnoreCase)
            && string.Equals(expected.DatabaseSha256, actual.DatabaseSha256, StringComparison.OrdinalIgnoreCase);
    }

    // had_key.txt holds "1" or "0", no newline (SaveGuard's export_save).
    public static string HadKeyText(bool hadKey) => hadKey ? HadKeyYes : HadKeyNo;

    public static bool? ParseHadKey(string? text)
    {
        string? trimmed = text?.Trim();
        return trimmed == HadKeyYes ? true : trimmed == HadKeyNo ? false : null;
    }

    private static bool IsBracketLine(string line) => line.StartsWith('[');

    // "[key]" gives "key" (up to the last "]"; a line without one gives everything after "[").
    private static string KeyOf(string bracketLine)
    {
        int end = bracketLine.LastIndexOf(']');
        return end > 0 ? bracketLine[1..end] : bracketLine[1..];
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the save actions and launcher/Tests/Rules/SaveRulesTests.cs)
}
