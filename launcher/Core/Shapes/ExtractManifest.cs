// FILE: launcher/Core/Shapes/ExtractManifest.cs
// WHAT: The manifest extract writes into the output folder as eeh-extract.json: its format version (1), the engine that wrote it, the game folder, the Unity version of the asset files, when it was written (UTC) and one row per file the launcher wrote there.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ExtractedItem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Rows of files a later run did not touch are kept from the earlier manifest, so it always describes every file the launcher wrote in the folder.
public sealed record ExtractManifest(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("engine")] string Engine,
    [property: JsonPropertyName("gameFolder")] string GameFolder,
    [property: JsonPropertyName("unity")] string Unity,
    [property: JsonPropertyName("written")] string Written,
    [property: JsonPropertyName("items")] IReadOnlyList<ExtractedItem> Items,
    [property: JsonPropertyName("platform"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Platform = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
