// FILE: launcher/Core/Shapes/ArchiveEntry.cs
// WHAT: One entry of a ZIP archive (an XAPK or an APK) as its central directory declares it (BUILD_PROMPT 5.1 source 2): the full entry name, the uncompressed length and the compressed length.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Listed by launcher/Core/Connections/AndroidArchiveConnection.cs and judged by launcher/Core/Rules/AndroidArchiveRules.cs before anything is extracted
// (names, duplicates, sizes and the compression ratio). Name is the entry name exactly as stored (slashes, case and any unsafe part kept). Never serialized.
public sealed record ArchiveEntry(string Name, long Length, long CompressedLength)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
