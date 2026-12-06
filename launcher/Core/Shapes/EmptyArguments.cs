// FILE: launcher/Core/Shapes/EmptyArguments.cs
// WHAT: The --json-args of a command that takes none (version): only the empty object {} is accepted.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Any property is refused (INVALID_ARGUMENT), like an unknown property of the other arguments records.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmptyArguments
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
