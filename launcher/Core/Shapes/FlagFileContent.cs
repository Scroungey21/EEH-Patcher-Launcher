// FILE: launcher/Core/Shapes/FlagFileContent.cs
// WHAT: What flag-file prints (Phase 5): the exact <game>\eeh_flags.json text Play would write for a profile or a preset, its flags in catalogue order and the SHA-256 of its UTF-8 bytes, so the harness writes the same bytes as Play.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Source is "profile:<id>" or "preset:<name>". Flags is every catalogue key with its value (the file never leaves one out). Content is the file's text;
// its bytes are UTF-8 without a byte-order mark, LF line ends, ending in one LF. Sha256 is the upper-case hex SHA-256 of those bytes.
public sealed record FlagFileContent(
    [property: JsonPropertyName("source"), JsonPropertyOrder(1)] string Source,
    [property: JsonPropertyName("flags"), JsonPropertyOrder(2)] IReadOnlyDictionary<string, bool> Flags,
    [property: JsonPropertyName("content"), JsonPropertyOrder(3)] string Content,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(4)] string Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
