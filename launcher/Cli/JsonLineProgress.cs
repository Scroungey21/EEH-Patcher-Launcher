// FILE: launcher/Cli/JsonLineProgress.cs
// WHAT: Writes each progress report of a running action as one {"type":"progress",...} JSON line at once, on the reporting thread, so every progress line comes before the result line (BUILD_PROMPT 7.1).
// ROLE: Cli
// TALKS TO: launcher/Core/Shapes/ProgressLine.cs
// EDIT HERE: nothing to tune; Progress<T> is not used because it posts reports to the thread pool, where they could arrive after the result.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Cli;

public sealed class JsonLineProgress : IProgress<ProgressLine>
{
    private readonly TextWriter output;
    private readonly Lock writing = new();

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public JsonLineProgress(TextWriter output)
    {
        this.output = output;
    }

    // The lock keeps lines whole if an action ever reports from more than one thread.
    public void Report(ProgressLine value)
    {
        lock (writing)
        {
            output.Write(JsonSerializer.Serialize(value) + "\n");
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/Cli/Program.cs creates one per command line)
}
