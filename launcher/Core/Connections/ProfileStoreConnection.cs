// FILE: launcher/Core/Connections/ProfileStoreConnection.cs
// WHAT: The data folder's profiles\ store (BUILD_PROMPT 7.3, 7.6): profiles\<id>\profile.json, profiles\active.json, profiles\seeded.json (Phase 5: the bundled Faithful profile was seeded), and profiles\<id>\save\ (the stored slot of an inactive profile, SaveGuard layout plus backup.json). Reads and writes them through .writing folders and files and a rename, and removes a profile through <id>.deleting.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/ActiveProfileRecord.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/SeededProfilesRecord.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/SaveFolderConnection.cs
// EDIT HERE: the folder and file names are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class ProfileStoreConnection
{
    private const string FolderName = "profiles";
    private const string ActiveFileName = "active.json";
    private const string SeededFileName = "seeded.json";
    private const string SlotFolderName = "save";
    private const string WritingSuffix = ".writing";
    private const string DeletingSuffix = ".deleting";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Root => Path.Combine(DataFolderConnection.Root, FolderName);

    public static string ProfileFolder(string id) => Path.Combine(Root, id);

    // The folder names under profiles\ that are not .writing or .deleting; the caller keeps the valid ids.
    public static IReadOnlyList<string> ProfileIds()
    {
        return FileSystemConnection.FolderNames(Root)
            .Where(name => !name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase) && !name.EndsWith(DeletingSuffix, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    // Every name in use under profiles\ without its .writing or .deleting suffix (a new id must collide with none).
    public static IReadOnlyList<string> TakenIds()
    {
        return FileSystemConnection.FolderNames(Root)
            .Select(name => name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^WritingSuffix.Length]
                : name.EndsWith(DeletingSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^DeletingSuffix.Length] : name)
            .ToList();
    }

    public static Profile? ReadProfile(string id) => SaveFolderConnection.ReadProfile(ProfileFolder(id));

    // Rewrites profiles\<id>\profile.json of an existing profile (through profile.json.writing and a move).
    public static bool WriteProfile(Profile profile)
    {
        return Directory.Exists(ProfileFolder(profile.Id)) && SaveFolderConnection.WriteProfile(ProfileFolder(profile.Id), profile);
    }

    public static ActiveProfileRecord? ReadActive()
    {
        string path = Path.Combine(Root, ActiveFileName);
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            return text is null ? null : JsonSerializer.Deserialize<ActiveProfileRecord>(text);
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection.ReadActive: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // Phase 5: profiles\seeded.json. Null when there is no file; a file that does not read counts as seeded (logged), so Faithful is never
    // seeded twice.
    public static SeededProfilesRecord? ReadSeeded()
    {
        string path = Path.Combine(Root, SeededFileName);
        string? text = FileSystemConnection.ReadSharedText(path);
        if (text is null)
        {
            return FileSystemConnection.Exists(path) ? Unreadable(path, "it is there but cannot be read (another program may hold it)") : null;
        }
        try
        {
            return JsonSerializer.Deserialize<SeededProfilesRecord>(text) ?? new SeededProfilesRecord(DateTimeOffset.MinValue);
        }
        catch (JsonException problem)
        {
            return Unreadable(path, problem.Message);
        }
    }

    // seeded.json that is there but cannot be read or parsed counts as seeded (never a second Faithful profile), logged; nothing rewrites it.
    private static SeededProfilesRecord Unreadable(string path, string why)
    {
        DataFolderConnection.AppendLogLine($"ProfileStoreConnection.ReadSeeded: could not read {path}, taken as seeded: {why}");
        return new SeededProfilesRecord(DateTimeOffset.MinValue);
    }

    public static bool WriteSeeded(SeededProfilesRecord record)
    {
        string path = Path.Combine(Root, SeededFileName);
        try
        {
            FileSystemConnection.WriteTextAtomic(path, JsonSerializer.Serialize(record, Indented));
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection.WriteSeeded: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // Writes profiles\active.json through active.json.writing and a move.
    public static bool WriteActive(ActiveProfileRecord record)
    {
        string path = Path.Combine(Root, ActiveFileName);
        try
        {
            FileSystemConnection.WriteTextAtomic(path, JsonSerializer.Serialize(record, Indented));
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection.WriteActive: {record.ProfileId}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection.WriteActive: could not write {path}: {problem.Message}");
            return false;
        }
    }

    public static string SlotFolder(string id) => Path.Combine(ProfileFolder(id), SlotFolderName);

    public static bool HasSlot(string id) => Directory.Exists(SlotFolder(id));

    // profiles\<id>\save.writing (empty) for a slot about to be stored; null when it exists or cannot be made.
    public static string? BeginSlot(string id) => BeginFolder(SlotFolder(id) + WritingSuffix);

    public static bool FinishSlot(string id) => Rename(SlotFolder(id) + WritingSuffix, SlotFolder(id));

    // Deletes a profile's stored slot (and a slot .writing folder) for good.
    public static bool RemoveSlot(string id) => Delete(SlotFolder(id) + WritingSuffix) && Delete(SlotFolder(id));

    // profiles\<id>.writing (empty) for a profile about to be made; null when it or profiles\<id> exists or it cannot be made.
    public static string? BeginProfile(string id)
    {
        return Directory.Exists(ProfileFolder(id)) ? null : BeginFolder(ProfileFolder(id) + WritingSuffix);
    }

    // The stored slot folder inside a profile's .writing folder.
    public static string SlotFolderIn(string profileFolder) => Path.Combine(profileFolder, SlotFolderName);

    public static bool FinishProfile(string writing, string id) => Rename(writing, ProfileFolder(id));

    // Abandons a profiles\<id>.writing folder.
    public static bool RemoveWriting(string writing)
    {
        return writing.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase) && IsInRoot(writing) && Delete(writing);
    }

    // Renames profiles\<id> to profiles\<id>.deleting, then deletes it.
    public static bool RemoveProfile(string id)
    {
        string deleting = ProfileFolder(id) + DeletingSuffix;
        return Delete(deleting) && Rename(ProfileFolder(id), deleting) && Delete(deleting);
    }

    // Deletes the .writing and .deleting folders a killed run left under profiles\ and inside the profiles (slot .writing folders).
    public static void RemoveLeftovers()
    {
        foreach (string name in FileSystemConnection.FolderNames(Root))
        {
            bool leftover = name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase) || name.EndsWith(DeletingSuffix, StringComparison.OrdinalIgnoreCase);
            Delete(leftover ? Path.Combine(Root, name) : SlotFolder(name) + WritingSuffix);
        }
    }

    private static string? BeginFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection: refused {folder}: it exists");
            return null;
        }
        try
        {
            Directory.CreateDirectory(folder);
            return folder;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection: could not create {folder}: {problem.Message}");
            return null;
        }
    }

    private static bool Rename(string source, string target)
    {
        try
        {
            Directory.Move(source, target);
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection: {source} -> {target}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection: could not move {source} to {target}: {problem.Message}");
            return false;
        }
    }

    private static bool IsInRoot(string folder)
    {
        return Path.GetFullPath(folder).StartsWith(Path.GetFullPath(Root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
                DataFolderConnection.AppendLogLine($"ProfileStoreConnection: removed {folder}");
            }
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ProfileStoreConnection: could not remove {folder}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Actions/ProfilesActions.cs and launcher/Core/Actions/SavesActions.cs)
}
