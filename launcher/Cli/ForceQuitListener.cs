// FILE: launcher/Cli/ForceQuitListener.cs
// WHAT: Play's Force quit request in the console (BUILD_PROMPT 5.1, 6.7): one background thread reads the command's standard input line by line; a line that is exactly "force-quit" (spaces around it ignored) cancels the token play waits with, so the session ends the game it started. End of input cancels nothing. The client asks its user before it writes that line.
// ROLE: Cli
// TALKS TO: nothing
// EDIT HERE: the request line is the constant in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Cli;

public sealed class ForceQuitListener(TextReader input)
{
    public const string RequestLine = "force-quit";
    private readonly CancellationTokenSource requested = new();

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Starts the one reading thread (a background thread: it never keeps eeh-core alive) and returns the token it cancels.
    public CancellationToken Start()
    {
        var reader = new Thread(Listen) { IsBackground = true, Name = "eeh-core force-quit listener" };
        reader.Start();
        return requested.Token;
    }

    private void Listen()
    {
        try
        {
            for (string? line = input.ReadLine(); line is not null; line = input.ReadLine())
            {
                if (string.Equals(line.Trim(), RequestLine, StringComparison.Ordinal))
                {
                    requested.Cancel();
                    return;
                }
            }
        }
        catch (Exception problem) when (problem is IOException or ObjectDisposedException)
        {
            // The input closed under the reader: the same as its end, nothing is cancelled.
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/Cli/Program.cs starts one for each play command)
}
