// FILE: launcher/Core/Shapes/ActionError.cs
// WHAT: The error half of a failed result: an ErrorCode plus one plain sentence for the person (BUILD_PROMPT 7.1).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ErrorCode.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record ActionError(
    [property: JsonPropertyName("code"), JsonPropertyOrder(1)] ErrorCode Code,
    [property: JsonPropertyName("message"), JsonPropertyOrder(2)] string Message)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record has no functions of its own)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
