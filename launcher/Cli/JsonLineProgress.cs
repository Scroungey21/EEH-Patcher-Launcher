// FILE: launcher/Cli/JsonLineProgress.cs
// WHAT: Writes each progress report of a running action as one {"type":"progress",...} JSON line at once, and (Phase 4) each session report of play as one {"type":"session",...} line, on the reporting thread under one lock, so every line is whole and comes before the result line (BUILD_PROMPT 7.1). It also carries the command's input reader, which only play reads (the Force quit line).
// ROLE: Cli
// TALKS TO: launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SessionLine.cs
// EDIT HERE: nothing to tune; Progress<T> is not used because it posts reports to the thread pool, where they could arrive after the result.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Cli;

public sealed class JsonLineProgress : IProgress<ProgressLine>, IProgress<SessionLine>
{
    private readonly TextWriter output;
    private readonly Lock writing = new();

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public JsonLineProgress(TextWriter output, TextReader? input = null)
    {
        this.output = output;
        Input = input;
    }

    // The command's standard input (null in tests that give none); read only by the StandardInputListener of play and android-import.
    public TextReader? Input { get; }

    // The lock keeps lines whole if an action ever reports from more than one thread.
    public void Report(ProgressLine value)
    {
        Write(JsonSerializer.Serialize(value));
    }

    public void Report(SessionLine value)
    {
        Write(JsonSerializer.Serialize(value));
    }

    private void Write(string line)
    {
        lock (writing)
        {
            output.Write(line + "\n");
            output.Flush();
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/Cli/Program.cs creates one per command line)
}
