// FILE: launcher/Core/Shapes/ReshadePreview.cs
// WHAT: What the launcher shows before any ReShade download (2026-12-13; reshade-install, reshade-update and reshade-adopt with confirm false): the operation, where the version is read and the two files come from, the most it will download of each, and the two notices (not affiliated with ReShade; ReShade publishes no checksums, so the launcher records the SHA-256 of what it downloaded). Nothing is contacted to make it.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Operation is "install", "update" or "adopt". The limits are the refusal sizes, not measured sizes (the real files are smaller).
public sealed record ReshadePreview(
    [property: JsonPropertyName("operation"), JsonPropertyOrder(1)] string Operation,
    [property: JsonPropertyName("versionSource"), JsonPropertyOrder(2)] string VersionSource,
    [property: JsonPropertyName("setupSource"), JsonPropertyOrder(3)] string SetupSource,
    [property: JsonPropertyName("shadersSource"), JsonPropertyOrder(4)] string ShadersSource,
    [property: JsonPropertyName("setupLimitBytes"), JsonPropertyOrder(5)] long SetupLimitBytes,
    [property: JsonPropertyName("shadersLimitBytes"), JsonPropertyOrder(6)] long ShadersLimitBytes,
    [property: JsonPropertyName("affiliation"), JsonPropertyOrder(7)] string Affiliation,
    [property: JsonPropertyName("checksums"), JsonPropertyOrder(8)] string Checksums)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
