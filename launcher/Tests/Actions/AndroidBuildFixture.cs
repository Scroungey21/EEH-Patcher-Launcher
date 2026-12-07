// FILE: launcher/Tests/Actions/AndroidBuildFixture.cs
// WHAT: A scratch folder of made-up Android builds for Phase 9a tests: APKs (a zip holding a test-written binary AndroidManifest.xml and filler), OBBs (deterministic bytes), XAPKs (stored or deflated entries, any names, duplicates and unsafe names included) and the manifest.json text; plus the cleaning of the test data folder's android\ folder. Never bytes of a real APK, XAPK or OBB.
// ROLE: Tests
// TALKS TO: launcher/Tests/Rules/BinaryManifestWriter.cs, launcher/Tests/TestDataFolder.cs

using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace EEH.Tests;

public sealed class AndroidBuildFixture : IDisposable
{
    public const string Package = "com.gamevil.elements";
    public const int Code = 167;
    public const string Name = "1.6.7";

    public AndroidBuildFixture()
    {
        Folder = Path.Combine(Path.GetTempPath(), $"eeh-android-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Folder);
    }

    public string Folder { get; }

    public static string MainObbName(int code = Code) => $"main.{code}.{Package}.obb";

    public static string PatchObbName(int code = Code) => $"patch.{code}.{Package}.obb";

    // The bytes of a test APK: a zip with AndroidManifest.xml (or the given manifest bytes) and a classes.dex filler of fillerBytes.
    public static byte[] ApkBytes(string package = Package, int code = Code, string name = Name, string? split = null, int fillerBytes = 3000, byte[]? manifest = null)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            Put(zip, "AndroidManifest.xml", manifest ?? BinaryManifestWriter.Write(package, code, name, split), CompressionLevel.Optimal);
            Put(zip, "classes.dex", Filler(fillerBytes, (byte)(code + (split?.Length ?? 0))), CompressionLevel.Optimal);
        }
        return memory.ToArray();
    }

    // Deterministic bytes that do not compress to nothing.
    public static byte[] Filler(int length, byte seed)
    {
        var bytes = new byte[length];
        uint state = 2463534242u ^ seed;
        for (int index = 0; index < length; index++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            bytes[index] = (byte)state;
        }
        return bytes;
    }

    public string Apk(string fileName, string package = Package, int code = Code, string name = Name, string? split = null, int fillerBytes = 3000, string? subfolder = null)
    {
        return Write(fileName, ApkBytes(package, code, name, split, fillerBytes), subfolder);
    }

    public string Obb(string fileName, int length = 50_000, byte seed = 7, string? subfolder = null) => Write(fileName, Filler(length, seed), subfolder);

    public string Write(string fileName, byte[] bytes, string? subfolder = null)
    {
        string folder = subfolder is null ? Folder : Path.Combine(Folder, subfolder);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, fileName);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    // manifest.json of an APKPure XAPK: expansions as (file, install path) pairs, split_apks as (file, id).
    public static string ManifestJson(int code = Code, string package = Package, string name = Name, IEnumerable<string>? expansions = null, IEnumerable<(string File, string Id)>? splits = null, bool codeAsText = true)
    {
        var root = new Dictionary<string, object?>
        {
            ["xapk_version"] = 2,
            ["package_name"] = package,
            ["name"] = "Elements",
            ["version_code"] = codeAsText ? code.ToString(System.Globalization.CultureInfo.InvariantCulture) : code,
            ["version_name"] = name,
            ["expansions"] = (expansions ?? []).Select(file => new Dictionary<string, string> { ["file"] = file, ["install_location"] = "EXTERNAL_STORAGE", ["install_path"] = file }).ToList(),
            ["split_apks"] = (splits ?? []).Select(split => new Dictionary<string, string> { ["file"] = split.File, ["id"] = split.Id }).ToList(),
        };
        return JsonSerializer.Serialize(root);
    }

    // An XAPK with the entries in order (names as given: unsafe and duplicate names are written as they are).
    public string Xapk(string fileName, IEnumerable<(string Entry, byte[] Bytes)> entries, CompressionLevel level = CompressionLevel.NoCompression)
    {
        string path = Path.Combine(Folder, fileName);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach ((string entry, byte[] bytes) in entries)
            {
                Put(zip, entry, bytes, level);
            }
        }
        return path;
    }

    // The usual XAPK of the game: base APK, an optional split, the main OBB and the manifest listing them.
    public string StandardXapk(string fileName = "Elements.xapk", int obbBytes = 50_000, string? split = null)
    {
        string obbEntry = "Android/obb/" + Package + "/" + MainObbName();
        var entries = new List<(string, byte[])>
        {
            ("manifest.json", Encoding.UTF8.GetBytes(ManifestJson(expansions: [obbEntry], splits: split is null ? null : [($"config.{split}.apk", "config." + split)]))),
            (Package + ".apk", ApkBytes()),
            ("icon.png", Filler(100, 1)),
            (obbEntry, Filler(obbBytes, 7)),
        };
        if (split is not null)
        {
            entries.Add(($"config.{split}.apk", ApkBytes(split: "config." + split)));
        }
        return Xapk(fileName, entries);
    }

    // One entry with a fixed time, so the same content always gives the same archive bytes (and the same SHA-256).
    private static void Put(ZipArchive zip, string entryName, byte[] bytes, CompressionLevel level)
    {
        ZipArchiveEntry entry = zip.CreateEntry(entryName, level);
        entry.LastWriteTime = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using Stream stream = entry.Open();
        stream.Write(bytes);
    }

    // Deletes the test data folder's android\ folder (builds, import folders, the lock, apk.json).
    public static void CleanAndroidFolder()
    {
        string folder = Path.Combine(TestDataFolder.Folder, "android");
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }
    }
}
