// FILE: launcher/Core/Shapes/XapkSplit.cs
// WHAT: One entry of an XAPK manifest.json's "split_apks" list (xapk_version 2 archives): the archive entry of an APK and its split id ("base" or "config.arm64_v8a").
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// The reference XAPK (xapk_version 1) has no split_apks. When present, every listed file must be a root-level .apk of the archive; the role of each
// APK is still decided by its own binary manifest (a "split" attribute or none), not by this id. Never serialized.
public sealed record XapkSplit(string File, string Id)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
