// FILE: launcher/Core/Shapes/SaveLocation.cs
// WHAT: Where the live save is (BUILD_PROMPT 3 save protection): the registry key of Unity's PlayerPrefs and the LocalLow folder holding eeh_local.db, and whether each came from its override (EEH_SAVE_KEY, EEH_SAVE_FOLDER) instead of the real one.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Key is written as HKCU\Software\... (the form reg.exe takes). The real ones: HKCU\Software\Zadzen Games\Elements: Epic Heroes and
// %USERPROFILE%\AppData\LocalLow\Zadzen Games\Elements_ Epic Heroes. Tests, builders and reviewers point both overrides at scratch places
// (launcher/ARCHITECTURE.md, Phase 3 scratch save).
public sealed record SaveLocation(
    [property: JsonPropertyName("key"), JsonPropertyOrder(1)] string Key,
    [property: JsonPropertyName("persistentFolder"), JsonPropertyOrder(2)] string PersistentFolder,
    [property: JsonPropertyName("keyOverridden"), JsonPropertyOrder(3)] bool KeyOverridden,
    [property: JsonPropertyName("folderOverridden"), JsonPropertyOrder(4)] bool FolderOverridden)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
