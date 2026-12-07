// FILE: launcher/Core/Shapes/SaveFingerprint.cs
// WHAT: What identifies one save (the live one, a backup or a SaveGuard folder): whether the registry key exists, how many values it has, the two canonical hashes of its registry export and the SHA-256 of eeh_local.db. Two saves are the same save when HadKey, RegistryValuesSha256 and DatabaseSha256 are equal.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The canonical lines of a reg.exe export (launcher/ARCHITECTURE.md, Phase 3 canonical comparison; the same as restoration/tools/saveload.py _reg_lines):
// decode UTF-16, drop the first line ("Windows Registry Editor Version 5.00"), drop blank lines, sort ordinally. RegistryLinesSha256 hashes them as they
// are (the key's bracket line included, so it differs between the real key and a scratch key); RegistryValuesSha256 hashes them with each bracket line's
// root key replaced by "*" ("[*]", "[*\Sub]"), so a save compares equal wherever its key lives. Each hash: lines joined with "\n", UTF-8, SHA-256, upper
// case hex. Both are null when HadKey is false. ValueCount counts value lines (not bracket lines; a value wrapped over several lines counts once).
// DatabaseSha256 is null when there is no eeh_local.db.
public sealed record SaveFingerprint(
    [property: JsonPropertyName("hadKey"), JsonPropertyOrder(1)] bool HadKey,
    [property: JsonPropertyName("valueCount"), JsonPropertyOrder(2)] int ValueCount,
    [property: JsonPropertyName("registryLinesSha256"), JsonPropertyOrder(3)] string? RegistryLinesSha256,
    [property: JsonPropertyName("registryValuesSha256"), JsonPropertyOrder(4)] string? RegistryValuesSha256,
    [property: JsonPropertyName("databaseSha256"), JsonPropertyOrder(5)] string? DatabaseSha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only; SaveRules decides when two fingerprints are the same save)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
