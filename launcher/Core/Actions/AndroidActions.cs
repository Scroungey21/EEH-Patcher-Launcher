// FILE: launcher/Core/Actions/AndroidActions.cs
// WHAT: The Android action group (BUILD_PROMPT 5.1 Android; CLI apk-record): records the APK file the user chose (full path, SHA-256, size, time) in the data folder's android\apk.json, and reads that record back for Home. The Android pipeline (11 phase 9) is not built: the APK is only hashed, never opened, copied or changed.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ApkArguments.cs, launcher/Core/Shapes/ApkRecord.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Rules/ApkRules.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class AndroidActions
{
    public const string ApkKey = "apk";
    private const string UnreadableMessage = "{0} could not be read (another program may hold it open, or access is denied). Choose it again once it can be read. Nothing was recorded.";
    private const string WriteMessage = "The record {0} could not be written.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // apk-record: INVALID_ARGUMENT (no file, not .apk, a file that cannot be read: locked or denied), NOT_FOUND (missing), else {"apk": ApkRecord} after the record is written.
    public static ActionResult RecordApk(ApkArguments arguments)
    {
        string? full = string.IsNullOrWhiteSpace(arguments.File) ? null : AndroidFolderConnection.FullPathOf(arguments.File);
        if (ApkRules.Refusal(arguments.File, full is not null && FileSystemConnection.Exists(full)) is { } refused)
        {
            return ActionResult.Failure(refused.Code, refused.Message);
        }
        string? sha256 = FileSystemConnection.Sha256OfFile(full!);
        long? size = FileSystemConnection.SizeOf(full!);
        if (sha256 is null || size is null)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, string.Format(UnreadableMessage, full));
        }
        ApkRecord record = ApkRules.RecordOf(full!, sha256, size.Value, DateTimeOffset.UtcNow);
        if (!AndroidFolderConnection.WriteRecord(record))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(WriteMessage, AndroidFolderConnection.RecordPath));
        }
        return ActionResult.Success(new Dictionary<string, object?> { [ApkKey] = record });
    }

    // App only (no CLI command): {"apk": ApkRecord or null}.
    public static ActionResult ReadApk()
    {
        return ActionResult.Success(new Dictionary<string, object?> { [ApkKey] = AndroidFolderConnection.ReadRecord() });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and the Home screen)
}
