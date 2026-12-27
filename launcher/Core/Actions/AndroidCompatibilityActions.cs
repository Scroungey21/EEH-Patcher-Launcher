// FILE: launcher/Core/Actions/AndroidCompatibilityActions.cs
// WHAT: Checks the imported build's native ABI and SDK requirements against authorized connected devices without installing anything.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AndroidExportActions.cs, launcher/Core/Actions/AndroidPhoneActions.cs, launcher/Core/Connections/AndroidArchiveConnection.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Connections/AndroidDebugBridgeConnection.cs, launcher/Core/Rules/AndroidCompatibilityRules.cs, launcher/Core/Rules/AndroidDebugBridgeRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidCompatibilityArguments.cs, launcher/Core/Shapes/AndroidCompatibilityReport.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/AndroidDeviceCompatibility.cs, launcher/Core/Shapes/AndroidDebugBridgeRun.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Rules/AndroidManifestRules.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class AndroidCompatibilityActions
{
    public const string ReportKey = "compatibility";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Check(AndroidCompatibilityArguments arguments)
    {
        if (arguments.VersionCode is not int version || version <= 0)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, "Choose the imported Android version to check.");
        }
        var (native, sdk, failure) = ReadPackage(version);
        if (failure is not null)
        {
            return failure;
        }
        SdkTool adb = AndroidPhoneActions.FindAdb(arguments.Adb);
        if (!adb.Found)
        {
            return Report(version, native, sdk, [], AndroidDebugBridgeRules.NotFound);
        }
        var listed = AndroidPhoneActions.ListDevices(adb.Path!, CancellationToken.None);
        if (listed.Devices is null)
        {
            return Report(version, native, sdk, [], listed.Failure?.Error?.Message ?? "The device list could not be read.");
        }
        var devices = listed.Devices.Where(device => arguments.Serial is null || device.Serial == arguments.Serial).ToArray();
        var checks = devices.Select(device => CheckDevice(adb.Path!, device, native, sdk)).ToArray();
        string? problem = devices.Length == 0 && arguments.Serial is not null ? "The selected device is not listed by adb." : null;
        return Report(version, native, sdk, checks, problem);
    }

    private static ((IReadOnlyList<string> Verified, IReadOnlyList<string> Unverified) Native,
        (int? MinimumSdk, int? TargetSdk) Sdk, ActionResult? Failure) ReadPackage(int version)
    {
        using IDisposable? held = AndroidFolderConnection.LockImports();
        if (held is null)
        {
            return (default, default, ActionResult.Failure(ErrorCode.OperationInProgress, "The Android library is busy."));
        }
        string folder = AndroidFolderConnection.BuildFolder(version);
        AndroidBuild? build = AndroidFolderConnection.ReadBuild(folder, out bool unreadable);
        if (build is null)
        {
            return (default, default, ActionResult.Failure(unreadable ? ErrorCode.AndroidSourceInvalid : ErrorCode.NotFound, "The imported Android build could not be read."));
        }
        // The offline export currently preserves the native libraries of the single supported base APK.
        if (build.VersionCode != version || !AndroidExportActions.CanExport(build) || !AndroidFolderConnection.StoredFilesMatch(folder, build))
        {
            return (default, default, ActionResult.Failure(ErrorCode.AndroidSourceInvalid, "Import the supported Android 1.6.7 APK and its original expansion before checking devices."));
        }
        string apk = AndroidFolderConnection.PathInside(folder, "base.apk");
        var (headers, problem) = AndroidArchiveConnection.ReadNativeLibraryHeaders(apk,
            AndroidCompatibilityRules.LibraryAbi, AndroidCompatibilityRules.MaximumElfHeaderBytes);
        if (headers is null || headers.Count == 0)
        {
            return (default, default, ActionResult.Failure(ErrorCode.AndroidSourceInvalid,
                problem ?? "No recognized native library directories were found in the imported APK."));
        }
        var (manifest, _) = AndroidArchiveConnection.ReadManifestBytes(apk, AndroidManifestRules.MaximumBytes);
        var sdk = manifest is not null ? AndroidManifestRules.ReadSdkRequirements(manifest) : default;
        return (AndroidCompatibilityRules.InspectNativeAbis(headers), sdk, null);
    }

    private static AndroidDeviceCompatibility CheckDevice(string adb, AndroidDevice device,
        (IReadOnlyList<string> Verified, IReadOnlyList<string> Unverified) native, (int? MinimumSdk, int? TargetSdk) requirements)
    {
        if (device.State != AndroidDeviceState.Ready)
        {
            return AndroidCompatibilityRules.Compare(device, null, native.Verified, null, $"The device is {device.StateText}.");
        }
        string? advertised = ReadProperty(adb, device, "ro.product.cpu.abilist");
        IReadOnlyList<string>? supported = advertised == string.Empty ? LegacyAbis(adb, device) : AndroidCompatibilityRules.DeviceAbis(advertised);
        string? sdk = ReadProperty(adb, device, "ro.build.version.sdk");
        int? api = int.TryParse(sdk, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value > 0 ? value : null;
        return AndroidCompatibilityRules.Compare(device, api, native.Verified, supported,
            supported is null ? "The device did not return a recognized ABI list." : null,
            requirements.MinimumSdk, requirements.TargetSdk, native.Unverified);
    }

    private static IReadOnlyList<string>? LegacyAbis(string adb, AndroidDevice device)
    {
        string? primary = ReadProperty(adb, device, "ro.product.cpu.abi");
        string? secondary = ReadProperty(adb, device, "ro.product.cpu.abi2");
        return !string.IsNullOrEmpty(primary) && secondary is not null
            ? AndroidCompatibilityRules.DeviceAbis(secondary.Length == 0 ? primary : $"{primary},{secondary}") : null;
    }

    private static string? ReadProperty(string adb, AndroidDevice device, string property)
    {
        AndroidDebugBridgeRun run = AndroidDebugBridgeConnection.Run(adb, ["-s", device.Serial, "shell", "getprop", property],
            AndroidDebugBridgeRules.ShellTimeout, CancellationToken.None);
        return run is { Started: true, ExitCode: 0, TimedOut: false, Cancelled: false } ? run.Output.Trim() : null;
    }

    private static ActionResult Report(int version, (IReadOnlyList<string> Verified, IReadOnlyList<string> Unverified) native,
        (int? MinimumSdk, int? TargetSdk) sdk, IReadOnlyList<AndroidDeviceCompatibility> devices, string? problem) =>
        ActionResult.Success(new Dictionary<string, object?>
        {
            [ReportKey] = new AndroidCompatibilityReport(version, native.Verified, devices, problem, sdk.MinimumSdk, sdk.TargetSdk,
                native.Unverified.Count == 0 ? null : native.Unverified),
        });

    // ===== 3. RUN: what executes when this file is used =====
    // The Home compatibility button and eeh-core android-compatibility call Check on demand.
}
