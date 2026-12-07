// FILE: launcher/Core/Actions/AndroidActions.cs
// WHAT: The Android action group (BUILD_PROMPT 5.1, 5.1.1, 7.1): android-import (five sources into <data folder>\android\<versionCode>\, through the internal AndroidStoreActions, AndroidSourceActions and AndroidPhoneActions), android-list, android-remove, android-devices, and the app-only RememberAdb (settings.json adbPath). The Phase 4 stub (apk-record, android\apk.json) was removed by build stage B.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AndroidStoreActions.cs, launcher/Core/Actions/AndroidPhoneActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidVersionArguments.cs, launcher/Core/Shapes/AndroidDebugBridgeArguments.cs, launcher/Core/Shapes/AndroidBuildEntry.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs, launcher/Core/Rules/AndroidDebugBridgeRules.cs, launcher/Core/Rules/AndroidImportRules.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the result keys and the remove sentences are the constants in SETUP; the import's sentences are in launcher/Core/Rules/AndroidImportRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class AndroidActions
{
    public const string ImportKey = AndroidStoreActions.ImportKey;
    // The import's progress step words (the wire values of its ProgressLine.Step), for the screens that word them.
    public const string ReadingStep = AndroidImportRules.ReadingStep;
    public const string CopyingStep = AndroidImportRules.CopyingStep;
    public const string PullingStep = AndroidImportRules.PullingStep;
    public const string CheckingStep = AndroidImportRules.CheckingStep;
    public const string StoringStep = AndroidImportRules.StoringStep;
    public const string BuildsKey = "builds";
    public const string UnreadableKey = "unreadable";
    public const string RemovedKey = "removed";
    public const string AdbKey = "adb";
    public const string DevicesKey = "devices";
    private const string NoVersionCode = "Give \"versionCode\": the version code of the imported build to remove (a whole number above 0).";
    private const string NoBuild = "There is no imported Android build with version code {0}.";
    private const string LinkRefused = "{0} is or holds a junction or link; the launcher does not delete through links. Nothing was removed.";
    private const string RemoveFailed = "{0} could not be deleted (a file in it may be open in another program). See launcher.log.";
    private const string SettingsFailed = "settings.json could not be written; adb.exe was not remembered.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // android-import. freeBytes is the tests' disk-full seam (null: the data folder's drive). Data: {"import": AndroidImportResult}.
    public static ActionResult Import(AndroidImportArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation = default, Func<long?>? freeBytes = null)
    {
        return AndroidStoreActions.Import(arguments, progress, cancellation, freeBytes ?? AndroidFolderConnection.FreeBytes);
    }

    // android-list: every imported build, newest version code first, and the names of build folders whose build.json cannot be read.
    // Data: {"builds": [AndroidBuildEntry], "unreadable": [folder names]}. When no import or removal holds the lock, the leftovers of a killed import
    // (android\.importing-*, android\.replaced-*) are swept first, so they never stay hidden in the data folder until the next import.
    public static ActionResult List()
    {
        AndroidFolderConnection.SweepWhenIdle();
        var listed = AndroidFolderConnection.ListBuilds()
            .OrderByDescending(item => long.TryParse(item.Name, NumberStyles.None, CultureInfo.InvariantCulture, out long code) ? code : -1)
            .ToList();
        List<AndroidBuildEntry> builds = listed.Where(item => item.Build is not null).Select(item => new AndroidBuildEntry(item.Folder, item.Build!)).ToList();
        List<string> unreadable = listed.Where(item => item.Build is null).Select(item => item.Name).ToList();
        return ActionResult.Success(new Dictionary<string, object?> { [BuildsKey] = builds, [UnreadableKey] = unreadable });
    }

    // android-remove: deletes android\<versionCode>\ only, under the import lock. Data: {"removed": versionCode}.
    public static ActionResult Remove(AndroidVersionArguments arguments)
    {
        if (arguments.VersionCode is not int code || code <= 0)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoVersionCode);
        }
        using IDisposable? held = AndroidFolderConnection.LockImports();
        if (held is null)
        {
            return ActionResult.Failure(ErrorCode.OperationInProgress, AndroidImportRules.Busy);
        }
        string folder = AndroidFolderConnection.BuildFolder(code);
        (bool found, bool removed, bool hasLink) = AndroidFolderConnection.RemoveBuild(code);
        return !found ? ActionResult.Failure(ErrorCode.NotFound, string.Format(CultureInfo.InvariantCulture, NoBuild, code))
            : hasLink ? ActionResult.Failure(ErrorCode.Internal, string.Format(LinkRefused, folder))
            : !removed ? ActionResult.Failure(ErrorCode.Internal, string.Format(RemoveFailed, folder))
            : ActionResult.Success(new Dictionary<string, object?> { [RemovedKey] = code });
    }

    // android-devices: adb found (ADB_NOT_FOUND otherwise) and "adb devices -l" parsed. It may start the adb server. Data: {"adb": SdkTool, "devices": [AndroidDevice]}.
    public static ActionResult Devices(AndroidDebugBridgeArguments arguments)
    {
        SdkTool adb = AndroidPhoneActions.FindAdb(arguments.Adb);
        if (!adb.Found)
        {
            return ActionResult.Failure(ErrorCode.AdbNotFound, AndroidDebugBridgeRules.NotFound);
        }
        var listed = AndroidPhoneActions.ListDevices(adb.Path!, CancellationToken.None);
        return listed.Devices is null ? listed.Failure!
            : ActionResult.Success(new Dictionary<string, object?> { [AdbKey] = adb, [DevicesKey] = listed.Devices });
    }

    // App only (Tools, "Choose adb.exe"): the chosen file must answer "adb version"; then settings.json adbPath is written. Data: {"adb": SdkTool}.
    public static ActionResult RememberAdb(string path)
    {
        SdkTool adb = AndroidPhoneActions.FindAdb(path);
        if (!adb.Found)
        {
            return ActionResult.Failure(ErrorCode.AdbNotFound, AndroidDebugBridgeRules.NotFound);
        }
        if (!DataFolderConnection.WriteSettings(DataFolderConnection.ReadSettings() with { AdbPath = adb.Path }))
        {
            return ActionResult.Failure(ErrorCode.Internal, SettingsFailed);
        }
        return ActionResult.Success(new Dictionary<string, object?> { [AdbKey] = adb with { Origin = SdkToolOrigin.Settings } });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and the Home screen)
}
