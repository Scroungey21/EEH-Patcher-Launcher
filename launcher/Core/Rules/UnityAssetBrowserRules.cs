// FILE: launcher/Core/Rules/UnityAssetBrowserRules.cs
// WHAT: Render a local workspace's asset inventory as safely encoded HTML data, preserving exact object IDs.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ExtractManifest.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class UnityAssetBrowserRules
{
    private const string DataMarker = "__EEH_ASSET_DATA__";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The default JSON encoder escapes HTML tags and script terminators, while string IDs retain every digit.
    public static string? Render(string template, ExtractManifest index)
    {
        if (!template.Contains(DataMarker, StringComparison.Ordinal)) return null;
        string data = JsonSerializer.Serialize(new
        {
            platform = index.Platform ?? "windows",
            unity = index.Unity,
            items = index.Items.Select(item => new
            {
                name = item.Name, kind = item.Kind, path = item.RelativePath, source = item.Source,
                pathId = item.PathId.ToString(CultureInfo.InvariantCulture), format = item.Format,
                width = item.Width, height = item.Height, vertices = item.Vertices, size = item.Size, sha256 = item.Sha256,
            }),
        });
        return template.Replace(DataMarker, data, StringComparison.Ordinal);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // The Unity workspace connection supplies the embedded template and relocated index.
}
