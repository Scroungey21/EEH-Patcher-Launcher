// FILE: launcher/Core/Shapes/AndroidFill.cs
// WHAT: What a source step of an Android import leaves in the import folder (BUILD_PROMPT 5.1.1): the pairing it decided, every file it copied or pulled with its measured size and hash, and the source build.json will name.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidPairing.cs, launcher/Core/Shapes/AndroidImportedFile.cs, launcher/Core/Shapes/AndroidSource.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Returned by launcher/Core/Actions/AndroidSourceActions.cs (apk, xapk, files, folder) and launcher/Core/Actions/AndroidPhoneActions.cs (adb) to
// launcher/Core/Actions/AndroidStoreActions.cs, which renames the files, decides the outcome and places the build. Never serialized.
public sealed record AndroidFill(AndroidPairing Pairing, IReadOnlyList<AndroidImportedFile> Files, AndroidSource Source)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
