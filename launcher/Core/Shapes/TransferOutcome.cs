// FILE: launcher/Core/Shapes/TransferOutcome.cs
// WHAT: How one streamed, hashed file transfer into the Android import folder ended (BUILD_PROMPT 5.1.1): done with its size and SHA-256, cancelled, stopped by a full disk, or failed with a reason.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Returned by the copies of launcher/Core/Connections/AndroidFolderConnection.cs and launcher/Core/Connections/AndroidArchiveConnection.cs. Sha256 is
// upper-case hex computed while the bytes were written (null unless Ok). On anything but Ok the partial file was deleted. Problem is a plain reason
// ("the file ended after 100 of 200 bytes", "the entry's CRC does not match its data"). Named Transfer, not Copy, because "copy" is a banned word in
// file names (launcher/architecture-rules.json). Never serialized.
public sealed record TransferOutcome(bool Ok, long Size, string? Sha256, bool Cancelled = false, bool DiskFull = false, string? Problem = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
