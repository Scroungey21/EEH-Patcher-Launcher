// FILE: launcher/Core/Shapes/ArtAssets.cs
// WHAT: The game art and the Lithos font as raw bytes read from the data folder; each one is null when its file is missing.
// ROLE: Shapes
// TALKS TO: nothing
// EDIT HERE: a new art file is one more property here plus one line in launcher/Core/Actions/AppearanceActions.cs ReadArt.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record ArtAssets(
    string Folder,
    byte[]? KeyArt,
    byte[]? KeyArtBlur,
    byte[]? PlayButton,
    byte[]? CloseButton,
    byte[]? HeroWarrior,
    byte[]? HeroKnight,
    byte[]? HeroRanger,
    byte[]? Lithos)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // No art at all: the stage falls back to gradients, vector buttons and the system font (BUILD_PROMPT 4.4).
    public static ArtAssets None(string folder)
    {
        return new ArtAssets(folder, null, null, null, null, null, null, null, null);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: a record only)
}
