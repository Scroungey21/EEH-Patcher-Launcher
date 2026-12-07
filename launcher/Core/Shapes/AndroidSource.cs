// FILE: launcher/Core/Shapes/AndroidSource.cs
// WHAT: Where an imported Android build came from, as build.json keeps it (BUILD_PROMPT 5.1): the source kind and a short description without folders or device serials.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidSourceKind.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Description holds file names only, never their folders (a folder can carry the user's name): "Elements_+Epic+Heroes_1.6.7_APKPure.xapk",
// "com.gamevil.elements.apk, main.914.com.gamevil.elements.obb", the folder's own last name, or "phone SM-G973F" (the adb model, never the serial).
// Not part of the comparison key: the same build imported from another source is "unchanged" and keeps its first source.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidSource(
    [property: JsonPropertyName("kind"), JsonPropertyOrder(1)] AndroidSourceKind Kind,
    [property: JsonPropertyName("description"), JsonPropertyOrder(2)] string Description)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
