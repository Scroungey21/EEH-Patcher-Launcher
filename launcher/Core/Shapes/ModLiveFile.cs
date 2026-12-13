// FILE: launcher/Core/Shapes/ModLiveFile.cs
// WHAT: What a game path holds now, hashed for a reconcile: present or not, its SHA-256 and size, whether it could be read, and whether it is a link (reparse point).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// A file that cannot be read (in use by another program, after a short retry) is not damaged: the plan refuses with MOD_APPLY_FAILED "in use".
// A link is never written through: the path is blocked. Sha256 and Size are null when the file is absent or unreadable. Never serialized.
public sealed record ModLiveFile(bool Present, string? Sha256, long? Size, bool Readable = true, bool Link = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
