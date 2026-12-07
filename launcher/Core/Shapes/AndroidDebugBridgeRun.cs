// FILE: launcher/Core/Shapes/AndroidDebugBridgeRun.cs
// WHAT: How one run of adb.exe ended (BUILD_PROMPT 5.1 source 5): its exit code, what it printed on standard output and standard error, and whether it timed out, was cancelled or could not start.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Returned by launcher/Core/Connections/AndroidDebugBridgeConnection.cs. ExitCode is -1 when the client did not end by itself (timed out, cancelled, or
// not started). Output and Error hold what the readers had when the wait ended. Never serialized.
public sealed record AndroidDebugBridgeRun(int ExitCode, string Output, string Error, bool TimedOut = false, bool Cancelled = false, bool Started = true)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
