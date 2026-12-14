// FILE: launcher/Core/Actions/AssetReadActions.cs
// WHAT: Internal (no CLI command): the one place the Unity reader rules meet the game's asset files. Indexes asset files (header, then metadata, each refusal a sentence), reads one object's bytes within the size limit, reads an object's name from its first bytes, and finds an object by class and name. Shared by extract and extract-art; read only on the game.
// ROLE: Actions
// TALKS TO: launcher/Core/Rules/SerializedFileRules.cs, launcher/Core/Rules/UnityFieldReader.cs, launcher/Core/Connections/UnityAssetFileConnection.cs, launcher/Core/Shapes/AssetFileIndex.cs, launcher/Core/Shapes/UnityObjectEntry.cs
// EDIT HERE: NamePrefixBytes is how much of an object is read to learn its name; the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AssetReadActions
{
    private const int NamePrefixBytes = 4 + 256;
    private const string CannotOpen = "The file cannot be read.";
    private const string ObjectTooLarge = "The object is {0} bytes, more than the launcher reads ({1} bytes at most).";
    private const string ObjectUnreadable = "The object's bytes cannot be read from the file.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One asset file's index, or the sentence that says why it cannot be read as a Unity 4 file.
    public static (AssetFileIndex? Index, string? Problem) Index(string dataFolder, string name)
    {
        string path = UnityAssetFileConnection.PathOf(dataFolder, name);
        long? length = UnityAssetFileConnection.Length(path);
        byte[]? head = length is null ? null : UnityAssetFileConnection.ReadBytes(path, 0, (int)Math.Min(length.Value, SerializedFileRules.HeaderLength));
        if (length is null || head is null)
        {
            return (null, CannotOpen);
        }
        (long metadataSize, long dataOffset, string? problem) = SerializedFileRules.Header(head, length.Value);
        if (problem is not null)
        {
            return (null, problem);
        }
        byte[]? metadata = UnityAssetFileConnection.ReadBytes(path, SerializedFileRules.HeaderLength, (int)metadataSize);
        return metadata is null ? (null, CannotOpen) : SerializedFileRules.Index(name, metadata, dataOffset, length.Value);
    }

    // One object's bytes, or a sentence (too large, or the read failed).
    public static (byte[]? Body, string? Problem) ReadBody(string dataFolder, string name, UnityObjectEntry entry)
    {
        if (entry.Size > SerializedFileRules.MaximumObjectBytes)
        {
            return (null, string.Format(ObjectTooLarge, entry.Size, SerializedFileRules.MaximumObjectBytes));
        }
        byte[]? body = UnityAssetFileConnection.ReadBytes(UnityAssetFileConnection.PathOf(dataFolder, name), entry.Start, (int)entry.Size);
        return body is null ? (null, ObjectUnreadable) : (body, null);
    }

    // The object's m_Name (its first field in every class read here), from the object's first bytes only; null when it cannot be read.
    public static string? NameOf(string dataFolder, string name, UnityObjectEntry entry)
    {
        int count = (int)Math.Min(entry.Size, NamePrefixBytes);
        byte[]? prefix = UnityAssetFileConnection.ReadBytes(UnityAssetFileConnection.PathOf(dataFolder, name), entry.Start, count);
        try
        {
            return prefix is null ? null : new UnityFieldReader(prefix).String();
        }
        catch (FormatException)
        {
            return null;
        }
    }

    // The first object of a class with that exact name, in file order; null when there is none.
    public static UnityObjectEntry? FindByName(string dataFolder, AssetFileIndex index, int classId, string objectName)
    {
        return index.Objects.FirstOrDefault(entry => entry.ClassId == classId && NameOf(dataFolder, index.Name, entry) == objectName);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs and launcher/Core/Actions/ArtExtractActions.cs)
}
