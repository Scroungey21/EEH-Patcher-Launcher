// FILE: launcher/Tests/FakeGame/FakeGameControl.cs
// WHAT: What the fake test game does, read from fake_game.json next to its program (a scratch fake install's epic.exe): show the "Configuration" dialog or not, the exit code on a window close, a normal quit or a crash after some seconds, ignore a close (a hang like ISS-015), the backstop lifetime, and an optional scratch save to touch. A missing file means every default.
// ROLE: Tests
// TALKS TO: nothing
// EDIT HERE: every field is optional; the JSON names are the property names below.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Tests.FakeGame;

// Dialog: show "EEH Fake Game Configuration" with a "&Play!" button first (the Unity 4.6 dialog of ISS-009); false goes straight to the game window.
// ExitCode: the exit code when the game window is closed (WM_CLOSE, the in-game quit equivalent). ExitAfterSeconds: the game quits by itself (normally,
// with ExitCode) that many seconds after its window opened. CrashAfterSeconds: the process ends at once with CrashExitCode (no window close).
// IgnoreClose: WM_CLOSE is ignored (only a kill ends it). MaximumSeconds: the backstop; the process ends with exit code 99 after this many seconds
// whatever happens, so a forgotten fake never lingers. TouchSaveKey and TouchSaveFolder: when the game window opens, the value FakeGameSession is written
// into that key (refused unless it lies under HKCU\Software\EEHRestorationTest\) and a line is appended to eeh_local.db in that folder, like the real game
// writing its save while it runs.
public sealed record FakeGameControl(
    [property: JsonPropertyName("dialog")] bool Dialog = true,
    [property: JsonPropertyName("exitCode")] int ExitCode = 0,
    [property: JsonPropertyName("exitAfterSeconds")] double? ExitAfterSeconds = null,
    [property: JsonPropertyName("crashAfterSeconds")] double? CrashAfterSeconds = null,
    [property: JsonPropertyName("crashExitCode")] int CrashExitCode = 3,
    [property: JsonPropertyName("ignoreClose")] bool IgnoreClose = false,
    [property: JsonPropertyName("maximumSeconds")] double MaximumSeconds = 300,
    [property: JsonPropertyName("touchSaveKey")] string? TouchSaveKey = null,
    [property: JsonPropertyName("touchSaveFolder")] string? TouchSaveFolder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: read by launcher/Tests/FakeGame/FakeGameProgram.cs)
}
