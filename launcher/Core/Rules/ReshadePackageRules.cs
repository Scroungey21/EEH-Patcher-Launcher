// FILE: launcher/Core/Rules/ReshadePackageRules.cs
// WHAT: Pure decisions about the files of the optional ReShade add-on (2026-12-13): where the ZIP archive starts inside the official setup exe (the first local-file signature, as the setup's own source finds it), which shaders-ZIP entries become which game paths (only Shaders/ and Textures/ under the archive's top folder, into reshade-shaders\), the minimal ReShade.ini, and the plans: what an install, update or adopt writes, keeps and deletes, what a remove deletes and puts back, never claiming or overwriting a file the launcher did not write (except the DLL an adopt replaces after its backup).
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ReshadeFile.cs, launcher/Core/Shapes/ReshadeJournalEntry.cs
// EDIT HERE: the game paths and the ini text are the constants in SETUP; the DLL's on/off file names live in launcher/Core/Connections/ReshadeConnection.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ReshadePackageRules
{
    // The DLL's role path: the record keeps it under this name even while the switch has renamed it to d3d9.dll.eeh-disabled.
    public const string DllPath = "d3d9.dll";
    public const string SettingsPath = "ReShade.ini";
    // ReShade's own preset file: never written by the launcher, only kept in an adoption backup.
    public const string PresetPath = "ReShadePreset.ini";
    public const string ShadersFolder = "reshade-shaders";
    // The 32-bit module inside the setup's archive (the game is 32-bit Direct3D 9).
    public const string DllEntryName = "ReShade32.dll";
    private static readonly string[] PackageFolders = ["Shaders", "Textures"];
    private static readonly byte[] LocalFileSignature = [0x50, 0x4B, 0x03, 0x04];
    private static readonly char[] ForbiddenCharacters = ['\\', ':', '<', '>', '"', '|', '?', '*'];
    // Names Windows reserves for devices, with or without an extension (CON, nul.fx, COM1.txt).
    private static readonly string[] DeviceNames = ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];
    // The search paths the official setup writes when no configuration exists (setup/MainWindow.xaml.cs WriteSearchPaths), and the preset beside them.
    private const string SettingsText = "[GENERAL]\r\nEffectSearchPaths=.\\reshade-shaders\\Shaders\\**\r\nTextureSearchPaths=.\\reshade-shaders\\Textures\\**\r\nPresetPath=.\\ReShadePreset.ini\r\n";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Where the appended ZIP starts in the setup's bytes: the first "PK\x03\x04", the way the official setup finds its own archive; null when there is none.
    public static int? ArchiveStartOf(ReadOnlySpan<byte> setup)
    {
        int found = setup.IndexOf(LocalFileSignature);
        return found < 0 ? null : found;
    }

    // The minimal ReShade.ini the launcher writes when the game folder has none (UTF-8, Windows line ends).
    public static string SettingsContent() => SettingsText;

    // The game path of one shaders-ZIP entry: "<top>/Shaders/a.fx" becomes "reshade-shaders/Shaders/a.fx"; null for a folder entry, anything outside
    // Shaders/ and Textures/ (README, licence) and any name with a character Windows refuses, a part ending in a dot or space, or a device name.
    public static string? ShaderPathOf(string entryName)
    {
        string[] parts = entryName.Split('/');
        if (entryName.EndsWith('/') || parts.Length < 3 || !PackageFolders.Contains(parts[1], StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }
        bool unsafeName = parts.Skip(1).Any(part => part.Length == 0 || part.IndexOfAny(ForbiddenCharacters) >= 0 || part.EndsWith('.') || part.EndsWith(' ')
            || part.Any(char.IsControl) || DeviceNames.Contains(part.Split('.')[0].TrimEnd(), StringComparer.OrdinalIgnoreCase));
        return unsafeName ? null : ShadersFolder + "/" + string.Join('/', parts.Skip(1));
    }

    // The first game path two shaders-ZIP entries would both write (case ignored; two top folders holding the same file), or null.
    public static string? SharedGamePath(IEnumerable<string> gamePaths) =>
        gamePaths.GroupBy(path => path, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1)?.Key;

    // The real game path of a role path: the DLL is wherever it is now (dllPath: d3d9.dll or d3d9.dll.eeh-disabled), every other path is itself.
    public static string ActualPathOf(string rolePath, string dllPath) => string.Equals(rolePath, DllPath, StringComparison.OrdinalIgnoreCase) ? dllPath : rolePath;

    // An install, update or adopt. wanted: the files the downloads give (role paths, their hash and size); ReShade.ini is written only where none is.
    // readings: each real game path's hash now (null: absent). owned: the record's files (empty for a fresh install). replaceDll: adopt (the user's DLL
    // was backed up and is replaced). Returns the steps (Sha256 null deletes), the record's new file list and the paths left as they are (the user's).
    public static (IReadOnlyList<ReshadeJournalEntry> Steps, IReadOnlyList<ReshadeFile> Files, IReadOnlyList<string> Kept) InstallPlan(
        IReadOnlyList<ReshadeFile> wanted, IReadOnlyDictionary<string, string?> readings, IReadOnlyList<ReshadeFile> owned, string dllPath, bool replaceDll)
    {
        var steps = new List<ReshadeJournalEntry>();
        var files = new List<ReshadeFile>();
        var kept = new List<string>();
        foreach (ReshadeFile file in wanted)
        {
            string actual = ActualPathOf(file.Path, dllPath);
            string? now = readings.GetValueOrDefault(actual);
            ReshadeFile? mine = OwnedOf(owned, file.Path);
            bool mineUnchanged = mine is not null && SameHash(now, mine.Sha256);
            bool userDll = replaceDll && file.Path == DllPath;
            if (now is null || ((mineUnchanged || userDll) && !SameHash(now, file.Sha256) && file.Path != SettingsPath))
            {
                steps.Add(new ReshadeJournalEntry(actual, file.Sha256, now, null));
                files.Add(file);
            }
            else if (mineUnchanged || userDll)
            {
                files.Add(mine ?? file);
            }
            else if (!SameHash(now, file.Sha256))
            {
                kept.Add(actual);
            }
        }
        (IReadOnlyList<ReshadeJournalEntry> gone, IReadOnlyList<string> left) = Leftovers(wanted, readings, owned, dllPath);
        return ([.. steps, .. gone], files, [.. kept, .. left]);
    }

    // The record's files the downloads no longer give: deleted when they still hold the launcher's bytes, left (and named) when they changed.
    private static (IReadOnlyList<ReshadeJournalEntry> Steps, IReadOnlyList<string> Kept) Leftovers(
        IReadOnlyList<ReshadeFile> wanted, IReadOnlyDictionary<string, string?> readings, IReadOnlyList<ReshadeFile> owned, string dllPath)
    {
        var steps = new List<ReshadeJournalEntry>();
        var kept = new List<string>();
        foreach (ReshadeFile mine in owned.Where(mine => OwnedOf(wanted, mine.Path) is null && mine.Path != SettingsPath))
        {
            string actual = ActualPathOf(mine.Path, dllPath);
            string? now = readings.GetValueOrDefault(actual);
            if (SameHash(now, mine.Sha256))
            {
                steps.Add(new ReshadeJournalEntry(actual, null, now, null));
            }
            else if (now is not null)
            {
                kept.Add(actual);
            }
        }
        return (steps, kept);
    }

    // A remove: every recorded file that still holds the launcher's bytes is deleted (the DLL put back from the adoption backup instead when
    // restoredDllSha256 is given), every changed one is left and named.
    public static (IReadOnlyList<ReshadeJournalEntry> Steps, IReadOnlyList<string> Kept) RemovePlan(
        IReadOnlyList<ReshadeFile> owned, IReadOnlyDictionary<string, string?> readings, string dllPath, string? restoredDllSha256)
    {
        var steps = new List<ReshadeJournalEntry>();
        var kept = new List<string>();
        foreach (ReshadeFile mine in owned)
        {
            string actual = ActualPathOf(mine.Path, dllPath);
            string? now = readings.GetValueOrDefault(actual);
            if (!SameHash(now, mine.Sha256))
            {
                kept.AddRange(now is null ? [] : [actual]);
                continue;
            }
            bool restore = mine.Path == DllPath && restoredDllSha256 is not null;
            steps.Add(new ReshadeJournalEntry(actual, restore ? restoredDllSha256 : null, now, null));
        }
        return (steps, kept);
    }

    // The launcher's files that no longer hold the bytes it wrote (absent or changed), as real game paths.
    public static IReadOnlyList<string> ChangedFiles(IReadOnlyList<ReshadeFile> owned, IReadOnlyDictionary<string, string?> readings, string dllPath)
    {
        return owned.Select(mine => ActualPathOf(mine.Path, dllPath)).Zip(owned)
            .Where(pair => !SameHash(readings.GetValueOrDefault(pair.First), pair.Second.Sha256)).Select(pair => pair.First).ToList();
    }

    private static ReshadeFile? OwnedOf(IReadOnlyList<ReshadeFile> files, string path) =>
        files.FirstOrDefault(file => string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase));

    private static bool SameHash(string? first, string? second) => first is not null && second is not null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ReshadeInstallActions.cs, launcher/Core/Actions/ReshadeActions.cs and launcher/Tests/Rules/ReshadePackageRulesTests.cs)
}
