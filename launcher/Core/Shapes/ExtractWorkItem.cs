// FILE: launcher/Core/Shapes/ExtractWorkItem.cs
// WHAT: One object extract plans to write: the asset file it is in, its index entry, its kind, its name, and its file path relative to the output folder without the extension (forward slashes; audio, text and font extensions depend on the bytes).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/UnityObjectEntry.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record ExtractWorkItem(string Source, UnityObjectEntry Entry, AssetKind Kind, string Name, string RelativeStem)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
