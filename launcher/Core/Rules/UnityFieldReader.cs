// FILE: launcher/Core/Rules/UnityFieldReader.cs
// WHAT: The little-endian cursor over one Unity object's bytes (or a file's metadata): 32-bit and 16-bit numbers, bytes, booleans, floats, length-prefixed byte arrays and strings, C strings, item counts, skips and the 4-byte alignment Unity 4 puts after arrays and small fields. Every read is bounds-checked and throws FormatException instead of reading past the end.
// ROLE: Rules
// TALKS TO: nothing
// EDIT HERE: the class layouts that use this cursor are in the *ObjectRules files; the sentences of a refusal are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using System.Text;

namespace EEH.Core.Rules;

// A cursor holds a position, so it is an instance made per object; it reads only the bytes it was given and never anything outside them.
public sealed class UnityFieldReader(byte[] bytes)
{
    private const string PastTheEnd = "The data ends before the field at byte {0} ({1} more bytes were expected).";
    private const string BadLength = "A length of {0} at byte {1} is not possible here.";
    private const string NoTerminator = "A text field that starts at byte {0} has no end.";
    private int position;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public int Position => position;

    public int Remaining => bytes.Length - position;

    public int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

    public uint UInt() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));

    public ushort UShort() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

    public byte Byte() => Take(1)[0];

    public bool Bool() => Byte() != 0;

    public float Float() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));

    public void Skip(long count)
    {
        Take(count);
    }

    // Unity 4 aligns to the next multiple of 4 after arrays and after runs of booleans; never past the end (the last field may end unaligned).
    public void Align()
    {
        position = Math.Min(bytes.Length, (position + 3) & ~3);
    }

    // A 32-bit length, then that many bytes (not aligned; the caller aligns where Unity does).
    public byte[] Bytes()
    {
        int length = Count(1);
        return Take(length).ToArray();
    }

    // A count of items that each take at least itemBytes: refused when the rest of the data cannot hold them, so a broken count never allocates.
    public int Count(int itemBytes)
    {
        int at = position;
        int count = Int();
        if (count < 0 || (long)count * Math.Max(1, itemBytes) > Remaining)
        {
            throw new FormatException(string.Format(BadLength, count, at));
        }
        return count;
    }

    // A length-prefixed UTF-8 string, aligned after it, as Unity writes m_Name.
    public string String()
    {
        string value = Encoding.UTF8.GetString(Bytes());
        Align();
        return value;
    }

    // A zero-terminated UTF-8 string (the Unity version in a file's metadata).
    public string CString()
    {
        int end = Array.IndexOf(bytes, (byte)0, position);
        if (end < 0)
        {
            throw new FormatException(string.Format(NoTerminator, position));
        }
        string value = Encoding.UTF8.GetString(bytes, position, end - position);
        position = end + 1;
        return value;
    }

    private ReadOnlySpan<byte> Take(long count)
    {
        if (count < 0 || count > Remaining)
        {
            throw new FormatException(string.Format(PastTheEnd, position, count));
        }
        int start = position;
        position += (int)count;
        return bytes.AsSpan(start, (int)count);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: used by launcher/Core/Rules/SerializedFileRules.cs and the *ObjectRules files)
}
