// FILE: launcher/Core/Shapes/ModProblem.cs
// WHAT: One reason a mod, a mod list or a reconcile is refused: the error code it is answered with and a plain sentence that names the file, key, path or mod.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ErrorCode.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// mod-validate lists every problem (ok:true, valid:false); install, mod-set, mod-apply and Play answer with the first one's code and message.
// Two problems with the same code and message are the same problem (a mod-set refuses only problems the stored list did not already have).
public sealed record ModProblem(
    [property: JsonPropertyName("code"), JsonPropertyOrder(1)] ErrorCode Code,
    [property: JsonPropertyName("message"), JsonPropertyOrder(2)] string Message)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
