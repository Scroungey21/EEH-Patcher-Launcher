// FILE: launcher/Core/Rules/ModPathRules.cs
// WHAT: Where a mod may write (BUILD_PROMPT 7.2 "a mod may write only inside the game folder"): the path syntax (printable ASCII, forward slashes, no device names, no 8.3 aliases), the places each kind may change, the deny list every kind shares (code, the patch's and the launcher's own files, the game's log), the op check against the state before mods, the 259-character limit and the slot spelling.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModFileOperation.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/FileCheckRules.cs
// EDIT HERE: the deny lists and the textures pattern are in SETUP; every phrase completes "the path \"...\" <phrase>".

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModPathRules
{
    public const int MaximumPathLength = 240;
    // Unity 4.6's long-path support was not checked, so every full path stays within the classic MAX_PATH (260 with the terminating zero).
    public const int MaximumFullPathLength = 259;
    private static readonly IReadOnlyList<string> DeviceNames = ["con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9"];
    private static readonly IReadOnlyList<string> DeniedFolders = ["epic_Data/Managed", "epic_Data/Mono", "epic_Data/Plugins", "eeh_test"];
    private static readonly IReadOnlyList<string> DeniedFiles = ["epic_Data/mainData", "epic_Data/mainData.aa_orig", "epic_Data/output_log.txt", "epic.exe",
        "steam_api.dll", "steam_api64.dll", "steam_appid.txt", "d3d9.dll", "d3d9.dll.eeh-disabled", "ReShade.ini", "eeh_flags.json", "skip_tutorial.flag", FileCheckRules.SecretFileName];
    private static readonly IReadOnlyList<string> DeniedEndings = [".orig", "_orig", ".writing", ".eeh-writing", ".eeh-disabled"];
    private const string DeniedStart = ".eeh";
    private const string DataFolder = "epic_Data/";
    private const string StreamingFolder = "epic_Data/StreamingAssets/";
    private const string PresetFile = "ReShadePreset.ini";
    private const string ShaderFolder = "reshade-shaders/";
    private static readonly Regex TexturePattern = new(@"^epic_Data/(resources\.assets|sharedassets\d+\.assets|level\d+)\z", RegexOptions.IgnoreCase);
    private static readonly Regex ShortNamePattern = new(@"~\d");
    private static readonly char[] ForbiddenCharacters = ['\\', ':', '<', '>', '"', '|', '?', '*'];
    private const string EmptyPhrase = "is empty";
    private const string LongPhrase = "is longer than 240 characters";
    private const string AsciiPhrase = "holds a character outside printable ASCII";
    private const string CharacterPhrase = "holds a backslash, a colon or one of < > \" | ? *";
    private const string RootedPhrase = "starts with /";
    private const string DotPhrase = "has an empty, . or .. folder";
    private const string TrailingPhrase = "has a part that ends in a space or a dot";
    private const string DevicePhrase = "names a Windows device (CON, PRN, AUX, NUL, COM1-9, LPT1-9)";
    private const string ShortNamePhrase = "looks like a short-name alias (~ and a digit)";
    private const string DeniedPhrase = "is a file that game code, the offline patch, ReShade or the launcher keeps for itself; no mod may change it";
    private const string KindPhrase = "is outside what a {0} mod may change ({1})";
    private const string ReplaceMessage = "{0} expects to replace {1}, which this game does not have.";
    private const string AdditionMessage = "{0} expects to add {1}, which this game already has.";
    private const string FullLengthMessage = "{0} would be longer than {1} characters, which Windows and the game may not open.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The first reason a path may not be written by a mod of this kind, or null. il-patch mods are refused as a whole, not per path.
    public static string? Problem(ModKind kind, string path) => SyntaxProblem(path) ?? DeniedProblem(path) ?? KindProblem(kind, path);

    // Syntax only: what Windows and the store need for a path to name exactly one file.
    public static string? SyntaxProblem(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return EmptyPhrase;
        }
        return path.Length > MaximumPathLength ? LongPhrase
            : path.Any(character => character < 0x20 || character > 0x7E) ? AsciiPhrase
            : path.IndexOfAny(ForbiddenCharacters) >= 0 ? CharacterPhrase
            : path.StartsWith('/') ? RootedPhrase
            : SegmentProblem(path.Split('/'));
    }

    private static string? SegmentProblem(string[] segments)
    {
        return segments.Any(segment => segment is "" or "." or "..") ? DotPhrase
            : segments.Any(segment => segment.EndsWith(' ') || segment.EndsWith('.')) ? TrailingPhrase
            : segments.Any(IsDeviceName) ? DevicePhrase
            : segments.Any(segment => ShortNamePattern.IsMatch(segment)) ? ShortNamePhrase
            : null;
    }

    // A Windows device name, with or without an extension ("nul", "CON.txt", "com1.tar.gz").
    public static bool IsDeviceName(string segment)
    {
        int dot = segment.IndexOf('.');
        string stem = dot < 0 ? segment : segment[..dot];
        return DeviceNames.Contains(stem, StringComparer.OrdinalIgnoreCase);
    }

    // Denied for every kind, case ignored: code and runtime folders, the files detect, the patch, ReShade and the launcher use, the game's log, the
    // secret file, and any name that looks like the launcher's or the patch's own working files.
    public static string? DeniedProblem(string path)
    {
        string last = path[(path.LastIndexOf('/') + 1)..];
        bool denied = DeniedFolders.Any(folder => path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase) || ModRules.SameSlot(path, folder))
            || DeniedFiles.Any(file => ModRules.SameSlot(path, file))
            || string.Equals(last, FileCheckRules.SecretFileName, StringComparison.OrdinalIgnoreCase)
            || DeniedEndings.Any(ending => last.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            || last.StartsWith(DeniedStart, StringComparison.OrdinalIgnoreCase);
        return denied ? DeniedPhrase : null;
    }

    // The allow list of each kind (case ignored).
    public static string? KindProblem(ModKind kind, string path)
    {
        bool allowed = kind switch
        {
            ModKind.Textures => TexturePattern.IsMatch(path),
            ModKind.Assets => path.StartsWith(DataFolder, StringComparison.OrdinalIgnoreCase),
            ModKind.ReshadePreset => ModRules.SameSlot(path, PresetFile) || path.StartsWith(ShaderFolder, StringComparison.OrdinalIgnoreCase),
            ModKind.Config => path.StartsWith(StreamingFolder, StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
        return allowed ? null : string.Format(CultureInfo.InvariantCulture, KindPhrase, WireNameOf(kind), PlacesOf(kind));
    }

    private static string WireNameOf(ModKind kind) => kind switch
    {
        ModKind.Textures => "textures",
        ModKind.Assets => "assets",
        ModKind.ReshadePreset => "reshade-preset",
        ModKind.Config => "config",
        _ => "il-patch",
    };

    private static string PlacesOf(ModKind kind) => kind switch
    {
        ModKind.Textures => "epic_Data/resources.assets, epic_Data/sharedassets<N>.assets and epic_Data/level<N>",
        ModKind.Assets => "files under epic_Data/",
        ModKind.ReshadePreset => "ReShadePreset.ini and files under reshade-shaders/",
        _ => "files under epic_Data/StreamingAssets/",
    };

    // The op checked against the state before mods (the recorded original, or the live file when no mod owns the path): replace needs the file, add
    // needs it absent. The sentence names the mod and the path; null when the op fits.
    public static string? OperationProblem(string modId, ModFileOperation operation, string path, bool presentBefore)
    {
        return operation switch
        {
            ModFileOperation.Replace when !presentBefore => string.Format(CultureInfo.InvariantCulture, ReplaceMessage, modId, path),
            ModFileOperation.Addition when presentBefore => string.Format(CultureInfo.InvariantCulture, AdditionMessage, modId, path),
            _ => null,
        };
    }

    // A full path (store, originals, set-aside copy or game file) of 260 characters or more, or null.
    public static string? FullPathProblem(string fullPath)
    {
        return fullPath.Length > MaximumFullPathLength ? string.Format(CultureInfo.InvariantCulture, FullLengthMessage, fullPath, MaximumFullPathLength) : null;
    }

    // The slot's spelling: a known spelling of the same path (the baseline's, or an existing deployed entry's) wins; otherwise the path as written.
    public static string SpellingOf(string path, IEnumerable<string> knownSpellings)
    {
        return knownSpellings.FirstOrDefault(known => ModRules.SameSlot(known, path)) ?? path;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/ModManifestRules.cs, launcher/Core/Rules/ModPlanRules.cs and the tests)
}
