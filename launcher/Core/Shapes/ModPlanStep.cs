// FILE: launcher/Core/Shapes/ModPlanStep.cs
// WHAT: One path of the reconcile plan: the action, the record entry before it, the bytes it writes (owner, hash, size, source), the bytes the path holds now and where they can be found again, whether the original is captured first, whether the live bytes are set aside first, and why a path is damaged or blocked.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModPlanAction.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedOwner.cs, launcher/Core/Shapes/ModByteSource.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Entry is the deployed.json entry before the step (null when no mod owned the path). Owner, Sha256, Size and Source are what the path holds after
// the step (Sha256 null: absent; Owner is the store version for Source store). Previous* is what it holds now, and PreviousSource where those bytes
// are kept, so a rollback needs no other input. CaptureOriginal: the live bytes are stored as the original before the first write. Displace names the
// reason the live bytes go to backups/mods/displaced first ("redeploy-over-kept", "restore-over-kept", "rollback"), null when they do not.
public sealed record ModPlanStep(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("action"), JsonPropertyOrder(2)] ModPlanAction Action,
    [property: JsonPropertyName("entry"), JsonPropertyOrder(3)] DeployedFile? Entry,
    [property: JsonPropertyName("owner"), JsonPropertyOrder(4)] DeployedOwner? Owner,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(5)] string? Sha256,
    [property: JsonPropertyName("size"), JsonPropertyOrder(6)] long? Size,
    [property: JsonPropertyName("source"), JsonPropertyOrder(7)] ModByteSource Source,
    [property: JsonPropertyName("previousSha256"), JsonPropertyOrder(8)] string? PreviousSha256,
    [property: JsonPropertyName("previousSize"), JsonPropertyOrder(9)] long? PreviousSize,
    [property: JsonPropertyName("previousSource"), JsonPropertyOrder(10)] ModByteSource PreviousSource,
    [property: JsonPropertyName("previousOwner"), JsonPropertyOrder(11)] DeployedOwner? PreviousOwner,
    [property: JsonPropertyName("captureOriginal"), JsonPropertyOrder(12)] bool CaptureOriginal,
    [property: JsonPropertyName("displace"), JsonPropertyOrder(13)] string? Displace,
    [property: JsonPropertyName("reason"), JsonPropertyOrder(14)] string? Reason)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
