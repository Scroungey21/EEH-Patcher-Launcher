// FILE: launcher/Cli/StandardInputListener.cs
// WHAT: A long command's stop request in the console (BUILD_PROMPT 5.1, 6.7, 7.1): one background thread reads the command's standard input line by line; a line that is exactly the request word ("force-quit" for play's Force quit, "cancel" for android-import's Stop; spaces around it and a leading UTF-8 byte order mark ignored) cancels the token the action waits with. End of input cancels nothing. The client asks its user before it writes the Force quit line.
// ROLE: Cli
// TALKS TO: nothing
// EDIT HERE: the request words are the constants in SETUP. Renamed from ForceQuitListener in the Phase 9a fix stage, when android-import's "cancel" made it more than play's listener.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Cli;

public sealed class StandardInputListener(TextReader input, string requestLine)
{
    public const string ForceQuitLine = "force-quit";
    public const string CancelLine = "cancel";
    private const char ByteOrderMark = '\uFEFF';
    private readonly CancellationTokenSource requested = new();

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Starts the one reading thread (a background thread: it never keeps eeh-core alive) and returns the token it cancels.
    public CancellationToken Start()
    {
        var reader = new Thread(Listen) { IsBackground = true, Name = "eeh-core standard input listener" };
        reader.Start();
        return requested.Token;
    }

    private void Listen()
    {
        try
        {
            for (string? line = input.ReadLine(); line is not null; line = input.ReadLine())
            {
                // A client may start its input with a UTF-8 byte order mark (Windows PowerShell 5.1 does), which Trim keeps.
                if (string.Equals(line.TrimStart(ByteOrderMark).Trim(), requestLine, StringComparison.Ordinal))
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
    // (none: launcher/Cli/Program.cs starts one for each play and android-import command)
}
