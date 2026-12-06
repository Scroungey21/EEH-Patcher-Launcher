// FILE: launcher/Cli/Program.cs
// WHAT: The eeh-core console entrance: parses "<command> [--json-args <json>]", calls the action and prints one JSON result line (BUILD_PROMPT 7.1).
// ROLE: Cli
// TALKS TO: launcher/Core/Actions/HealthActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs
// EDIT HERE: the Commands table in SETUP; each new action is one more line. Exit code is 0 for ok and 1 otherwise.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Cli;

public static class Program
{
    private const string VersionFlag = "--version";
    private const string VersionCommand = "version";
    private const string JsonArgumentsFlag = "--json-args";
    private const string UsageText = "usage: eeh-core COMMAND [--json-args JSON]";

    // One line per command, each a thin call into an action. Actions that take --json-args will receive the parsed JSON here.
    private static readonly Dictionary<string, Func<ActionResult>> Commands = new()
    {
        [VersionCommand] = HealthActions.GetVersion,
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Runs one command line and writes exactly one JSON line to the output; returns the exit code.
    public static int Run(string[] arguments, TextWriter output)
    {
        ActionResult result = Execute(arguments);
        output.Write(JsonSerializer.Serialize(result) + "\n");
        return result.Ok ? 0 : 1;
    }

    private static ActionResult Execute(string[] arguments)
    {
        if (arguments.Length == 0)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, UsageText);
        }

        string command = arguments[0] == VersionFlag ? VersionCommand : arguments[0];
        if (!Commands.TryGetValue(command, out Func<ActionResult>? action))
        {
            return ActionResult.Failure(ErrorCode.UnknownCommand, $"Unknown command: {command}");
        }

        ActionResult? problem = CheckExtraArguments(arguments.Skip(1).ToArray());
        if (problem is not null)
        {
            return problem;
        }

        try
        {
            return action();
        }
        catch (Exception exception)
        {
            return ActionResult.Failure(ErrorCode.Internal, exception.Message);
        }
    }

    // Everything after the command must be nothing, or "--json-args" followed by valid JSON. Returns a failure or null.
    private static ActionResult? CheckExtraArguments(string[] extra)
    {
        if (extra.Length == 0)
        {
            return null;
        }

        if (extra.Length != 2 || extra[0] != JsonArgumentsFlag)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, UsageText);
        }

        try
        {
            using JsonDocument parsed = JsonDocument.Parse(extra[1]);
            return null;
        }
        catch (JsonException exception)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, $"The --json-args value is not valid JSON: {exception.Message}");
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    public static int Main(string[] arguments)
    {
        return Run(arguments, Console.Out);
    }
}
