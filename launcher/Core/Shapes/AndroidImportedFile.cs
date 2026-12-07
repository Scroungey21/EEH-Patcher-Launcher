// FILE: launcher/Core/Shapes/AndroidImportedFile.cs
// WHAT: One file of an Android build after it was copied or pulled into the import folder (BUILD_PROMPT 5.1.1): where the copy is now and the build.json row it becomes.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidBuildFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// LocalPath is the copy in android\.importing-<stamp>-<id>\ under its temporary name; BuildFile carries the role, the stored name it is renamed to, and the
// size and SHA-256 measured while copying (named BuildFile, not File, because the checker forbids File. in Actions). Never serialized.
public sealed record AndroidImportedFile(string LocalPath, AndroidBuildFile BuildFile)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
