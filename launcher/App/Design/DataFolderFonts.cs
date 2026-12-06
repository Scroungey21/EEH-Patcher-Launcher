// FILE: launcher/App/Design/DataFolderFonts.cs
// WHAT: A font collection over the data folder's Lithos (BUILD_PROMPT 4.4 [DEFAULT]): adds the font bytes as a glyph typeface and registers the collection with Avalonia's FontManager.
// ROLE: Design
// TALKS TO: nothing
// EDIT HERE: the collection key and the fallback families are in SETUP. The bytes come from launcher/Core/Actions/AppearanceActions.cs; this file reads no files.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace EEH.Launcher.Design;

public sealed class DataFolderFonts : FontCollectionBase
{
    private const string FallbackFamilies = "Segoe UI Variable Display, Segoe UI";
    private static readonly Uri CollectionKey = new("fonts:DataFolder", UriKind.Absolute);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public override Uri Key => CollectionKey;

    // Returns the display font family list with Lithos first, or null when there is no usable font (the system font stays). The report says what happened, for launcher.log.
    public static string? Register(byte[]? fontBytes, out string report)
    {
        if (fontBytes is null)
        {
            report = "DataFolderFonts.Register: no lithos.ttf in the data folder, display text uses the system font";
            return null;
        }
        var collection = new DataFolderFonts();
        // The stream stays open: the glyph typeface may read from it for as long as the font is in use.
        var stream = new MemoryStream(fontBytes, writable: false);
        if (!collection.TryAddGlyphTypeface(stream, out GlyphTypeface? typeface) || typeface is null)
        {
            report = $"DataFolderFonts.Register: Avalonia could not read lithos.ttf ({fontBytes.Length} bytes), display text uses the system font";
            return null;
        }
        FontManager.Current.AddFontCollection(collection);
        string family = $"{CollectionKey}#{typeface.FamilyName}, {FallbackFamilies}";
        report = $"DataFolderFonts.Register: Lithos registered as family '{typeface.FamilyName}' in collection {CollectionKey}; display font is '{family}'";
        return family;
    }

    // True when the family list starts from this collection, that is when Lithos is in use (the stage tightens the title's line height only then).
    public static bool IsInUse(FontFamily family) =>
        family.Key?.ToString().Contains(CollectionKey.ToString(), StringComparison.OrdinalIgnoreCase) == true;

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage calls Register once at start)
}
