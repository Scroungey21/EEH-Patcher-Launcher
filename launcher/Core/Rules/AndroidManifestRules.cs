// FILE: launcher/Core/Rules/AndroidManifestRules.cs
// WHAT: Reads package identity and declared SDK levels from binary AndroidManifest.xml and removes specified permission declarations for offline export. Pure: no file is opened here. Names are compared in place and the string pool is never decoded as a whole.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/AndroidManifestFacts.cs
// EDIT HERE: the chunk types, resource ids, the value length cap and sentences are the constants in SETUP; the format is described in launcher/ARCHITECTURE.md section 9 "binary manifest".
// WHY LONG: identity reading, SDK diagnostics and permission handling share the same bounded binary XML primitives.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using EEH.Core.Shapes;
using PoolView = (int Table, int Count, int Strings, int End, bool Utf8);

namespace EEH.Core.Rules;

public static class AndroidManifestRules
{
    public const int MaximumBytes = 4 * 1024 * 1024;
    public const int MaximumValueCharacters = 1024;
    private const int ChunkHeaderBytes = 8;
    private const ushort XmlType = 0x0003;
    private const ushort PoolType = 0x0001;
    private const ushort ResourceMapType = 0x0180;
    private const ushort StartElementType = 0x0102;
    private const ushort EndElementType = 0x0103;
    private const int PoolHeaderBytes = 28;
    private const int ElementExtensionBytes = 20;
    private const int AttributeBytes = 20;
    private const uint NoIndex = 0xFFFFFFFF;
    private const uint Utf8Flag = 0x100;
    private const uint VersionCodeId = 0x0101021B;
    private const uint VersionNameId = 0x0101021C;
    private const uint MinimumSdkId = 0x0101020C;
    private const uint TargetSdkId = 0x01010270;
    private const byte StringType = 0x03;
    private const byte DecimalType = 0x10;
    private const byte HexType = 0x11;
    private const string AndroidNamespace = "http://schemas.android.com/apk/res/android";
    private const string ManifestElement = "manifest";
    private const string TooLarge = "its AndroidManifest.xml is larger than 4 MiB";
    private const string NotBinary = "its AndroidManifest.xml is not a binary Android manifest";
    private const string Damaged = "its AndroidManifest.xml is damaged or cut short";
    private const string NoManifestElement = "its AndroidManifest.xml has no <manifest> element";
    private const string NoPackage = "its AndroidManifest.xml does not name its package";
    private const string NoVersionCode = "its AndroidManifest.xml does not give a version code above 0";
    private const string NoVersionName = "its AndroidManifest.xml does not give a version name";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The facts of the first <manifest> element, or the problem (the caller puts the file name in front: "<name>: <problem>").
    public static (AndroidManifestFacts? Facts, string? Problem) Read(byte[] bytes)
    {
        if (bytes.Length > MaximumBytes)
        {
            return (null, TooLarge);
        }
        if (bytes.Length < ChunkHeaderBytes || U16(bytes, 0) != XmlType || U16(bytes, 2) < ChunkHeaderBytes || U32(bytes, 4) > bytes.Length)
        {
            return (null, NotBinary);
        }
        return Walk(bytes, U16(bytes, 2), (int)U32(bytes, 4));
    }

    // SDK defaults are valid only after a complete manifest has been seen. A damaged tree, duplicate
    // declaration or nonnumeric API value leaves the affected evidence unknown.
    // WHY LONG: a single bounded traversal verifies paired elements and the direct-child SDK declaration.
    public static (int? MinimumSdk, int? TargetSdk) ReadSdkRequirements(byte[] bytes)
    {
        if (Read(bytes).Facts is null || U32(bytes, 4) != bytes.Length) return (null, null);

        PoolView? pool = null;
        uint[] map = [];
        var elements = new Stack<(uint Space, uint Name)>();
        (int? MinimumSdk, int? TargetSdk) requirements = (1, 1);
        bool rootSeen = false;
        bool sdkSeen = false;
        for (int offset = U16(bytes, 2); offset < bytes.Length;)
        {
            if (ChunkAt(bytes, offset, bytes.Length) is not (ushort type, int header, int size)) return (null, null);
            int end = offset + size;
            int extension = offset + header;
            if (type == PoolType && (pool = ReadPool(bytes, offset, header, size)) is null) return (null, null);
            if (type == ResourceMapType) map = ReadResourceMap(bytes, extension, end);
            if (type == StartElementType)
            {
                if (pool is not PoolView strings || extension + ElementExtensionBytes > end) return (null, null);
                var element = (Space: U32(bytes, extension), Name: U32(bytes, extension + 4));
                if (elements.Count == 0)
                {
                    if (rootSeen || element.Space != NoIndex || !Is(bytes, strings, element.Name, ManifestElement)) return (null, null);
                    rootSeen = true;
                }
                if (elements.Count == 1 && element.Space == NoIndex && Is(bytes, strings, element.Name, "uses-sdk"))
                {
                    if (sdkSeen) return (null, null);
                    sdkSeen = true;
                    requirements = ReadSdkValues(bytes, extension, end, strings, map);
                }
                elements.Push(element);
            }
            else if (type == EndElementType)
            {
                if (extension + 8 > end || !elements.TryPop(out var element) ||
                    element != (U32(bytes, extension), U32(bytes, extension + 4))) return (null, null);
            }
            offset = end;
        }
        return rootSeen && elements.Count == 0 ? requirements : (null, null);
    }

    private static (int? MinimumSdk, int? TargetSdk) ReadSdkValues(byte[] bytes, int extension, int end, PoolView pool, uint[] map)
    {
        int start = extension + U16(bytes, extension + 8);
        int width = U16(bytes, extension + 10);
        int count = U16(bytes, extension + 12);
        if (start < extension + ElementExtensionBytes || width < AttributeBytes || (long)start + (long)width * count > end)
            return (null, null);

        const string minimum = "minSdkVersion";
        const string target = "targetSdkVersion";
        var values = new Dictionary<string, int?>(StringComparer.Ordinal);
        for (int index = 0; index < count; index++)
        {
            int at = start + index * width;
            if (!Is(bytes, pool, U32(bytes, at), AndroidNamespace)) continue;
            uint name = U32(bytes, at + 4);
            uint resource = name < map.Length ? map[name] : 0;
            string? key = resource == MinimumSdkId || (resource == 0 && Is(bytes, pool, name, minimum)) ? minimum
                : resource == TargetSdkId || (resource == 0 && Is(bytes, pool, name, target)) ? target : null;
            if (key is not null && !values.TryAdd(key, SdkValue(bytes, at, pool))) return (null, null);
        }
        int? min = values.GetValueOrDefault(minimum, 1);
        return (min, values.GetValueOrDefault(target, min));
    }

    private static int? SdkValue(byte[] bytes, int at, PoolView pool)
    {
        byte type = bytes[at + 15];
        if (type is not (DecimalType or HexType or StringType)) return null;
        string? value = ValueText(bytes, type, U32(bytes, at + 16), U32(bytes, at + 8), pool);
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int api) && api > 0 ? api : null;
    }

    // Remove complete permission elements and retain the original pool, resource IDs and all other XML nodes.
    // WHY LONG: one walk tracks the root depth, string pool and paired start/end nodes before copying the kept bytes.
    public static (byte[]? Manifest, string? Problem) RemovePermissions(byte[] bytes, IReadOnlySet<string> permissions)
    {
        if (Read(bytes).Problem is string problem) return (null, problem);
        int cursor = U16(bytes, 2);
        int end = (int)U32(bytes, 4);
        if (end != bytes.Length) return (null, Damaged);

        PoolView? pool = null;
        int depth = 0;
        var removed = new List<(int Start, int End)>();
        var matched = new HashSet<string>(StringComparer.Ordinal);
        while (cursor < end)
        {
            if (ChunkAt(bytes, cursor, end) is not (ushort type, int header, int size))
                return (null, Damaged);

            int next = cursor + size;
            int element = cursor + header;
            if (type == PoolType)
            {
                pool = ReadPool(bytes, cursor, header, size);
                if (pool is null) return (null, Damaged);
            }
            else if (type == StartElementType)
            {
                if (pool is not PoolView strings || element + ElementExtensionBytes > next)
                    return (null, Damaged);
                uint name = U32(bytes, element + 4);
                if (depth == 1 && (Is(bytes, strings, name, "uses-permission") ||
                    Is(bytes, strings, name, "uses-permission-sdk-23") || Is(bytes, strings, name, "uses-permission-sdk-m")) &&
                    PermissionName(bytes, element, next, strings) is string permission && permissions.Contains(permission))
                {
                    if (ChunkAt(bytes, next, end) is not (EndElementType, int closeHeader, int closeSize) ||
                        closeHeader + 8 > closeSize || U32(bytes, next + closeHeader + 4) != name)
                        return (null, Damaged);
                    removed.Add((cursor, next + closeSize));
                    matched.Add(permission);
                    cursor = next + closeSize;
                    continue;
                }
                depth++;
            }
            else if (type == EndElementType)
            {
                if (--depth < 0) return (null, Damaged);
            }
            cursor = next;
        }
        if (depth != 0) return (null, Damaged);
        if (matched.Count != permissions.Count) return (null, "its expected permission declarations are missing");
        if (removed.Count == 0) return (bytes, null);

        var result = new byte[end - removed.Sum(span => span.End - span.Start)];
        int source = 0;
        int destination = 0;
        foreach (var span in removed)
        {
            int length = span.Start - source;
            bytes.AsSpan(source, length).CopyTo(result.AsSpan(destination));
            destination += length;
            source = span.End;
        }
        bytes.AsSpan(source).CopyTo(result.AsSpan(destination));
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), (uint)result.Length);
        return (result, null);
    }

    private static string? PermissionName(byte[] bytes, int element, int end, PoolView pool)
    {
        int start = element + U16(bytes, element + 8);
        int width = U16(bytes, element + 10);
        int count = U16(bytes, element + 12);
        if (start < element + ElementExtensionBytes || width < AttributeBytes || (long)start + (long)width * count > end)
            return null;
        for (int index = 0; index < count; index++)
        {
            int attribute = start + index * width;
            if (Is(bytes, pool, U32(bytes, attribute), AndroidNamespace) &&
                Is(bytes, pool, U32(bytes, attribute + 4), "name"))
                return ValueText(bytes, bytes[attribute + 15], U32(bytes, attribute + 16), U32(bytes, attribute + 8), pool);
        }
        return null;
    }

    // Walks the chunks after the file header: the string pool and resource map are kept, the first start element must be <manifest>.
    private static (AndroidManifestFacts? Facts, string? Problem) Walk(byte[] bytes, int offset, int end)
    {
        PoolView? pool = null;
        uint[] map = [];
        while (offset < end)
        {
            if (ChunkAt(bytes, offset, end) is not (ushort type, int header, int size))
            {
                return (null, Damaged);
            }
            if (type == StartElementType)
            {
                return pool is not PoolView strings ? (null, Damaged) : ReadManifest(bytes, offset + header, offset + size, strings, map);
            }
            if (type == PoolType && (pool = ReadPool(bytes, offset, header, size)) is null)
            {
                return (null, Damaged);
            }
            map = type == ResourceMapType ? ReadResourceMap(bytes, offset + header, offset + size) : map;
            offset += size;
        }
        return (null, NoManifestElement);
    }

    // A chunk's type, header size and total size, or null when the header or the chunk does not fit before end.
    private static (ushort Type, int Header, int Size)? ChunkAt(byte[] bytes, int offset, int end)
    {
        if (offset < 0 || offset + ChunkHeaderBytes > end)
        {
            return null;
        }
        int header = U16(bytes, offset + 2);
        long size = U32(bytes, offset + 4);
        return header < ChunkHeaderBytes || size < header || offset + size > end ? null : (U16(bytes, offset), header, (int)size);
    }

    // The pool's layout (UTF-16 or UTF-8), or null when the header, an offset or a length leaves the chunk. Every string is checked here, none is decoded.
    private static PoolView? ReadPool(byte[] bytes, int chunk, int header, int size)
    {
        int chunkEnd = chunk + size;
        if (header < PoolHeaderBytes)
        {
            return null;
        }
        long count = U32(bytes, chunk + 8);
        bool utf8 = (U32(bytes, chunk + 16) & Utf8Flag) != 0;
        long stringsStart = chunk + (long)U32(bytes, chunk + 20);
        if (count > size / 4 || chunk + header + count * 4 > chunkEnd || stringsStart > chunkEnd)
        {
            return null;
        }
        PoolView pool = (chunk + header, (int)count, (int)stringsStart, chunkEnd, utf8);
        for (uint index = 0; index < count; index++)
        {
            if (SpanOf(bytes, pool, index) is null)
            {
                return null;
            }
        }
        return pool;
    }

    // Where pool string index's encoded data starts, its byte count and its character count; null for an index outside the pool or a string that leaves it.
    private static (int Start, int Bytes, int Characters)? SpanOf(byte[] bytes, PoolView pool, uint index)
    {
        if (index >= pool.Count)
        {
            return null;
        }
        long start = pool.Strings + (long)U32(bytes, pool.Table + (int)index * 4);
        return start >= pool.End ? null : pool.Utf8 ? Utf8Span(bytes, (int)start, pool.End) : Utf16Span(bytes, (int)start, pool.End);
    }

    // A UTF-16 pool string: a uint16 length (two when the high bit is set) then that many UTF-16 units.
    private static (int Start, int Bytes, int Characters)? Utf16Span(byte[] bytes, int position, int end)
    {
        if (position + 2 > end)
        {
            return null;
        }
        long length = U16(bytes, position);
        position += 2;
        if ((length & 0x8000) != 0)
        {
            if (position + 2 > end)
            {
                return null;
            }
            length = ((length & 0x7FFF) << 16) | U16(bytes, position);
            position += 2;
        }
        return position + length * 2 > end ? null : (position, (int)length * 2, (int)length);
    }

    // A UTF-8 pool string: its UTF-16 length and its UTF-8 byte length, each one byte or two when the high bit is set, then the bytes.
    private static (int Start, int Bytes, int Characters)? Utf8Span(byte[] bytes, int position, int end)
    {
        (int characters, int afterCharacters)? first = Utf8Length(bytes, position, end);
        (int length, int afterLength)? second = first is null ? null : Utf8Length(bytes, first.Value.afterCharacters, end);
        if (second is not (int length, int start))
        {
            return null;
        }
        return start + length > end ? null : (start, length, first!.Value.characters);
    }

    private static (int Value, int After)? Utf8Length(byte[] bytes, int position, int end)
    {
        if (position >= end)
        {
            return null;
        }
        int value = bytes[position];
        if ((value & 0x80) == 0)
        {
            return (value, position + 1);
        }
        return position + 1 >= end ? null : (((value & 0x7F) << 8) | bytes[position + 1], position + 2);
    }

    // True when pool string index is exactly expected (an ASCII name of this file, so one UTF-8 byte or one UTF-16 unit per character); compared unit by
    // unit in place, lengths first, so nothing is decoded or allocated, however long the string or however many attributes ask.
    private static bool Is(byte[] bytes, PoolView pool, uint index, string expected)
    {
        int width = pool.Utf8 ? 1 : 2;
        if (SpanOf(bytes, pool, index) is not (int start, int count, int characters) || characters != expected.Length || count != expected.Length * width)
        {
            return false;
        }
        for (int position = 0; position < expected.Length; position++)
        {
            int unit = pool.Utf8 ? bytes[start + position] : U16(bytes, start + position * 2);
            if (unit != expected[position])
            {
                return false;
            }
        }
        return true;
    }

    // Pool string index decoded, or null outside the pool or above MaximumValueCharacters (a package or a version name is never that long).
    private static string? Text(byte[] bytes, PoolView pool, uint index)
    {
        if (SpanOf(bytes, pool, index) is not (int start, int count, int characters) || characters > MaximumValueCharacters || count > MaximumValueCharacters * 4)
        {
            return null;
        }
        return (pool.Utf8 ? Encoding.UTF8 : Encoding.Unicode).GetString(bytes, start, count);
    }

    // The resource ids of the map chunk; id[i] belongs to string i.
    private static uint[] ReadResourceMap(byte[] bytes, int start, int end)
    {
        var ids = new uint[Math.Max(0, (end - start) / 4)];
        for (int index = 0; index < ids.Length; index++)
        {
            ids[index] = U32(bytes, start + index * 4);
        }
        return ids;
    }

    // The <manifest> element's attributes: the element extension starts at ext (after the 16-byte node header) and the chunk ends at end. A value is
    // decoded only for the first attribute of each of the four keys.
    private static (AndroidManifestFacts? Facts, string? Problem) ReadManifest(byte[] bytes, int ext, int end, PoolView pool, uint[] map)
    {
        if (ext + ElementExtensionBytes > end)
        {
            return (null, Damaged);
        }
        if (!Is(bytes, pool, U32(bytes, ext + 4), ManifestElement))
        {
            return (null, NoManifestElement);
        }
        int start = ext + U16(bytes, ext + 8);
        int width = U16(bytes, ext + 10);
        int count = U16(bytes, ext + 12);
        if (width < AttributeBytes || (long)start + (long)width * count > end)
        {
            return (null, Damaged);
        }
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int index = 0; index < count; index++)
        {
            int at = start + index * width;
            if (KeyAt(bytes, at, pool, map) is string key && !values.ContainsKey(key)
                && ValueText(bytes, bytes[at + 15], U32(bytes, at + 16), U32(bytes, at + 8), pool) is string value)
            {
                values[key] = value;
            }
        }
        return FactsOf(values);
    }

    // Which of the four keys the attribute at "at" is: versionCode and versionName by resource id first, by name in the android namespace second; package
    // and split by name with no namespace; null for any other attribute.
    private static string? KeyAt(byte[] bytes, int at, PoolView pool, uint[] map)
    {
        uint space = U32(bytes, at);
        uint name = U32(bytes, at + 4);
        uint resource = name < map.Length ? map[name] : 0;
        bool android = resource == 0 && space != NoIndex && Is(bytes, pool, space, AndroidNamespace);
        return resource == VersionCodeId || (android && Is(bytes, pool, name, "versionCode")) ? "versionCode"
            : resource == VersionNameId || (android && Is(bytes, pool, name, "versionName")) ? "versionName"
            : space == NoIndex && Is(bytes, pool, name, "package") ? "package"
            : space == NoIndex && Is(bytes, pool, name, "split") ? "split"
            : null;
    }

    // A typed value as text: an int (decimal or hex type) as its decimal digits, a string from the pool; otherwise the raw string if there is one.
    private static string? ValueText(byte[] bytes, byte type, uint data, uint raw, PoolView pool)
    {
        return type is DecimalType or HexType ? ((int)data).ToString(CultureInfo.InvariantCulture)
            : type == StringType ? Text(bytes, pool, data)
            : Text(bytes, pool, raw);
    }

    private static (AndroidManifestFacts? Facts, string? Problem) FactsOf(IReadOnlyDictionary<string, string> values)
    {
        if (!values.TryGetValue("package", out string? package) || string.IsNullOrWhiteSpace(package))
        {
            return (null, NoPackage);
        }
        if (!values.TryGetValue("versionCode", out string? codeText)
            || !int.TryParse(codeText, NumberStyles.None, CultureInfo.InvariantCulture, out int code) || code <= 0)
        {
            return (null, NoVersionCode);
        }
        if (!values.TryGetValue("versionName", out string? versionName) || string.IsNullOrWhiteSpace(versionName))
        {
            return (null, NoVersionName);
        }
        string? split = values.TryGetValue("split", out string? splitName) && !string.IsNullOrWhiteSpace(splitName) ? splitName : null;
        return (new AndroidManifestFacts(package, code, versionName, split), null);
    }

    private static ushort U16(byte[] bytes, int at) => at >= 0 && at + 2 <= bytes.Length ? (ushort)(bytes[at] | (bytes[at + 1] << 8)) : (ushort)0;

    private static uint U32(byte[] bytes, int at)
    {
        return at >= 0 && at + 4 <= bytes.Length ? (uint)(bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16) | (bytes[at + 3] << 24)) : 0;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidTransferActions.cs)
}
