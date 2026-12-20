// FILE: launcher/Cli/Program.cs
// WHAT: The eeh-core console entrance: parses "<command> [--json-args <json object>]", calls the action, streams its progress lines (and play's session lines) and prints one JSON result line last (BUILD_PROMPT 7.1). Only play (a "force-quit" line), android-import, mod-install, repo-install and reshade-status, reshade-install, reshade-update and reshade-adopt, update-check and update-download (a "cancel" line) read standard input. Since 2026-12-13 the launcher's own updates (update-status, update-check, update-download, update-apply, update-go-back) and the hidden patcher-host of the self-contained release, which is not a JSON-lines command. An enum argument is accepted only as its wire word, never as a number.
// ROLE: Cli
// TALKS TO: launcher/Cli/JsonLineProgress.cs, launcher/Cli/StandardInputListener.cs, launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Actions/AndroidExportActions.cs, launcher/Core/Shapes/AndroidExportArguments.cs, launcher/Core/Shapes/PlayArguments.cs, launcher/Core/Shapes/GraphicsArguments.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidVersionArguments.cs, launcher/Core/Shapes/AndroidDebugBridgeArguments.cs, launcher/Core/Actions/HealthActions.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/BackupActions.cs, launcher/Core/Actions/ToolsActions.cs, launcher/Core/Shapes/InstallArguments.cs, launcher/Core/Shapes/ExtractArtArguments.cs, launcher/Core/Shapes/VerifyArguments.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/RollbackArguments.cs, launcher/Core/Shapes/EmptyArguments.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveRestoreArguments.cs, launcher/Core/Shapes/SaveResetArguments.cs, launcher/Core/Shapes/RecoverArguments.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/DeletedProfileArguments.cs, launcher/Core/Actions/FlagsActions.cs, launcher/Core/Shapes/GameplayArguments.cs, launcher/Core/Shapes/FlagFileArguments.cs, launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Actions/ModListActions.cs, launcher/Core/Actions/ModRecordActions.cs, launcher/Core/Actions/ModResolveActions.cs, launcher/Core/Actions/ModSelectionActions.cs, launcher/Core/Actions/ModsActions.cs, launcher/Core/Shapes/DisplacedArguments.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ModApplyArguments.cs, launcher/Core/Shapes/ModArchiveArguments.cs, launcher/Core/Shapes/ModIdentityArguments.cs, launcher/Core/Shapes/ModInstallArguments.cs, launcher/Core/Shapes/ModListArguments.cs, launcher/Core/Shapes/ModRecordArguments.cs, launcher/Core/Shapes/ModResolveArguments.cs, launcher/Core/Shapes/ModSelectionArguments.cs, launcher/Core/Shapes/RemovePatchArguments.cs, launcher/Core/Actions/RepositoryActions.cs, launcher/Core/Shapes/RepositoryArguments.cs, launcher/Core/Shapes/RepositoryInstallArguments.cs, launcher/Core/Actions/ReshadeActions.cs, launcher/Core/Actions/ReshadeInstallActions.cs, launcher/Core/Shapes/ReshadeArguments.cs, launcher/Core/Actions/LauncherUpdateActions.cs, launcher/Core/Actions/LauncherDownloadActions.cs, launcher/Core/Actions/LauncherApplyActions.cs, launcher/Core/Shapes/LauncherUpdateArguments.cs, launcher/Core/Shapes/LauncherApplyArguments.cs, launcher/Core/Actions/AssetExtractActions.cs, launcher/Core/Shapes/ExtractArguments.cs, launcher/Core/Shapes/SdkStatusArguments.cs, launcher/Core/Actions/UnityWorkspaceActions.cs, launcher/Core/Shapes/UnityWorkspaceArguments.cs, launcher/Core/Actions/AndroidCompatibilityActions.cs, launcher/Core/Shapes/AndroidCompatibilityArguments.cs, launcher/Core/Actions/UnityWorkspaceAuditActions.cs, launcher/Core/Shapes/UnityWorkspaceAuditArguments.cs, launcher/Core/Actions/AndroidTexturePackageActions.cs, launcher/Core/Shapes/AndroidTexturePackageArguments.cs, launcher/Core/Actions/WindowsTextureModActions.cs, launcher/Core/Shapes/WindowsTextureModArguments.cs
// EDIT HERE: the Commands table in SETUP; each new action is one more line, wrapped in WithArguments<T> (T is its Shapes arguments record, EmptyArguments for none; an unknown property is refused by the record), or WithSession<T> for a long action the client may stop through standard input (play: session lines and the "force-quit" line; android-import, mod-install, repo-install and the reshade commands that download: the "cancel" line). Exit code is 0 for ok and 1 otherwise.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using System.Text.Json.Serialization;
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

    // Arguments are read with every enum as its wire word only ("source": 0 or 99 is refused as INVALID_ARGUMENT, never taken as a kind); this converter
    // takes precedence over the enums' own [JsonConverter], and like it honours their JsonStringEnumMemberName words.
    private static readonly JsonSerializerOptions ArgumentFormat = new() { Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) } };

    // One line per command, each a thin call into an action: it gets the parsed --json-args object ({} when absent) and the progress writer.
    // A command with arguments is written as: ["detect"] = WithArguments<InstallArguments>((arguments, progress) => InstallActions.Detect(arguments.Path)),
    private static readonly Dictionary<string, Func<JsonElement, JsonLineProgress, ActionResult>> Commands = new()
    {
        [VersionCommand] = WithArguments<EmptyArguments>((arguments, progress) => HealthActions.GetVersion()),
        ["health"] = WithArguments<InstallArguments>((arguments, progress) => HealthActions.Read(arguments.Path)),
        ["detect"] = WithArguments<InstallArguments>((arguments, progress) => InstallActions.Detect(arguments.Path)),
        ["check-files"] = WithArguments<InstallArguments>((arguments, progress) => InstallActions.CheckFiles(arguments.Path, progress)),
        ["patch-state"] = WithArguments<InstallArguments>((arguments, progress) => PatchActions.GetPatchState(arguments.Path)),
        ["extract"] = WithSession<ExtractArguments>(StandardInputListener.CancelLine, AssetExtractActions.Extract),
        ["unity-export"] = WithSession<UnityWorkspaceArguments>(StandardInputListener.CancelLine, UnityWorkspaceActions.Export),
        ["unity-audit"] = WithSession<UnityWorkspaceAuditArguments>(StandardInputListener.CancelLine, UnityWorkspaceAuditActions.Inspect),
        ["unity-texture-package"] = WithSession<AndroidTexturePackageArguments>(StandardInputListener.CancelLine, AndroidTexturePackageActions.Create),
        ["unity-install-windows-textures"] = WithSession<WindowsTextureModArguments>(StandardInputListener.CancelLine, WindowsTextureModActions.Install),
        ["extract-art"] = WithArguments<ExtractArtArguments>((arguments, progress) => ToolsActions.ExtractArt(arguments, progress)),
        ["verify"] = WithArguments<VerifyArguments>((arguments, progress) => PatchActions.Verify(arguments, progress)),
        ["repair"] = WithArguments<RepairArguments>((arguments, progress) => PatchActions.Repair(arguments, progress)),
        ["remove-patch"] = WithArguments<RemovePatchArguments>((arguments, progress) => PatchActions.RemovePatch(arguments, progress)),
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
        ["play"] = WithSession<PlayArguments>(StandardInputListener.ForceQuitLine, (arguments, lines, forceQuit) => PlayActions.Play(arguments, lines, lines, forceQuit)),
        ["launch-options"] = WithArguments<InstallArguments>((arguments, progress) => LaunchOptionsActions.Read(arguments.Path)),
        ["graphics-set"] = WithArguments<GraphicsArguments>((arguments, progress) => LaunchOptionsActions.SetGraphics(arguments)),
        ["gameplay-set"] = WithArguments<GameplayArguments>((arguments, progress) => LaunchOptionsActions.SetGameplay(arguments)),
        ["flag-file"] = WithArguments<FlagFileArguments>((arguments, progress) => FlagsActions.ReadContent(arguments)),
        ["flags-write"] = WithArguments<InstallArguments>((arguments, progress) => FlagsActions.WriteActive(arguments)),
        ["android-import"] = WithSession<AndroidImportArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => AndroidActions.Import(arguments, lines, cancel)),
        ["android-export"] = WithArguments<AndroidExportArguments>(AndroidExportActions.Export),
        ["android-compatibility"] = WithArguments<AndroidCompatibilityArguments>((arguments, progress) => AndroidCompatibilityActions.Check(arguments)),
        ["android-list"] = WithArguments<EmptyArguments>((arguments, progress) => AndroidActions.List()),
        ["android-remove"] = WithArguments<AndroidVersionArguments>((arguments, progress) => AndroidActions.Remove(arguments)),
        ["android-devices"] = WithArguments<AndroidDebugBridgeArguments>((arguments, progress) => AndroidActions.Devices(arguments)),
        ["sdk-status"] = WithArguments<SdkStatusArguments>((arguments, progress) => ToolsActions.SdkStatus(arguments)),
        ["mod-validate"] = WithArguments<ModArchiveArguments>((arguments, progress) => ModsActions.Validate(arguments)),
        ["mod-install"] = WithSession<ModInstallArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => ModsActions.Install(arguments, lines, cancel)),
        ["mod-list"] = WithArguments<ModListArguments>((arguments, progress) => ModListActions.List(arguments)),
        ["mod-set"] = WithArguments<ModSelectionArguments>((arguments, progress) => ModSelectionActions.Select(arguments)),
        ["mod-uninstall"] = WithArguments<ModIdentityArguments>((arguments, progress) => ModsActions.Uninstall(arguments)),
        ["mod-apply"] = WithArguments<ModApplyArguments>((arguments, progress) => ModApplyActions.Apply(arguments, progress)),
        ["mod-resolve"] = WithArguments<ModResolveArguments>((arguments, progress) => ModResolveActions.Resolve(arguments, progress)),
        ["mod-displaced-restore"] = WithArguments<DisplacedArguments>((arguments, progress) => ModResolveActions.RestoreDisplaced(arguments, progress)),
        ["mod-displaced-remove"] = WithArguments<DisplacedArguments>((arguments, progress) => ModResolveActions.RemoveDisplaced(arguments)),
        ["mod-record-resolve"] = WithArguments<ModRecordArguments>((arguments, progress) => ModRecordActions.Resolve(arguments, progress)),
        ["repo-list"] = WithArguments<EmptyArguments>((arguments, progress) => RepositoryActions.List()),
        ["repo-add"] = WithArguments<RepositoryArguments>((arguments, progress) => RepositoryActions.Add(arguments)),
        ["repo-remove"] = WithArguments<RepositoryArguments>((arguments, progress) => RepositoryActions.Remove(arguments)),
        ["repo-refresh"] = WithArguments<RepositoryArguments>((arguments, progress) => RepositoryActions.Refresh(arguments)),
        ["repo-install"] = WithSession<RepositoryInstallArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => RepositoryActions.Install(arguments, lines, cancel)),
        ["reshade-status"] = WithSession<ReshadeArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => ReshadeActions.Status(arguments, cancel)),
        ["reshade-install"] = WithSession<ReshadeArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => ReshadeInstallActions.Install(arguments, lines, cancel)),
        ["reshade-update"] = WithSession<ReshadeArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => ReshadeInstallActions.Update(arguments, lines, cancel)),
        ["reshade-adopt"] = WithSession<ReshadeArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => ReshadeInstallActions.Adopt(arguments, lines, cancel)),
        ["reshade-remove"] = WithArguments<ReshadeArguments>((arguments, progress) => ReshadeActions.Remove(arguments)),
        ["update-status"] = WithArguments<LauncherUpdateArguments>((arguments, progress) => LauncherUpdateActions.Status(arguments)),
        ["update-check"] = WithSession<LauncherUpdateArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => LauncherUpdateActions.Check(arguments, lines, cancel)),
        ["update-download"] = WithSession<LauncherUpdateArguments>(StandardInputListener.CancelLine, (arguments, lines, cancel) => LauncherDownloadActions.Download(arguments, lines, cancel)),
        ["update-apply"] = WithArguments<LauncherApplyArguments>((arguments, progress) => LauncherApplyActions.Apply(arguments)),
        ["update-go-back"] = WithArguments<LauncherUpdateArguments>((arguments, progress) => LauncherUpdateActions.GoBack(arguments, LauncherUpdateActions.OwnProcessId)),
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Runs one command line: progress (and session) lines as the action reports them, then exactly one result line; returns the exit code. input is
    // standard input (only play and android-import read it; null reads nothing).
    public static int Run(string[] arguments, TextWriter output, TextReader? input = null)
    {
        ActionResult result = Execute(arguments, new JsonLineProgress(output, input));
        output.Write(JsonSerializer.Serialize(result) + "\n");
        output.Flush();
        return result.Ok ? 0 : 1;
    }

    private static ActionResult Execute(string[] arguments, JsonLineProgress progress)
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
    private static Func<JsonElement, JsonLineProgress, ActionResult> WithArguments<T>(Func<T, IProgress<ProgressLine>, ActionResult> action)
        where T : class
    {
        return (json, progress) =>
        {
            T? typed;
            try
            {
                typed = json.Deserialize<T>(ArgumentFormat);
            }
            catch (JsonException exception)
            {
                return ActionResult.Failure(ErrorCode.InvalidArgument, $"The --json-args value does not fit this command: {exception.Message}");
            }
            return typed is null ? ActionResult.Failure(ErrorCode.InvalidArgument, UsageText) : action(typed, progress);
        };
    }

    // play, android-import, mod-install and repo-install: the typed arguments, the line writer (progress, and play's session lines) and the token of a listener on standard input that
    // cancels on the line requestLine (started only once the arguments are accepted; with no input the token is never cancelled).
    private static Func<JsonElement, JsonLineProgress, ActionResult> WithSession<T>(string requestLine, Func<T, JsonLineProgress, CancellationToken, ActionResult> action)
        where T : class
    {
        return WithArguments<T>((typed, progress) =>
        {
            var lines = (JsonLineProgress)progress;
            CancellationToken requested = lines.Input is null ? CancellationToken.None : new StandardInputListener(lines.Input, requestLine).Start();
            return action(typed, lines, requested);
        });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // 2026-12-13: "patcher-host <IlPatcher.dll> ..." is not a JSON-lines command: the self-contained release runs its patcher through it, and the
    // patcher's own output and exit code are the answer (launcher/Core/Actions/PatchActions.cs).
    public static int Main(string[] arguments)
    {
        return arguments.Length > 0 && arguments[0] == PatchActions.HostCommand ? PatchActions.HostPatcher(arguments[1..]) : Run(arguments, Console.Out, Console.In);
    }
}
