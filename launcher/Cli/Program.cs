// FILE: launcher/Cli/Program.cs
// WHAT: The eeh-core console entrance: parses "<command> [--json-args <json object>]", calls the action, streams its progress lines and prints one JSON result line last (BUILD_PROMPT 7.1).
// ROLE: Cli
// TALKS TO: launcher/Cli/JsonLineProgress.cs, launcher/Core/Actions/HealthActions.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/BackupActions.cs, launcher/Core/Actions/ToolsActions.cs, launcher/Core/Shapes/InstallArguments.cs, launcher/Core/Shapes/ExtractArtArguments.cs, launcher/Core/Shapes/VerifyArguments.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/RollbackArguments.cs, launcher/Core/Shapes/EmptyArguments.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveRestoreArguments.cs, launcher/Core/Shapes/SaveResetArguments.cs, launcher/Core/Shapes/RecoverArguments.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/DeletedProfileArguments.cs
// EDIT HERE: the Commands table in SETUP; each new action is one more line, wrapped in WithArguments<T> (T is its Shapes arguments record, EmptyArguments for none; an unknown property is refused by the record). Exit code is 0 for ok and 1 otherwise.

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
    private const string UsageText = "usage: eeh-core COMMAND [--json-args JSON-OBJECT]";
    private static readonly JsonElement NoArguments = JsonDocument.Parse("{}").RootElement.Clone();

    // One line per command, each a thin call into an action: it gets the parsed --json-args object ({} when absent) and the progress writer.
    // A command with arguments is written as: ["detect"] = WithArguments<InstallArguments>((arguments, progress) => InstallActions.Detect(arguments.Path)),
    private static readonly Dictionary<string, Func<JsonElement, IProgress<ProgressLine>, ActionResult>> Commands = new()
    {
        [VersionCommand] = WithArguments<EmptyArguments>((arguments, progress) => HealthActions.GetVersion()),
        ["detect"] = WithArguments<InstallArguments>((arguments, progress) => InstallActions.Detect(arguments.Path)),
        ["check-files"] = WithArguments<InstallArguments>((arguments, progress) => InstallActions.CheckFiles(arguments.Path, progress)),
        ["patch-state"] = WithArguments<InstallArguments>((arguments, progress) => PatchActions.GetPatchState(arguments.Path)),
        ["extract-art"] = WithArguments<ExtractArtArguments>((arguments, progress) => ToolsActions.ExtractArt(arguments, progress)),
        ["verify"] = WithArguments<VerifyArguments>((arguments, progress) => PatchActions.Verify(arguments, progress)),
        ["repair"] = WithArguments<RepairArguments>((arguments, progress) => PatchActions.Repair(arguments, progress)),
        ["remove-patch"] = WithArguments<InstallArguments>((arguments, progress) => PatchActions.RemovePatch(arguments.Path, progress)),
        ["rollback"] = WithArguments<RollbackArguments>((arguments, progress) => BackupActions.Rollback(arguments, progress)),
        ["list-backups"] = WithArguments<InstallArguments>((arguments, progress) => BackupActions.ListBackups(arguments.Path)),
        ["save-state"] = WithArguments<EmptyArguments>((arguments, progress) => SavesActions.GetState()),
        ["save-list"] = WithArguments<SaveListArguments>((arguments, progress) => SavesActions.ListBackups(arguments)),
        ["save-backup"] = WithArguments<SaveBackupArguments>((arguments, progress) => SavesActions.BackUp(arguments, progress)),
        ["save-restore"] = WithArguments<SaveRestoreArguments>((arguments, progress) => SavesActions.Restore(arguments, progress)),
        ["save-reset"] = WithArguments<SaveResetArguments>((arguments, progress) => SavesActions.Reset(arguments, progress)),
        ["save-integrity"] = WithArguments<InstallArguments>((arguments, progress) => SavesActions.ReadIntegrity(arguments.Path)),
        ["recover"] = WithArguments<RecoverArguments>((arguments, progress) => SavesActions.Recover(arguments, progress)),
        ["profile-list"] = WithArguments<EmptyArguments>((arguments, progress) => ProfilesActions.List()),
        ["profile-create"] = WithArguments<ProfileNameArguments>((arguments, progress) => ProfilesActions.Create(arguments, progress)),
        ["profile-rename"] = WithArguments<ProfileNameArguments>((arguments, progress) => ProfilesActions.Rename(arguments, progress)),
        ["profile-duplicate"] = WithArguments<ProfileNameArguments>((arguments, progress) => ProfilesActions.Duplicate(arguments, progress)),
        ["profile-switch"] = WithArguments<ProfileArguments>((arguments, progress) => ProfilesActions.Switch(arguments, progress)),
        ["profile-delete"] = WithArguments<ProfileArguments>((arguments, progress) => ProfilesActions.Delete(arguments, progress)),
        ["profile-restore"] = WithArguments<DeletedProfileArguments>((arguments, progress) => ProfilesActions.RestoreDeleted(arguments, progress)),
        ["profile-purge"] = WithArguments<DeletedProfileArguments>((arguments, progress) => ProfilesActions.Purge(arguments, progress)),
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Runs one command line: progress lines as the action reports them, then exactly one result line; returns the exit code.
    public static int Run(string[] arguments, TextWriter output)
    {
        ActionResult result = Execute(arguments, new JsonLineProgress(output));
        output.Write(JsonSerializer.Serialize(result) + "\n");
        return result.Ok ? 0 : 1;
    }

    private static ActionResult Execute(string[] arguments, IProgress<ProgressLine> progress)
    {
        if (arguments.Length == 0)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, UsageText);
        }

        string command = arguments[0] == VersionFlag ? VersionCommand : arguments[0];
        if (!Commands.TryGetValue(command, out var action))
        {
            return ActionResult.Failure(ErrorCode.UnknownCommand, $"Unknown command: {command}");
        }

        var parsed = ParseExtraArguments(arguments.Skip(1).ToArray());
        if (parsed.Problem is not null)
        {
            return parsed.Problem;
        }

        try
        {
            return action(parsed.Arguments, progress);
        }
        catch (Exception exception)
        {
            return ActionResult.Failure(ErrorCode.Internal, exception.Message);
        }
    }

    // Everything after the command must be nothing, or "--json-args" followed by one JSON object. Returns the object or a failure.
    private static (JsonElement Arguments, ActionResult? Problem) ParseExtraArguments(string[] extra)
    {
        if (extra.Length == 0)
        {
            return (NoArguments, null);
        }

        if (extra.Length != 2 || extra[0] != JsonArgumentsFlag)
        {
            return (NoArguments, ActionResult.Failure(ErrorCode.InvalidArgument, UsageText));
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(extra[1]);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? (document.RootElement.Clone(), null)
                : (NoArguments, ActionResult.Failure(ErrorCode.InvalidArgument, "The --json-args value must be a JSON object."));
        }
        catch (JsonException exception)
        {
            return (NoArguments, ActionResult.Failure(ErrorCode.InvalidArgument, $"The --json-args value is not valid JSON: {exception.Message}"));
        }
    }

    // Turns the JSON object into the action's typed arguments record; a value of the wrong type is INVALID_ARGUMENT, not INTERNAL.
    private static Func<JsonElement, IProgress<ProgressLine>, ActionResult> WithArguments<T>(Func<T, IProgress<ProgressLine>, ActionResult> action)
        where T : class
    {
        return (json, progress) =>
        {
            T? typed;
            try
            {
                typed = json.Deserialize<T>();
            }
            catch (JsonException exception)
            {
                return ActionResult.Failure(ErrorCode.InvalidArgument, $"The --json-args value does not fit this command: {exception.Message}");
            }
            return typed is null ? ActionResult.Failure(ErrorCode.InvalidArgument, UsageText) : action(typed, progress);
        };
    }

    // ===== 3. RUN: what executes when this file is used =====
    public static int Main(string[] arguments)
    {
        return Run(arguments, Console.Out);
    }
}
