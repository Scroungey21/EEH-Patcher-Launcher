// FILE: launcher/Core/Actions/AppearanceActions.cs
// WHAT: The Appearance action group: hands the app its art and Lithos bytes from the data folder, the Windows accessibility settings, and logs what the app observed.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ArtAssets.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/SystemAppearanceConnection.cs
// EDIT HERE: the art file names are the ...File constants in SETUP (they match what launcher/concept/extract_art.py writes).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class AppearanceActions
{
    public const string ArtKey = "art";
    public const string AppearanceKey = "appearance";
    private const string KeyArtFile = "key-art.jpg";
    private const string KeyArtBlurFile = "key-art-blur.jpg";
    private const string PlayButtonFile = "play-button.png";
    private const string CloseButtonFile = "close-button.png";
    private const string HeroWarriorFile = "hero-warrior.png";
    private const string LithosFile = "lithos.ttf";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Missing files are not an error: the result is ok and the missing entries are null, so the stage degrades (BUILD_PROMPT 4.4).
    public static ActionResult ReadArt()
    {
        string folder = DataFolderConnection.ArtFolder;
        var art = new ArtAssets(
            folder,
            DataFolderConnection.ReadArtFile(KeyArtFile),
            DataFolderConnection.ReadArtFile(KeyArtBlurFile),
            DataFolderConnection.ReadArtFile(PlayButtonFile),
            DataFolderConnection.ReadArtFile(CloseButtonFile),
            DataFolderConnection.ReadArtFile(HeroWarriorFile),
            DataFolderConnection.ReadArtFile(LithosFile));
        return ActionResult.Success(new Dictionary<string, object?> { [ArtKey] = art });
    }

    public static ActionResult ReadSystemAppearance()
    {
        return ActionResult.Success(new Dictionary<string, object?> { [AppearanceKey] = SystemAppearanceConnection.Read() });
    }

    // The app reports what it measured or decided about its own appearance (frame timing, font, contrast) into launcher.log.
    public static ActionResult RecordObservation(string text)
    {
        DataFolderConnection.AppendLogLine(text);
        return ActionResult.Success(new Dictionary<string, object?>());
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: actions run only when a screen calls them; this group has no eeh-core command, see launcher/DECISIONS.md)
}
