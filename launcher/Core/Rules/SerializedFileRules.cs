// FILE: launcher/Core/Rules/SerializedFileRules.cs
// WHAT: Reads the header and the object index of a Unity 4 serialized file (format 9, the format of every file in this game's epic_Data): the 20-byte big-endian header gives the metadata size and the data offset; the metadata gives the Unity version, the platform and every object's path id, class id, start and size. Anything else (another format, big-endian data, type trees, 64-bit ids, an object past the end) is refused with one plain sentence.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/UnityFieldReader.cs, launcher/Core/Shapes/AssetFileIndex.cs, launcher/Core/Shapes/UnityObjectEntry.cs
// EDIT HERE: the limits (MaximumMetadataBytes, MaximumObjects, MaximumObjectBytes) and the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class SerializedFileRules
{
    public const int HeaderLength = 20;
    public const int SupportedFormat = 9;
    public const long MaximumMetadataBytes = 64L * 1024 * 1024;
    public const int MaximumObjects = 1_000_000;
    public const long MaximumObjectBytes = 256L * 1024 * 1024;
    private const int ObjectEntryBytes = 20;
    private const string TooShort = "The file is too short to be a Unity asset file.";
    private const string WrongFormat = "The file is not a Unity 4 asset file (format {0}; the launcher reads format 9).";
    private const string BigEndian = "The file stores its data big-endian, which the launcher's reader does not read.";
    private const string WrongSize = "The file's header gives a size of {0} bytes, but the file has {1}.";
    private const string MetadataTooLarge = "The file's index of {0} bytes is larger than the launcher reads ({1} bytes at most).";
    private const string HasTypeTrees = "The file carries type trees, which the launcher's reader does not read.";
    private const string HasBigIds = "The file uses 64-bit object ids, which Unity 4 files of this game do not.";
    private const string TooManyObjects = "The file lists {0} objects, more than the launcher reads ({1} at most).";
    private const string ObjectPastEnd = "The object {0} lies past the end of the file.";
    private const string UnreadableIndex = "The file's index cannot be read: {0}";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The first HeaderLength bytes and the real file length -> (metadata size, data offset), or a sentence. The header is big-endian:
    // metadata size, file size, format, data offset, then the endianness byte (0 little) and three reserved bytes.
    public static (long MetadataSize, long DataOffset, string? Problem) Header(ReadOnlySpan<byte> first, long fileLength)
    {
        if (first.Length < HeaderLength || fileLength < HeaderLength)
        {
            return (0, 0, TooShort);
        }
        long metadataSize = BinaryPrimitives.ReadUInt32BigEndian(first);
        long fileSize = BinaryPrimitives.ReadUInt32BigEndian(first[4..]);
        uint format = BinaryPrimitives.ReadUInt32BigEndian(first[8..]);
        long dataOffset = BinaryPrimitives.ReadUInt32BigEndian(first[12..]);
        string? problem = format != SupportedFormat ? string.Format(WrongFormat, format)
            : first[16] != 0 ? BigEndian
            : fileSize != fileLength ? string.Format(WrongSize, fileSize, fileLength)
            : metadataSize > MaximumMetadataBytes ? string.Format(MetadataTooLarge, metadataSize, MaximumMetadataBytes)
            : HeaderLength + metadataSize > fileLength || dataOffset > fileLength ? TooShort
            : null;
        return (metadataSize, dataOffset, problem);
    }

    // The metadata bytes (read right after the header) -> the file's index, or a sentence. name is the file name the index carries.
    public static (AssetFileIndex? Index, string? Problem) Index(string name, byte[] metadata, long dataOffset, long fileLength)
    {
        try
        {
            var reader = new UnityFieldReader(metadata);
            string unity = reader.CString();
            int platform = reader.Int();
            if (reader.Int() != 0)
            {
                return (null, HasTypeTrees);
            }
            if (reader.Int() != 0)
            {
                return (null, HasBigIds);
            }
            (List<UnityObjectEntry>? objects, string? problem) = Objects(reader, dataOffset, fileLength);
            return objects is null ? (null, problem) : (new AssetFileIndex(name, unity, platform, objects), null);
        }
        catch (FormatException problem)
        {
            return (null, string.Format(UnreadableIndex, problem.Message));
        }
    }

    // The object table: a count, then per object path id (32-bit), start (relative to the data offset), size, type id, class id (16-bit) and a 16-bit flag.
    private static (List<UnityObjectEntry>? Objects, string? Problem) Objects(UnityFieldReader reader, long dataOffset, long fileLength)
    {
        int count = reader.Count(ObjectEntryBytes);
        if (count > MaximumObjects)
        {
            return (null, string.Format(TooManyObjects, count, MaximumObjects));
        }
        var objects = new List<UnityObjectEntry>(count);
        for (int index = 0; index < count; index++)
        {
            long pathId = reader.Int();
            long start = dataOffset + reader.UInt();
            long size = reader.UInt();
            reader.Int();
            int classId = reader.UShort();
            reader.UShort();
            if (start + size > fileLength)
            {
                return (null, string.Format(ObjectPastEnd, pathId));
            }
            objects.Add(new UnityObjectEntry(pathId, classId, start, size));
        }
        return (objects, null);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetReadActions.cs)
}
