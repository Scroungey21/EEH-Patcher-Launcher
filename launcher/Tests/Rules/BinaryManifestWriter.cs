// FILE: launcher/Tests/Rules/BinaryManifestWriter.cs
// WHAT: Writes a minimal binary AndroidManifest.xml (AXML) for tests: the file header, a string pool (UTF-16 or UTF-8), an optional resource map, and one <manifest> start element with package, versionCode (int decimal, int hex or string), versionName and an optional split. Also a crafted pool for the reader's memory checks. Made from nothing but these values; never bytes of a real APK.
// ROLE: Tests
// TALKS TO: nothing

using System.Text;

namespace EEH.Tests;

public static class BinaryManifestWriter
{
    public const int PoolOffset = 8;
    private const uint VersionCodeId = 0x0101021B;
    private const uint VersionNameId = 0x0101021C;
    private const uint NoIndex = 0xFFFFFFFF;
    private const string AndroidNamespace = "http://schemas.android.com/apk/res/android";

    // The bytes of a manifest. versionCodeText writes the code as a string value instead of an int; hexType uses the hex int type; resourceMap false
    // drops the map (the reader then matches versionCode and versionName by name in the android namespace); element renames the first element.
    public static byte[] Write(string? package, int versionCode, string? versionName, string? split = null, bool utf8 = false, bool resourceMap = true,
        string? versionCodeText = null, bool hexType = false, string element = "manifest")
    {
        string[] pool = ["versionCode", "versionName", AndroidNamespace, "package", "split", element, package ?? "", versionName ?? "", split ?? "", versionCodeText ?? ""];
        var attributes = new List<byte[]>();
        if (package is not null)
        {
            attributes.Add(Attribute(NoIndex, 3, 6, 0x03, 6));
        }
        attributes.Add(versionCodeText is null ? Attribute(2, 0, NoIndex, hexType ? (byte)0x11 : (byte)0x10, (uint)versionCode) : Attribute(2, 0, 9, 0x03, 9));
        if (versionName is not null)
        {
            attributes.Add(Attribute(2, 1, 7, 0x03, 7));
        }
        if (split is not null)
        {
            attributes.Add(Attribute(NoIndex, 4, 8, 0x03, 8));
        }
        byte[] body = [.. Pool(pool, utf8), .. resourceMap ? Map([VersionCodeId, VersionNameId]) : [], .. Element(5, attributes)];
        return [.. U16(0x0003), .. U16(8), .. U32((uint)(8 + body.Length)), .. body];
    }

    // A crafted manifest for the memory checks (finding 24): a UTF-16 pool holding "manifest", "package" and one string of hugeUnits units, then
    // repeatedOffsets more pool entries that all point at the huge string; the <manifest> element has packageAttributes attributes "package" whose value
    // is the huge string.
    public static byte[] Bomb(int hugeUnits, int repeatedOffsets, int packageAttributes)
    {
        byte[] huge = [.. U16((ushort)(0x8000 | (hugeUnits >> 16))), .. U16((ushort)(hugeUnits & 0xFFFF)), .. new byte[hugeUnits * 2], 0, 0];
        byte[][] strings = [Utf16("manifest"), Utf16("package"), huge];
        var offsets = new List<byte>();
        var data = new List<byte>();
        foreach (byte[] text in strings)
        {
            offsets.AddRange(U32((uint)data.Count));
            data.AddRange(text);
        }
        int hugeOffset = strings[0].Length + strings[1].Length;
        for (int index = 0; index < repeatedOffsets; index++)
        {
            offsets.AddRange(U32((uint)hugeOffset));
        }
        while (data.Count % 4 != 0)
        {
            data.Add(0);
        }
        int count = strings.Length + repeatedOffsets;
        int stringsStart = 28 + offsets.Count;
        byte[] pool = [.. U16(0x0001), .. U16(28), .. U32((uint)(stringsStart + data.Count)), .. U32((uint)count), .. U32(0), .. U32(0), .. U32((uint)stringsStart), .. U32(0), .. offsets, .. data];
        var attributes = Enumerable.Range(0, packageAttributes).Select(_ => Attribute(NoIndex, 1, 2, 0x03, 2)).ToList();
        byte[] body = [.. pool, .. Element(0, attributes)];
        return [.. U16(0x0003), .. U16(8), .. U32((uint)(8 + body.Length)), .. body];
    }

    private static byte[] Pool(string[] strings, bool utf8)
    {
        var data = new List<byte>();
        var offsets = new List<byte>();
        foreach (string text in strings)
        {
            offsets.AddRange(U32((uint)data.Count));
            data.AddRange(utf8 ? Utf8(text) : Utf16(text));
        }
        while (data.Count % 4 != 0)
        {
            data.Add(0);
        }
        int header = 28;
        int stringsStart = header + offsets.Count;
        int size = stringsStart + data.Count;
        return [.. U16(0x0001), .. U16((ushort)header), .. U32((uint)size), .. U32((uint)strings.Length), .. U32(0), .. U32(utf8 ? 0x100u : 0u), .. U32((uint)stringsStart), .. U32(0), .. offsets, .. data];
    }

    private static byte[] Utf16(string text) => [.. U16((ushort)text.Length), .. Encoding.Unicode.GetBytes(text), 0, 0];

    private static byte[] Utf8(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return [(byte)text.Length, (byte)bytes.Length, .. bytes, 0];
    }

    private static byte[] Map(uint[] ids) => [.. U16(0x0180), .. U16(8), .. U32((uint)(8 + ids.Length * 4)), .. ids.SelectMany(U32)];

    private static byte[] Element(uint name, List<byte[]> attributes)
    {
        byte[] extension = [.. U32(NoIndex), .. U32(name), .. U16(20), .. U16(20), .. U16((ushort)attributes.Count), .. U16(0), .. U16(0), .. U16(0)];
        byte[] all = [.. extension, .. attributes.SelectMany(item => item)];
        return [.. U16(0x0102), .. U16(16), .. U32((uint)(16 + all.Length)), .. U32(1), .. U32(NoIndex), .. all];
    }

    private static byte[] Attribute(uint space, uint name, uint raw, byte type, uint data) => [.. U32(space), .. U32(name), .. U32(raw), .. U16(8), 0, type, .. U32(data)];

    private static byte[] U16(ushort value) => [(byte)value, (byte)(value >> 8)];

    private static byte[] U32(uint value) => [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];
}
