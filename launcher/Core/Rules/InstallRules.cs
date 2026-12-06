// FILE: launcher/Core/Rules/InstallRules.cs
// WHAT: Pure decisions for detect (BUILD_PROMPT 5.2): the engine version from the Unity data header, 32 or 64 bit from the executable header, the Steam library and install folder names from Steam's KeyValues text files (a small tokenizer, not a regex), and the order of candidate folders.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/InstallSource.cs
// EDIT HERE: the header offsets and accepted formats are the constants in SETUP; the search order is Candidates.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class InstallRules
{
    private const int FormatOffset = 8;              // big-endian uint32: the serialized-file format
    private const int VersionOffset = 20;            // the engine version string, NUL-terminated (formats 9 to 21)
    private const int VersionMaximumLength = 32;
    private const uint OldestFormat = 9;
    private const uint NewestFormat = 21;
    private const int HeaderOffsetField = 0x3C;      // little-endian int32: where the PE signature starts
    private const ushort Machine32 = 0x014C;
    private const ushort Machine64 = 0x8664;
    private const string LibraryFoldersKey = "libraryfolders";
    private const string PathKey = "path";
    private const string AppStateKey = "AppState";
    private const string InstallDirectoryKey = "installdir";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The Unity serialized-file header of epic_Data\mainData: format at offset 8, version text from offset 20 up to the first NUL. Null when unreadable.
    public static string? EngineVersion(ReadOnlySpan<byte> header)
    {
        if (header.Length < VersionOffset + 1)
        {
            return null;
        }
        uint format = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(FormatOffset, 4));
        if (format < OldestFormat || format > NewestFormat)
        {
            return null;
        }
        ReadOnlySpan<byte> rest = header[VersionOffset..];
        int end = rest[..Math.Min(rest.Length, VersionMaximumLength + 1)].IndexOf((byte)0);
        if (end <= 0 || !IsPrintable(rest[..end]))
        {
            return null;
        }
        return Encoding.ASCII.GetString(rest[..end]);
    }

    private static bool IsPrintable(ReadOnlySpan<byte> text)
    {
        foreach (byte character in text)
        {
            if (character < 0x20 || character > 0x7E)
            {
                return false;
            }
        }
        return true;
    }

    // "MZ", the PE offset at 0x3C, "PE\0\0", then the machine field: 0x014C is 32-bit, 0x8664 is 64-bit, anything else is null.
    public static int? ExecutableBits(ReadOnlySpan<byte> start)
    {
        if (start.Length < HeaderOffsetField + 4 || start[0] != (byte)'M' || start[1] != (byte)'Z')
        {
            return null;
        }
        int signature = BinaryPrimitives.ReadInt32LittleEndian(start.Slice(HeaderOffsetField, 4));
        if (signature < 0 || signature > start.Length - 6 || !start.Slice(signature, 4).SequenceEqual("PE\0\0"u8))
        {
            return null;
        }
        ushort machine = BinaryPrimitives.ReadUInt16LittleEndian(start.Slice(signature + 4, 2));
        return machine switch
        {
            Machine32 => 32,
            Machine64 => 64,
            _ => null,
        };
    }

    // The library folders of steamapps\libraryfolders.vdf: the "path" of each numbered library block (the current format), or the value of each numbered
    // key (the old format, which lists only the libraries besides the Steam folder). Comments and other keys named or valued "path" are ignored.
    public static IReadOnlyList<string> SteamLibraryPaths(string libraryFoldersText)
    {
        return KeyValues(libraryFoldersText)
            .Where(pair => pair.Value is not null && pair.Parents.Count > 0 && Is(pair.Parents[0], LibraryFoldersKey)
                && ((pair.Parents.Count == 2 && IsNumber(pair.Parents[1]) && Is(pair.Key, PathKey)) || (pair.Parents.Count == 1 && IsNumber(pair.Key))))
            .Select(pair => pair.Value!)
            .Where(value => value.Length > 0)
            .ToList();
    }

    // The "installdir" of the AppState block of steamapps\appmanifest_<app id>.acf, or null; a rooted value, a drive or a "." or ".." part is refused,
    // because the folder name must stay inside steamapps\common.
    public static string? SteamInstallDirectory(string appManifestText)
    {
        string? value = KeyValues(appManifestText)
            .FirstOrDefault(pair => pair.Parents.Count == 1 && Is(pair.Parents[0], AppStateKey) && Is(pair.Key, InstallDirectoryKey) && pair.Value is not null).Value;
        bool plainName = !string.IsNullOrWhiteSpace(value) && !value.Contains(':') && !value.StartsWith('\\') && !value.StartsWith('/')
            && value.Split('\\', '/').All(part => part.Length > 0 && part != "." && part != "..");
        return plainName ? value : null;
    }

    // A Valve KeyValues text as its (enclosing block keys, key, value) entries in file order; a block's own entry has a null value. Tolerant: a stray
    // closing brace or a key with nothing after it ends the walk without an error.
    private static List<(IReadOnlyList<string> Parents, string Key, string? Value)> KeyValues(string text)
    {
        var found = new List<(IReadOnlyList<string> Parents, string Key, string? Value)>();
        var parents = new List<string>();
        List<(string Text, bool Quoted)> tokens = Tokens(text);
        int index = 0;
        while (index < tokens.Count)
        {
            (string token, bool quoted) = tokens[index];
            bool closesBlock = !quoted && token == "}";
            if ((closesBlock && parents.Count == 0) || (!closesBlock && index + 1 >= tokens.Count))
            {
                break;
            }
            if (closesBlock)
            {
                parents.RemoveAt(parents.Count - 1);
                index++;
                continue;
            }
            bool opensBlock = !tokens[index + 1].Quoted && tokens[index + 1].Text == "{";
            found.Add((parents.ToList(), token, opensBlock ? null : tokens[index + 1].Text));
            if (opensBlock)
            {
                parents.Add(token);
            }
            index += 2;
        }
        return found;
    }

    // Quoted strings (backslash escapes undone), braces, and bare words; "//" starts a comment to the end of the line.
    private static List<(string Text, bool Quoted)> Tokens(string text)
    {
        var tokens = new List<(string Text, bool Quoted)>();
        int at = 0;
        while (at < text.Length)
        {
            char next = text[at];
            if (char.IsWhiteSpace(next))
            {
                at++;
            }
            else if (next == '/' && at + 1 < text.Length && text[at + 1] == '/')
            {
                at = LineEnd(text, at);
            }
            else if (next is '{' or '}')
            {
                tokens.Add((next.ToString(), false));
                at++;
            }
            else
            {
                (string token, at) = next == '"' ? QuotedString(text, at + 1) : BareWord(text, at);
                tokens.Add((token, next == '"'));
            }
        }
        return tokens;
    }

    private static int LineEnd(string text, int at)
    {
        int end = text.IndexOf('\n', at);
        return end < 0 ? text.Length : end + 1;
    }

    private static (string Text, int Next) QuotedString(string text, int at)
    {
        var builder = new StringBuilder();
        while (at < text.Length && text[at] != '"')
        {
            bool escaped = text[at] == '\\' && at + 1 < text.Length;
            builder.Append(escaped ? text[at + 1] : text[at]);
            at += escaped ? 2 : 1;
        }
        return (builder.ToString(), at + 1);
    }

    private static (string Text, int Next) BareWord(string text, int at)
    {
        int start = at;
        while (at < text.Length && !char.IsWhiteSpace(text[at]) && text[at] is not ('{' or '}' or '"'))
        {
            at++;
        }
        return (text[start..at], at);
    }

    private static bool Is(string value, string expected) => string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);

    private static bool IsNumber(string value) => value.Length > 0 && value.All(char.IsAsciiDigit);

    // An argument is used alone. Without one: the last used folder first, then each Steam folder; duplicates (case, slashes, a trailing separator) removed.
    public static IReadOnlyList<(string Folder, InstallSource Source)> Candidates(string? argument, string? lastUsed, IReadOnlyList<string> steamFolders)
    {
        if (!string.IsNullOrWhiteSpace(argument))
        {
            return [(argument, InstallSource.Argument)];
        }
        var candidates = new List<(string Folder, InstallSource Source)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(lastUsed) && seen.Add(Comparable(lastUsed)))
        {
            candidates.Add((lastUsed, InstallSource.LastUsed));
        }
        foreach (string folder in steamFolders.Where(folder => !string.IsNullOrWhiteSpace(folder)))
        {
            if (seen.Add(Comparable(folder)))
            {
                candidates.Add((folder, InstallSource.SteamLibrary));
            }
        }
        return candidates;
    }

    private static string Comparable(string folder)
    {
        return folder.Replace('/', '\\').TrimEnd('\\');
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/InstallActions.cs)
}
