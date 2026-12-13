// FILE: launcher/Core/Rules/ModArchiveRules.cs
// WHAT: The layout of a mod ZIP (BUILD_PROMPT 7.2): eeh-mod.json at the root (a manifest only inside a folder is refused), every file the manifest lists present exactly once with the exact spelling, nothing else except the root README*, LICENSE*, CHANGELOG*, preview.png and preview.jpg (folder entries ignored), no encrypted entry, and the packer's sha256 checked against the extracted bytes.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModFile.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/ZipArchiveRules.cs, launcher/Core/Rules/HashRules.cs
// EDIT HERE: the files a ZIP may carry besides the listed ones are in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModArchiveRules
{
    public const string Ending = "Nothing was installed.";
    private static readonly IReadOnlyList<string> ExtraPrefixes = ["README", "LICENSE", "CHANGELOG"];
    private static readonly IReadOnlyList<string> ExtraNames = ["preview.png", "preview.jpg"];
    private const string NoManifestMessage = "{0} has no eeh-mod.json at its top. Nothing was installed.";
    private const string NestedManifestMessage = "{0} has eeh-mod.json only inside the folder {1}; the launcher reads it at the top of the ZIP. Repack the mod with eeh-mod.json at the top. Nothing was installed.";
    private const string MissingMessage = "{0} lists {1}, which the ZIP does not hold. Nothing was installed.";
    private const string UndeclaredMessage = "{0} holds {1}, which eeh-mod.json does not list. Nothing was installed.";
    private const string HashMessage = "{0} in {1} does not match the sha256 in eeh-mod.json. Nothing was installed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Before the manifest is read: the shared ZIP checks, then eeh-mod.json at the root (or the sentence naming the folder that holds it).
    public static string? EntriesProblem(string zipName, IReadOnlyList<ArchiveEntry> entries)
    {
        if (ZipArchiveRules.ArchiveProblem(zipName, entries, Ending) is { } unsafeName)
        {
            return unsafeName;
        }
        if (entries.Any(entry => entry.Name == ModRules.ManifestName))
        {
            return null;
        }
        ArchiveEntry? nested = entries.FirstOrDefault(entry => entry.Name.EndsWith("/" + ModRules.ManifestName, StringComparison.Ordinal));
        return nested is null ? Format(NoManifestMessage, zipName) : Format(NestedManifestMessage, zipName, nested.Name[..nested.Name.LastIndexOf('/')]);
    }

    // After the manifest is read: every listed path present with the exact spelling, no undeclared file, and the sizes and encryption of what is extracted.
    public static string? LayoutProblem(string zipName, IReadOnlyList<ArchiveEntry> entries, ModManifest manifest)
    {
        var names = new HashSet<string>(entries.Select(entry => entry.Name), StringComparer.Ordinal);
        string? missing = manifest.Files.Select(file => file.Path).FirstOrDefault(path => !names.Contains(path));
        if (missing is not null)
        {
            return Format(MissingMessage, ModRules.ManifestName, missing);
        }
        var listed = new HashSet<string>(manifest.Files.Select(file => file.Path), StringComparer.Ordinal);
        ArchiveEntry? undeclared = entries.FirstOrDefault(entry => !entry.Name.EndsWith('/') && !listed.Contains(entry.Name) && !Allowed(entry.Name));
        if (undeclared is not null)
        {
            return Format(UndeclaredMessage, zipName, undeclared.Name);
        }
        List<ArchiveEntry> extracted = entries.Where(entry => listed.Contains(entry.Name) || entry.Name == ModRules.ManifestName).ToList();
        return ZipArchiveRules.ExtractionProblem(zipName, extracted, Ending);
    }

    // The ZIP's manifest itself and the root README*, LICENSE*, CHANGELOG* (case ignored), preview.png and preview.jpg.
    public static bool Allowed(string name)
    {
        return name == ModRules.ManifestName || (!name.Contains('/')
            && (ExtraPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) || ExtraNames.Contains(name, StringComparer.OrdinalIgnoreCase)));
    }

    // The first listed file whose extracted bytes do not match the packer's sha256 (files without one are not checked), as the refusal sentence.
    public static string? HashProblem(string zipName, ModManifest manifest, IReadOnlyDictionary<string, string> extractedHashes)
    {
        ModFile? wrong = manifest.Files.FirstOrDefault(file => file.Sha256 is not null
            && !HashRules.SameOrBothAbsent(file.Sha256, extractedHashes.GetValueOrDefault(file.Path)));
        return wrong is null ? null : Format(HashMessage, wrong.Path, zipName);
    }

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod install action and launcher/Tests/Rules/ModArchiveRulesTests.cs)
}
