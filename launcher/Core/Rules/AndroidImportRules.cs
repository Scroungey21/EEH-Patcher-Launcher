// FILE: launcher/Core/Rules/AndroidImportRules.cs
// WHAT: The Android import's decisions (BUILD_PROMPT 5.1, 5.1.1, 7.1): which --json-args fit each source kind, build.json from the pairing and the measured copies, the comparison key, the outcome against the stored build (imported, unchanged, completed, replaced, or ANDROID_VERSION_EXISTS), the source description (file names only, never a folder or a serial), the bytes needed on the disk, the progress throttle and units, and the refusal sentences. Pure: time and measurements are passed in.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidPairing.cs, launcher/Core/Shapes/AndroidManifestFacts.cs, launcher/Core/Shapes/AndroidSource.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/ErrorCode.cs
// EDIT HERE: the sentences, the free-space margin and the progress step names are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class AndroidImportRules
{
    public const long FreeSpaceMargin = 64L * 1024 * 1024;
    public const string ReadingStep = "reading";
    public const string CopyingStep = "copying";
    public const string PullingStep = "pulling";
    public const string CheckingStep = "checking";
    public const string StoringStep = "storing";
    public const string NoSource = "Give \"source\" (apk, xapk, files, folder or adb) and its path, files or serial. Nothing was imported.";
    public const string NoPath = "Give \"path\": the {0} to import. Nothing was imported.";
    public const string NoFiles = "Give \"files\": the APK and OBB files to import together. Nothing was imported.";
    public const string NotUsed = "\"{0}\" is not used by the {1} source.";
    public const string NoFile = "There is no file {0}. Nothing was imported.";
    public const string NoFolder = "There is no folder {0}. Nothing was imported.";
    public const string NotArchive = "{0} is not a readable APK or XAPK (the archive is damaged or cut short). Nothing was imported.";
    public const string DamagedEntry = "{0} could not be read: {1}. Nothing was imported.";
    public const string NamedProblem = "{0}: {1}. Nothing was imported.";
    public const string FolderFailed = "The launcher could not create a folder in {0} to import into. Nothing was imported.";
    public const string VersionExists = "Version {0} (version code {1}) is already imported with other files ({2}). Replace it? Your source files are not touched.";
    public const string DiskFull = "{0} has {1} free; the import needs {2}. Nothing was imported.";
    public const string DiskFilled = "The data folder's drive filled up while the build was copied. Nothing was imported.";
    public const string Busy = "Another Android import or removal is running on this data folder; try again when it has finished.";
    public const string Cancelled = "The import was stopped; nothing was stored.";
    public const string StoreFailed = "The imported build could not be put in {0}: {1}. Nothing was changed.";
    public const string RenameFailed = "a file could not be renamed";
    public const string SeeLog = "see launcher.log";
    private const string StoredUnreadable = "its build.json cannot be read";
    private const string OtherFiles = "the files differ";
    private const string OtherVersionName = "the version name is {0}";
    private const string OtherFile = "{0} differs";
    private const string MissingFile = "{0} is not in the new files";
    private const string AddedFile = "{0} is new";
    private const long ReportBytes = 8L * 1024 * 1024;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // INVALID_ARGUMENT for a missing source, a missing path or files, or a field the kind does not take; null when the arguments fit.
    public static (ErrorCode Code, string Message)? ArgumentsProblem(AndroidImportArguments arguments)
    {
        if (arguments.Source is not AndroidSourceKind kind || !Enum.IsDefined(kind))
        {
            return (ErrorCode.InvalidArgument, NoSource);
        }
        string kindName = KindName(kind);
        string? unused = kind switch
        {
            AndroidSourceKind.Files => arguments.Path is not null ? "path" : arguments.Serial is not null ? "serial" : arguments.Adb is not null ? "adb" : null,
            AndroidSourceKind.Adb => arguments.Path is not null ? "path" : arguments.Files is not null ? "files" : null,
            _ => arguments.Files is not null ? "files" : arguments.Serial is not null ? "serial" : arguments.Adb is not null ? "adb" : null,
        };
        string? missing = kind switch
        {
            AndroidSourceKind.Files => arguments.Files is not { Count: > 0 } || arguments.Files.Any(string.IsNullOrWhiteSpace) ? NoFiles : null,
            AndroidSourceKind.Adb => null,
            _ => string.IsNullOrWhiteSpace(arguments.Path) ? Format(NoPath, kind == AndroidSourceKind.Folder ? "folder" : kindName + " file") : null,
        };
        return unused is not null ? (ErrorCode.InvalidArgument, Format(NotUsed, unused, kindName))
            : missing is not null ? (ErrorCode.InvalidArgument, missing)
            : null;
    }

    // The wire word of a source kind (apk, xapk, files, folder, adb).
    public static string KindName(AndroidSourceKind kind) => kind.ToString().ToLowerInvariant();

    // build.json: the base's package, name and code, the files in stored order (base, splits by name, main OBB, patch OBB; hashes upper case).
    public static AndroidBuild BuildOf(AndroidPairing pairing, IReadOnlyList<AndroidBuildFile> files, AndroidSource source, DateTimeOffset now)
    {
        List<AndroidBuildFile> ordered = files
            .Select(file => file with { Sha256 = file.Sha256.ToUpperInvariant() })
            .OrderBy(file => RoleOrder(file.Role))
            .ThenBy(file => file.Name, StringComparer.Ordinal)
            .ToList();
        AndroidManifestFacts facts = pairing.Base;
        return new AndroidBuild(facts.Package, facts.VersionName, facts.VersionCode, ordered, pairing.Warnings, source, now);
    }

    private static int RoleOrder(AndroidFileRole role) => role switch
    {
        AndroidFileRole.Base => 0,
        AndroidFileRole.Split => 1,
        AndroidFileRole.MainObb => 2,
        _ => 3,
    };

    // The comparison key: package, versionCode, versionName and the files (role, name, size, SHA-256 case ignored), in order.
    public static bool SameKey(AndroidBuild stored, AndroidBuild fresh)
    {
        return stored.Package == fresh.Package && stored.VersionCode == fresh.VersionCode && stored.VersionName == fresh.VersionName
            && stored.Files.Count == fresh.Files.Count && stored.Files.Zip(fresh.Files).All(pair => SameFile(pair.First, pair.Second));
    }

    // True when fresh keeps every stored file byte-identical (same name, role, size, hash) and only adds files, with the same package, code and name.
    public static bool Completes(AndroidBuild stored, AndroidBuild fresh)
    {
        return stored.Package == fresh.Package && stored.VersionCode == fresh.VersionCode && stored.VersionName == fresh.VersionName
            && fresh.Files.Count > stored.Files.Count && stored.Files.All(old => fresh.Files.Any(file => SameFile(old, file)));
    }

    private static bool SameFile(AndroidBuildFile first, AndroidBuildFile second)
    {
        return first.Role == second.Role && first.Name == second.Name && first.Size == second.Size
            && string.Equals(first.Sha256, second.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    // True when every fresh file is byte-identical to a stored file (fewer files, none different), with the same package, code and name: the same files
    // again, such as the APK alone after the OBB was added, or a phone whose OBB folder cannot be read.
    public static bool IsSubset(AndroidBuild stored, AndroidBuild fresh)
    {
        return stored.Package == fresh.Package && stored.VersionCode == fresh.VersionCode && stored.VersionName == fresh.VersionName
            && fresh.Files.Count < stored.Files.Count && fresh.Files.All(file => stored.Files.Any(old => SameFile(old, file)));
    }

    // The outcome against the stored build of the same version code (null when none; storedUnreadable when its folder exists but build.json cannot be
    // read; storedIntact when every stored file exists with the size and SHA-256 build.json records), or the ANDROID_VERSION_EXISTS sentence naming the
    // first difference. Equal keys over a damaged store are Repaired (the fresh copies are what build.json describes); a subset is Unchanged only intact.
    public static (AndroidImportOutcome? Outcome, string? Refusal) OutcomeOf(AndroidBuild? stored, bool storedUnreadable, AndroidBuild fresh, bool replace, bool storedIntact)
    {
        if (stored is null && !storedUnreadable)
        {
            return (AndroidImportOutcome.Imported, null);
        }
        if (stored is not null && SameKey(stored, fresh))
        {
            return (storedIntact ? AndroidImportOutcome.Unchanged : AndroidImportOutcome.Repaired, null);
        }
        if (stored is not null && Completes(stored, fresh))
        {
            return (AndroidImportOutcome.Completed, null);
        }
        if (stored is not null && storedIntact && IsSubset(stored, fresh))
        {
            return (AndroidImportOutcome.Unchanged, null);
        }
        string code = fresh.VersionCode.ToString(CultureInfo.InvariantCulture);
        return replace ? (AndroidImportOutcome.Replaced, null) : (null, Format(VersionExists, fresh.VersionName, code, FirstDifference(stored, fresh)));
    }

    // The same ANDROID_VERSION_EXISTS sentence before any byte is copied, but only when the planned files' names, roles and sizes (hashes not known yet)
    // already prove that OutcomeOf would refuse: an unreadable store, another version name, a file of the same name with another role or size, or names
    // that are neither a subset nor a superset of the stored ones. Null with replace, without a stored build, or when only the hashes can decide.
    public static string? EarlyRefusal(AndroidBuild? stored, bool storedUnreadable, AndroidManifestFacts facts, IReadOnlyList<AndroidBuildFile> planned, bool replace)
    {
        if (replace || (stored is null && !storedUnreadable))
        {
            return null;
        }
        string? difference = stored is null ? StoredUnreadable
            : stored.Package != facts.Package ? OtherFiles
            : stored.VersionName != facts.VersionName ? Format(OtherVersionName, stored.VersionName)
            : SizeDifference(stored.Files, planned);
        return difference is null ? null : Format(VersionExists, facts.VersionName, facts.VersionCode.ToString(CultureInfo.InvariantCulture), difference);
    }

    // The first file of one name with another role or size, else the first name on one side only when neither side holds all of the other's names.
    private static string? SizeDifference(IReadOnlyList<AndroidBuildFile> stored, IReadOnlyList<AndroidBuildFile> planned)
    {
        AndroidBuildFile? changed = stored.FirstOrDefault(old => planned.Any(file => file.Name == old.Name && (file.Role != old.Role || file.Size != old.Size)));
        if (changed is not null)
        {
            return Format(OtherFile, changed.Name);
        }
        AndroidBuildFile? missing = stored.FirstOrDefault(old => planned.All(file => file.Name != old.Name));
        AndroidBuildFile? added = planned.FirstOrDefault(file => stored.All(old => old.Name != file.Name));
        return missing is not null && added is not null ? Format(MissingFile, missing.Name) : null;
    }

    private static string FirstDifference(AndroidBuild? stored, AndroidBuild fresh)
    {
        if (stored is null)
        {
            return StoredUnreadable;
        }
        if (stored.VersionName != fresh.VersionName)
        {
            return Format(OtherVersionName, stored.VersionName);
        }
        foreach (AndroidBuildFile old in stored.Files)
        {
            AndroidBuildFile? match = fresh.Files.FirstOrDefault(file => file.Name == old.Name);
            if (match is null || !SameFile(old, match))
            {
                return Format(match is null ? MissingFile : OtherFile, old.Name);
            }
        }
        AndroidBuildFile? added = fresh.Files.FirstOrDefault(file => stored.Files.All(old => old.Name != file.Name));
        return added is null ? OtherFiles : Format(AddedFile, added.Name);
    }

    // build.json's source description: the XAPK's or APK's file name, the given files' names, the folder's own name, or "phone <model>" (underscores as
    // spaces). Never a folder path and never a device serial.
    public static string DescriptionOf(AndroidSourceKind kind, IReadOnlyList<string> fileNames, string? folderName, string? model)
    {
        return kind switch
        {
            AndroidSourceKind.Folder => NameOf(folderName ?? string.Empty),
            AndroidSourceKind.Adb => "phone " + (string.IsNullOrWhiteSpace(model) ? "over USB" : model.Replace('_', ' ')),
            _ => string.Join(", ", fileNames.Select(NameOf)),
        };
    }

    // The last part of a path (after the last \ or /), trailing separators ignored; string work only.
    public static string NameOf(string path)
    {
        string trimmed = path.TrimEnd('\\', '/');
        int cut = trimmed.LastIndexOfAny(['\\', '/']);
        return cut < 0 ? trimmed : trimmed[(cut + 1)..];
    }

    // Every byte to copy plus the margin; saturates at long.MaxValue (a phone may report absurd sizes), never overflows; a negative size counts 0.
    public static long NeededBytes(IEnumerable<long> sizes)
    {
        return sizes.Aggregate(FreeSpaceMargin, (sum, size) => Math.Max(0, size) > long.MaxValue - sum ? long.MaxValue : sum + Math.Max(0, size));
    }

    // A progress line is due when the copy moved at least 1 % of the total or 8 MiB since the last line, and at the end.
    public static bool ShouldReport(long lastReportedBytes, long doneBytes, long totalBytes)
    {
        long step = Math.Max(1, Math.Min(totalBytes / 100, ReportBytes));
        return doneBytes >= totalBytes || doneBytes - lastReportedBytes >= step;
    }

    // Bytes as KiB for ProgressLine (ints), rounded down and capped.
    public static int Kibibytes(long bytes) => (int)Math.Clamp(bytes / 1024, 0, int.MaxValue);

    // "186.6 MB" (decimal megabytes, one decimal) for the free-space sentence.
    public static string SizeText(long bytes) => Format("{0:0.0} MB", bytes / 1_000_000.0);

    private static string Format(string template, params object[] values) => string.Format(CultureInfo.InvariantCulture, template, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the Android actions in launcher/Core/Actions/)
}
