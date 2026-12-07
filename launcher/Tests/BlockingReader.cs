// FILE: launcher/Tests/BlockingReader.cs
// WHAT: A standard input for CLI tests that blocks like a pipe until the test sends a line (play's force-quit, android-import's cancel). Shared by the Cli tests since the Phase 9a fix stage (it was copied into two files).
// ROLE: Tests
// TALKS TO: nothing

using System.Collections.Concurrent;

namespace EEH.Tests;

public sealed class BlockingReader : TextReader
{
    private readonly BlockingCollection<string> lines = [];

    public void Send(string line) => lines.Add(line);

    public override string? ReadLine() => lines.Take();
}
