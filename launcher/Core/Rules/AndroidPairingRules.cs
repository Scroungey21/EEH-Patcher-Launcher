// FILE: launcher/Core/Rules/AndroidPairingRules.cs
// WHAT: Which files make the imported Android build, for each source (BUILD_PROMPT 5.1, 5.1.1): separate files and the XAPK strictly (one base APK, its splits, at most one main and one patch OBB, else a refusal), a folder and an APK's folder leniently (one base APK of the game, its splits, the best OBB of each kind, everything else named in files_ignored), the phone strictly for its APKs and leniently for its OBBs. Gives roles, canonical stored names, the refusal code and sentence, and the warnings. Pure: candidates in, a pairing or a refusal out.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/AndroidCandidate.cs, launcher/Core/Shapes/AndroidPairing.cs, launcher/Core/Shapes/AndroidPlannedFile.cs, launcher/Core/Shapes/AndroidManifestFacts.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/XapkManifest.cs, launcher/Core/Rules/ExpansionFileRules.cs, launcher/Core/Rules/AndroidWarningRules.cs
// EDIT HERE: the game's package, the stored APK names and the refusal sentences are the constants in SETUP; the rules are in launcher/ARCHITECTURE.md section 9 "OBB names and pairing".

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class AndroidPairingRules
{
    public const string GamePackage = "com.gamevil.elements";
    public const string BaseStoredName = "base.apk";
    private const string SplitPrefix = "split_";
    private const string ApkExtension = ".apk";
    private const string ObbExtension = ".obb";
    private const string Unreadable = "{0}: {1}. Nothing was imported.";
    private const string NotApkOrObb = "{0} is neither an APK nor an OBB file. Nothing was imported.";
    private const string BadObbName = "{0} is not named main.<version code>.<package>.obb or patch.<version code>.<package>.obb. Nothing was imported.";
    private const string NoBaseApk = "{0} holds no base APK of Elements: Epic Heroes. Nothing was imported.";
    private const string SeveralBases = "{0} holds more than one base APK ({1}); choose the one to import with Separate files. Nothing was imported.";
    private const string OtherPackage = "{0} is the Android package {1}, not Elements: Epic Heroes (com.gamevil.elements). Nothing was imported.";
    private const string SplitOtherVersion = "{0} is for version code {1}, the base APK is {2}. Nothing was imported.";
    private const string SplitTwice = "{0} and {1} are both the split {2}. Nothing was imported.";
    private const string SplitBadName = "{0} names its split \"{1}\", which the launcher cannot store. Nothing was imported.";
    private const string TwoObbs = "{0} and {1} are both a {2} OBB. Nothing was imported.";
    private const string SplitChosen = "{0} is a split APK ({1}); choose the base APK. Nothing was imported.";
    private const string NoReason = "it is not a readable APK";
    private const string ManifestDisagrees = "{0}'s manifest.json says {1} but its APK says {2}. Nothing was imported.";
    private static readonly Regex SplitNamePattern = new("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Separate files: every file must be a readable APK or an OBB with a parsable name; then the strict APK and OBB checks.
    public static (AndroidPairing? Pairing, ErrorCode? Code, string? Problem) ForFiles(IReadOnlyList<AndroidCandidate> candidates, string label)
    {
        foreach (AndroidCandidate candidate in candidates)
        {
            (ErrorCode, string)? refused = IsApk(candidate.SourceName) ? (candidate.Facts is null ? Refuse(ErrorCode.AndroidSourceInvalid, Unreadable, candidate.SourceName, Reason(candidate)) : null)
                : IsObb(candidate.SourceName) ? (candidate.Expansion is null ? Refuse(ErrorCode.AndroidSourceInvalid, BadObbName, candidate.SourceName) : null)
                : Refuse(ErrorCode.AndroidSourceInvalid, NotApkOrObb, candidate.SourceName);
            if (refused is (ErrorCode code, string problem))
            {
                return (null, code, problem);
            }
        }
        return Strict(candidates.Where(item => item.Facts is not null).ToList(), candidates.Where(item => item.Expansion is not null).ToList(), label);
    }

    // The XAPK: the APKs extracted from it (manifests read from the copies) and its listed expansions; manifest.json must agree with the base APK.
    public static (AndroidPairing? Pairing, ErrorCode? Code, string? Problem) ForArchive(IReadOnlyList<AndroidCandidate> apks, IReadOnlyList<AndroidCandidate> obbs, XapkManifest manifest, string archiveName)
    {
        AndroidCandidate? unreadable = apks.FirstOrDefault(apk => apk.Facts is null);
        AndroidCandidate? badObb = obbs.FirstOrDefault(obb => obb.Expansion is null);
        List<AndroidManifestFacts> bases = apks.Select(apk => apk.Facts).OfType<AndroidManifestFacts>().Where(facts => facts.Split is null).ToList();
        AndroidManifestFacts? only = bases.Count == 1 ? bases[0] : null;
        (ErrorCode, string)? refused = unreadable is not null ? Refuse(ErrorCode.AndroidSourceInvalid, Unreadable, unreadable.SourceName, Reason(unreadable))
            : badObb is not null ? Refuse(ErrorCode.AndroidSourceInvalid, BadObbName, badObb.SourceName)
            : only is not null && only.Package != manifest.PackageName ? Refuse(ErrorCode.AndroidSourceInvalid, ManifestDisagrees, archiveName, "package " + manifest.PackageName, "package " + only.Package)
            : only is not null && only.VersionCode != manifest.VersionCode ? Refuse(ErrorCode.AndroidSourceInvalid, ManifestDisagrees, archiveName, Code(manifest.VersionCode), Code(only.VersionCode))
            : null;
        return refused is (ErrorCode code, string problem) ? (null, code, problem) : Strict(apks, obbs, archiveName);
    }

    // A folder: exactly one base APK of the game (several refused, none refused), then the lenient choice of splits and OBBs.
    public static (AndroidPairing? Pairing, ErrorCode? Code, string? Problem) ForFolder(IReadOnlyList<AndroidCandidate> candidates, string folderName)
    {
        List<AndroidCandidate> bases = candidates.Where(item => item.Facts is { Split: null, Package: GamePackage }).ToList();
        AndroidCandidate? other = candidates.FirstOrDefault(item => item.Facts is not null && item.Facts.Package != GamePackage);
        (ErrorCode, string)? refused = bases.Count > 1 ? Refuse(ErrorCode.AndroidSourceInvalid, SeveralBases, folderName, Names(bases))
            : bases.Count == 0 && other is not null ? Refuse(ErrorCode.AndroidPackageMismatch, OtherPackage, other.SourceName, other.Facts!.Package)
            : bases.Count == 0 ? Refuse(ErrorCode.AndroidSourceInvalid, NoBaseApk, folderName)
            : null;
        return refused is (ErrorCode code, string problem) ? (null, code, problem) : Lenient(bases[0], candidates, [], null);
    }

    // An APK file: the folder rule with the chosen APK fixed as the base; it must be a readable base APK of the game.
    public static (AndroidPairing? Pairing, ErrorCode? Code, string? Problem) ForApk(AndroidCandidate chosen, IReadOnlyList<AndroidCandidate> neighbours)
    {
        (ErrorCode, string)? refused = chosen.Facts is null ? Refuse(ErrorCode.AndroidSourceInvalid, Unreadable, chosen.SourceName, Reason(chosen))
            : chosen.Facts.Split is not null ? Refuse(ErrorCode.AndroidSourceInvalid, SplitChosen, chosen.SourceName, chosen.Facts.Split)
            : chosen.Facts.Package != GamePackage ? Refuse(ErrorCode.AndroidPackageMismatch, OtherPackage, chosen.SourceName, chosen.Facts.Package)
            : null;
        List<AndroidCandidate> others = neighbours.Where(item => !string.Equals(item.Source, chosen.Source, StringComparison.OrdinalIgnoreCase)).ToList();
        return refused is (ErrorCode code, string problem) ? (null, code, problem) : Lenient(chosen, [chosen, .. others], [], null);
    }

    // The phone: its APKs strictly (pm path lists only this package's base and splits), its OBB folder leniently; an unreadable OBB folder warns.
    public static (AndroidPairing? Pairing, ErrorCode? Code, string? Problem) ForPhone(IReadOnlyList<AndroidCandidate> apks, IReadOnlyList<AndroidCandidate> obbs, string? unreadableReason)
    {
        AndroidCandidate? unreadable = apks.FirstOrDefault(apk => apk.Facts is null);
        if (unreadable is not null)
        {
            return (null, ErrorCode.AndroidSourceInvalid, Format(Unreadable, unreadable.SourceName, Reason(unreadable)));
        }
        var checkedApks = CheckApks(apks, "The phone");
        if (checkedApks.Refused is (ErrorCode code, string problem))
        {
            return (null, code, problem);
        }
        AndroidCandidate first = checkedApks.Base!;
        return Lenient(first, [.. apks, .. obbs], checkedApks.Splits, unreadableReason);
    }

    // The base APK's stored name or a split's (split_<split name>.apk).
    public static string ApkStoredName(AndroidManifestFacts facts) => facts.Split is null ? BaseStoredName : SplitPrefix + facts.Split + ApkExtension;

    public static bool IsApk(string name) => name.EndsWith(ApkExtension, StringComparison.OrdinalIgnoreCase);

    public static bool IsObb(string name) => name.EndsWith(ObbExtension, StringComparison.OrdinalIgnoreCase);

    // Separate files, the XAPK: the APK checks, then at most one OBB of each kind, all of the game's package.
    private static (AndroidPairing? Pairing, ErrorCode? Code, string? Problem) Strict(IReadOnlyList<AndroidCandidate> apks, IReadOnlyList<AndroidCandidate> obbs, string label)
    {
        var checkedApks = CheckApks(apks, label);
        AndroidCandidate? foreign = obbs.FirstOrDefault(obb => obb.Expansion!.Package != GamePackage);
        IGrouping<AndroidFileRole, AndroidCandidate>? twice = obbs.GroupBy(obb => obb.Expansion!.Role).FirstOrDefault(group => group.Count() > 1);
        (ErrorCode, string)? refused = checkedApks.Refused
            ?? (foreign is not null ? Refuse(ErrorCode.AndroidPackageMismatch, OtherPackage, foreign.SourceName, foreign.Expansion!.Package)
            : twice is not null ? Refuse(ErrorCode.AndroidSourceInvalid, TwoObbs, twice.First().SourceName, twice.Skip(1).First().SourceName, KindWord(twice.Key))
            : null);
        if (refused is (ErrorCode code, string problem))
        {
            return (null, code, problem);
        }
        AndroidCandidate? main = obbs.FirstOrDefault(obb => obb.Expansion!.Role == AndroidFileRole.MainObb);
        AndroidCandidate? patch = obbs.FirstOrDefault(obb => obb.Expansion!.Role == AndroidFileRole.PatchObb);
        return (Assemble(checkedApks.Base!, checkedApks.Splits, main, patch, [], null), null, null);
    }

    // Exactly one base APK of the game; every other APK a split of the same package and version code with a storable split name, unique with case ignored
    // (the stored names split_<name>.apk must not collide on NTFS).
    private static (AndroidCandidate? Base, IReadOnlyList<AndroidCandidate> Splits, (ErrorCode, string)? Refused) CheckApks(IReadOnlyList<AndroidCandidate> apks, string label)
    {
        List<AndroidCandidate> bases = apks.Where(apk => apk.Facts!.Split is null).ToList();
        List<AndroidCandidate> splits = apks.Where(apk => apk.Facts!.Split is not null).OrderBy(apk => apk.Facts!.Split, StringComparer.OrdinalIgnoreCase).ThenBy(apk => apk.Facts!.Split, StringComparer.Ordinal).ToList();
        AndroidManifestFacts? facts = bases.Count == 1 ? bases[0].Facts : null;
        (ErrorCode, string)? refused = bases.Count == 0 ? Refuse(ErrorCode.AndroidSourceInvalid, NoBaseApk, label)
            : bases.Count > 1 ? Refuse(ErrorCode.AndroidSourceInvalid, SeveralBases, label, Names(bases))
            : facts!.Package != GamePackage ? Refuse(ErrorCode.AndroidPackageMismatch, OtherPackage, bases[0].SourceName, facts.Package)
            : SplitProblem(splits, facts);
        return (refused is null ? bases[0] : null, splits, refused);
    }

    private static (ErrorCode, string)? SplitProblem(IReadOnlyList<AndroidCandidate> splits, AndroidManifestFacts facts)
    {
        for (int index = 0; index < splits.Count; index++)
        {
            AndroidCandidate split = splits[index];
            AndroidManifestFacts own = split.Facts!;
            (ErrorCode, string)? refused = own.Package != facts.Package ? Refuse(ErrorCode.AndroidPackageMismatch, OtherPackage, split.SourceName, own.Package)
                : own.VersionCode != facts.VersionCode ? Refuse(ErrorCode.AndroidSourceInvalid, SplitOtherVersion, split.SourceName, own.VersionCode, facts.VersionCode)
                : !SplitNamePattern.IsMatch(own.Split!) ? Refuse(ErrorCode.AndroidSourceInvalid, SplitBadName, split.SourceName, own.Split!)
                : index > 0 && string.Equals(splits[index - 1].Facts!.Split, own.Split, StringComparison.OrdinalIgnoreCase) ? Refuse(ErrorCode.AndroidSourceInvalid, SplitTwice, splits[index - 1].SourceName, split.SourceName, own.Split!)
                : null;
            if (refused is not null)
            {
                return refused;
            }
        }
        return null;
    }

    // The folder, the APK's folder and the phone's OBBs: the splits that fit the base (unless given), the best OBB of each kind, and every other
    // candidate named in one files_ignored warning.
    private static (AndroidPairing? Pairing, ErrorCode? Code, string? Problem) Lenient(AndroidCandidate first, IReadOnlyList<AndroidCandidate> all, IReadOnlyList<AndroidCandidate> givenSplits, string? unreadableReason)
    {
        AndroidManifestFacts facts = first.Facts!;
        IReadOnlyList<AndroidCandidate> splits = givenSplits.Count > 0 ? givenSplits : FittingSplits(all, facts);
        AndroidCandidate? main = Best(all, AndroidFileRole.MainObb, facts.VersionCode);
        AndroidCandidate? patch = Best(all, AndroidFileRole.PatchObb, facts.VersionCode);
        var kept = new HashSet<AndroidCandidate>([first, .. splits, .. new[] { main, patch }.OfType<AndroidCandidate>()]);
        List<string> ignored = all.Where(item => !kept.Contains(item)).Select(item => item.SourceName).ToList();
        return (Assemble(first, splits, main, patch, ignored, unreadableReason), null, null);
    }

    // Splits of the base's package and version code with a storable name; the first (by file name) of each split name, case ignored (split_config.A.apk and
    // split_config.a.apk would be one file on NTFS).
    private static IReadOnlyList<AndroidCandidate> FittingSplits(IReadOnlyList<AndroidCandidate> all, AndroidManifestFacts facts)
    {
        return all
            .Where(item => item.Facts is { Split: not null } own && own.Package == facts.Package && own.VersionCode == facts.VersionCode && SplitNamePattern.IsMatch(own.Split))
            .OrderBy(item => item.SourceName, StringComparer.Ordinal)
            .GroupBy(item => item.Facts!.Split, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(item => item.Facts!.Split, StringComparer.Ordinal)
            .ToList();
    }

    // The game's OBB of that kind whose version code is the APK's; else the one with the highest version code (warned by Assemble); ties by file name.
    private static AndroidCandidate? Best(IReadOnlyList<AndroidCandidate> all, AndroidFileRole role, int versionCode)
    {
        return all
            .Where(item => item.Expansion is { } name && name.Role == role && name.Package == GamePackage)
            .OrderByDescending(item => item.Expansion!.VersionCode == versionCode)
            .ThenByDescending(item => item.Expansion!.VersionCode)
            .ThenBy(item => item.SourceName, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    // The planned files in stored order (base, splits by name, main, patch) and the warnings (obb_unreadable, main_obb_missing, obb_version_mismatch, files_ignored).
    private static AndroidPairing Assemble(AndroidCandidate first, IReadOnlyList<AndroidCandidate> splits, AndroidCandidate? main, AndroidCandidate? patch, IReadOnlyList<string> ignored, string? unreadableReason)
    {
        AndroidManifestFacts facts = first.Facts!;
        var files = new List<AndroidPlannedFile> { new(AndroidFileRole.Base, BaseStoredName, first) };
        files.AddRange(splits.Select(split => new AndroidPlannedFile(AndroidFileRole.Split, ApkStoredName(split.Facts!), split)).OrderBy(file => file.StoredName, StringComparer.Ordinal));
        files.AddRange(new[] { main, patch }.OfType<AndroidCandidate>().Select(obb => new AndroidPlannedFile(obb.Expansion!.Role, ExpansionFileRules.StoredName(obb.Expansion), obb)));
        var warnings = new List<AndroidWarning>();
        if (unreadableReason is not null)
        {
            warnings.Add(AndroidWarningRules.ObbUnreadable(unreadableReason));
        }
        if (main is null)
        {
            warnings.Add(AndroidWarningRules.MainObbMissing(facts.VersionCode, facts.Package));
        }
        warnings.AddRange(new[] { main, patch }.OfType<AndroidCandidate>().Where(obb => obb.Expansion!.VersionCode != facts.VersionCode)
            .Select(obb => AndroidWarningRules.ObbVersionMismatch(obb.SourceName, obb.Expansion!.VersionCode, facts.VersionCode)));
        if (ignored.Count > 0)
        {
            warnings.Add(AndroidWarningRules.FilesIgnored(ignored));
        }
        return new AndroidPairing(facts, files, warnings);
    }

    // Why an APK could not be read; never empty, so a refusal never reads "name: ."
    private static string Reason(AndroidCandidate candidate) => string.IsNullOrWhiteSpace(candidate.Problem) ? NoReason : candidate.Problem;

    private static string KindWord(AndroidFileRole role) => role == AndroidFileRole.PatchObb ? "patch" : "main";

    private static string Code(int versionCode) => Format("version code {0}", versionCode);

    private static string Names(IEnumerable<AndroidCandidate> candidates) => AndroidWarningRules.NameList(candidates.Select(item => item.SourceName));

    private static (ErrorCode, string)? Refuse(ErrorCode code, string template, params object[] values) => (code, Format(template, values));

    private static string Format(string template, params object[] values) => string.Format(CultureInfo.InvariantCulture, template, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidSourceActions.cs and launcher/Core/Actions/AndroidPhoneActions.cs)
}
