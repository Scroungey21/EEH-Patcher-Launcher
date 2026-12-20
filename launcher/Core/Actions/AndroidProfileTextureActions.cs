// FILE: launcher/Core/Actions/AndroidProfileTextureActions.cs
// WHAT: Resolves a launcher profile's installed Android texture packages in load order before APK export.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AndroidWorkspaceTextureActions.cs, launcher/Core/Actions/WorkspaceTextureActions.cs, launcher/Core/Connections/ModStoreConnection.cs, launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/ModFile.cs, launcher/Core/Shapes/ModStoreFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AndroidProfileTextureActions
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static int Apply(IReadOnlyList<InstalledMod> mods, string? workspace, string apk, string staging)
    {
        var winners = new Dictionary<(string Source, long Id), WorkspaceTextureActions.Edit>();
        foreach (var edit in mods.SelectMany(ReadPackage))
        {
            winners[(edit.Asset.Source, edit.Asset.PathId)] = edit;
        }
        if (!string.IsNullOrWhiteSpace(workspace))
        {
            foreach (var edit in AndroidWorkspaceTextureActions.ReadWorkspace(workspace))
            {
                winners[(edit.Asset.Source, edit.Asset.PathId)] = edit;
            }
        }
        return AndroidWorkspaceTextureActions.ApplyEdits(winners.Values, apk, staging);
    }

    private static IReadOnlyList<WorkspaceTextureActions.Edit> ReadPackage(InstalledMod mod)
    {
        try
        {
            string? payload = ModStoreConnection.PayloadFolder(mod.Manifest.Id, mod.Manifest.Version, AndroidModRules.PayloadPrefix.TrimEnd('/'));
            ModStoreFile[] files = mod.Store.Files.Where(file => AndroidModRules.IsPayload(file.Path)).ToArray();
            if (payload is null || !MatchesManifest(mod, files))
                throw new FormatException("The installed Android payload does not match the manifest. Reinstall this mod.");

            string indexHash = files.Single(file => file.Path == AndroidModRules.IndexPath).Sha256;
            var pngHashes = files.Where(file => file.Path != AndroidModRules.IndexPath)
                .ToDictionary(file => file.Path[AndroidModRules.PayloadPrefix.Length..], file => file.Sha256, StringComparer.Ordinal);
            return AndroidWorkspaceTextureActions.ReadEdits(payload, indexHash, pngHashes);
        }
        catch (FormatException problem)
        {
            throw new FormatException($"{mod.Manifest.Name}: {problem.Message}", problem);
        }
    }

    private static bool MatchesManifest(InstalledMod mod, IReadOnlyList<ModStoreFile> stored)
    {
        ModFile[] listed = mod.Manifest.Files.Where(file => AndroidModRules.IsPayload(file.Path)).ToArray();
        var hashes = stored.Where(file => file.Sha256 is { Length: 64 } && file.Sha256.All(char.IsAsciiHexDigit))
            .ToLookup(file => file.Path, StringComparer.Ordinal);
        return listed.Length == stored.Count && listed.All(file => MatchesFile(file, hashes[file.Path]));
    }

    private static bool MatchesFile(ModFile file, IEnumerable<ModStoreFile> matching)
    {
        using var found = matching.GetEnumerator();
        if (!found.MoveNext()) return false;
        ModStoreFile payload = found.Current;
        return !found.MoveNext() && (file.Sha256 is null || HashRules.Same(file.Sha256, payload.Sha256));
    }

    // ===== 3. RUN: what executes when this file is used =====
    // AndroidExportActions calls Apply in the private signing stage.
}
