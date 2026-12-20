// FILE: launcher/Core/Rules/UnityWorkspaceAuditRules.cs
// WHAT: Validate Unity workspace index identities and classify comparisons against its recorded hashes and GUIDs.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/ExtractNameRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/ExtractedItem.cs, launcher/Core/Shapes/UnityWorkspaceFileState.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class UnityWorkspaceAuditRules
{
    private const string ExtractedPrefix = "Assets/Extracted/";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string? IndexProblem(ExtractManifest index)
    {
        if (index.Platform is not (null or "windows" or "android") || index.Items.Count == 0 || !string.IsNullOrEmpty(index.GameFolder))
            return "Choose an exported Windows or Android Unity workspace with its asset index.";

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var identities = new HashSet<(string Source, long PathId)>();
        foreach (ExtractedItem item in index.Items)
        {
            if (!ValidItem(item) || !paths.Add(item.RelativePath) || !identities.Add((item.Source.ToLowerInvariant(), item.PathId)))
                return "The workspace index has an invalid path, hash, or duplicate asset identity.";
        }
        return null;
    }

    private static bool ValidItem(ExtractedItem item) => item is not null && Enum.IsDefined(item.Kind) && !string.IsNullOrWhiteSpace(item.Source) &&
        IsHex(item.Sha256, 64) && item.Size > 0 && item.RelativePath is string path &&
        path.StartsWith(ExtractedPrefix + ExtractNameRules.KindFolder(item.Kind) + "/", StringComparison.Ordinal) &&
        path.Split('/').All(part => part == ExtractNameRules.SafeName(part, int.MaxValue));

    public static bool IsHex(string? value, int length) => value is not null && value.Length == length && value.All(char.IsAsciiHexDigit);

    public static UnityWorkspaceFileState Compare(string? observed, string expected) => observed switch
    {
        null => UnityWorkspaceFileState.Missing,
        _ when !IsHex(observed, expected.Length) => UnityWorkspaceFileState.Unavailable,
        _ when HashRules.Same(observed, expected) => UnityWorkspaceFileState.Unchanged,
        _ => UnityWorkspaceFileState.Modified,
    };

    // ===== 3. RUN: what executes when this file is used =====
    // Called by the inspection action before and during reading the workspace.
}
