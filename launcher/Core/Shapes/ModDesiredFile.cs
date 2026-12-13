// FILE: launcher/Core/Shapes/ModDesiredFile.cs
// WHAT: One game path the active profile's enabled mods want, after "later wins": the winning mod and version, its op (replace or add), and the SHA-256 and size of its store bytes.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/DeployedOwner.cs, launcher/Core/Shapes/ModFileOperation.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Built by launcher/Core/Rules/ModPlanRules.cs DesiredOf; Path is in the slot's spelling. This list is the staging overlay of BUILD_PROMPT 5.4,
// kept in memory (path to the winning store file), never copied to disk. Never serialized.
public sealed record ModDesiredFile(string Path, DeployedOwner Owner, ModFileOperation Operation, string Sha256, long Size)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
