// FILE: launcher/Core/Shapes/LauncherSwapJournal.cs
// WHAT: updates\swap.json, written before a launcher swap touches the launcher's folder and deleted after it (2026-12-13): the folder, the incoming release folder, the set-aside folder, both versions, every file set aside with the bytes it held, and every path written. A journal left behind means the swap was interrupted; the next update-apply (and the app's status) rolls it back from it.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/LauncherFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Kind is "update" or "back". Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LauncherSwapJournal(
    [property: JsonPropertyName("install"), JsonPropertyOrder(1)] string LauncherFolder,
    [property: JsonPropertyName("source"), JsonPropertyOrder(2)] string Source,
    [property: JsonPropertyName("aside"), JsonPropertyOrder(3)] string Aside,
    [property: JsonPropertyName("from"), JsonPropertyOrder(4)] string From,
    [property: JsonPropertyName("to"), JsonPropertyOrder(5)] string To,
    [property: JsonPropertyName("kind"), JsonPropertyOrder(6)] string Kind,
    [property: JsonPropertyName("setAside"), JsonPropertyOrder(7)] IReadOnlyList<LauncherFile> SetAside,
    [property: JsonPropertyName("written"), JsonPropertyOrder(8)] IReadOnlyList<string> Written,
    [property: JsonPropertyName("startedUtc"), JsonPropertyOrder(9)] DateTimeOffset StartedUtc)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
