// FILE: launcher/Core/Rules/ModStoreRules.cs
// WHAT: What installing a mod does to the store (BUILD_PROMPT 7.2): a first install, the same version with the same bytes (nothing to do), an upgrade, or the same or an older version with other bytes (refused with MOD_VERSION_EXISTS unless --replace); plus the store record written for a version.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ModInstallOutcome.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModStoreRecord.cs, launcher/Core/Shapes/ModStoreFile.cs, launcher/Core/Shapes/ModSource.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/SemanticVersion.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/SemanticVersionRules.cs
// EDIT HERE: the sentences are in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModStoreRules
{
    private const string SameVersionMessage = "{0} {1} is already installed with different files. Install with --replace to overwrite it. Nothing was installed.";
    private const string OlderMessage = "{0} {1} is installed, which is newer than {2}. Install with --replace to go back to {2}. Nothing was installed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // installed is the current store record of this id (null: not installed); incoming the files of the ZIP being installed.
    public static ModInstallOutcome OutcomeOf(ModStoreRecord? installed, ModManifest incoming, IReadOnlyList<ModStoreFile> incomingFiles, bool replace)
    {
        if (installed is null)
        {
            return ModInstallOutcome.First;
        }
        int order = ModRules.SameVersionFolder(incoming.Version, installed.Version) ? 0 : SemanticVersionRules.Compare(VersionOf(incoming.Version), VersionOf(installed.Version));
        if (order == 0 && SameFiles(installed.Files, incomingFiles))
        {
            return ModInstallOutcome.Unchanged;
        }
        return order > 0 ? ModInstallOutcome.Upgrade : replace ? ModInstallOutcome.Replace : ModInstallOutcome.VersionExists;
    }

    // The MOD_VERSION_EXISTS refusal for an outcome, or null.
    public static ModProblem? OutcomeProblem(ModInstallOutcome outcome, ModStoreRecord? installed, ModManifest incoming)
    {
        if (outcome != ModInstallOutcome.VersionExists || installed is null)
        {
            return null;
        }
        bool same = ModRules.SameVersionFolder(installed.Version, incoming.Version);
        string message = same ? string.Format(CultureInfo.InvariantCulture, SameVersionMessage, incoming.Name, incoming.Version)
            : string.Format(CultureInfo.InvariantCulture, OlderMessage, incoming.Name, installed.Version, incoming.Version);
        return new ModProblem(ErrorCode.ModVersionExists, message);
    }

    // Same paths (case ignored) with the same hashes.
    public static bool SameFiles(IReadOnlyList<ModStoreFile> first, IReadOnlyList<ModStoreFile> second)
    {
        return first.Count == second.Count && first.All(file => second.Any(other => ModRules.SameSlot(other.Path, file.Path) && HashRules.SameOrBothAbsent(other.Sha256, file.Sha256)));
    }

    // The record kept beside a stored version (the clock reading is passed in), files sorted by path.
    public static ModStoreRecord RecordOf(ModManifest manifest, ModSource source, IReadOnlyList<ModStoreFile> files, DateTimeOffset installedUtc)
    {
        return new ModStoreRecord(manifest.Id, manifest.Version, installedUtc, source, files.OrderBy(file => file.Path, ModRules.PathComparer).ToList());
    }

    private static SemanticVersion VersionOf(string text) => SemanticVersionRules.Parse(text).Version ?? new SemanticVersion(0, 0, 0, []);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod install action and launcher/Tests/Rules/ModStoreRulesTests.cs)
}
