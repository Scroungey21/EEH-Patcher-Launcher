// FILE: launcher/Core/Rules/AndroidCompatibilityRules.cs
// WHAT: Recognizes APK native-library directories and compares Android ABI and SDK requirements.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceCompatibility.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class AndroidCompatibilityRules
{
    private static readonly HashSet<string> KnownAbis = new(StringComparer.Ordinal)
    {
        "armeabi", "armeabi-v7a", "arm64-v8a", "x86", "x86_64", "mips", "mips64", "riscv64",
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static IReadOnlyList<string> ApkAbis(IEnumerable<ArchiveEntry> entries) => entries
        .Where(entry => entry.Length > 0 && !entry.Encrypted)
        .Select(entry => LibraryAbi(entry.Name)).OfType<string>()
        .Distinct(StringComparer.Ordinal).OrderBy(abi => abi, StringComparer.Ordinal).ToArray();

    private static string? LibraryAbi(string name)
    {
        string[] parts = name.Split('/');
        return parts is ["lib", string abi, string library] && KnownAbis.Contains(abi) &&
            library.StartsWith("lib", StringComparison.Ordinal) && library.EndsWith(".so", StringComparison.Ordinal) && library.Length > 6
            ? abi : null;
    }

    // A missing or malformed getprop response is unknown; it cannot prove a mismatch.
    public static IReadOnlyList<string>? DeviceAbis(string? value)
    {
        string[] abis = value?.Trim().Split(',', StringSplitOptions.TrimEntries) ?? [];
        return abis.Length > 0 && abis.All(KnownAbis.Contains) ? abis.Distinct(StringComparer.Ordinal).ToArray() : null;
    }

    public static AndroidDeviceCompatibility Compare(AndroidDevice device, int? apiLevel, IReadOnlyList<string> apkAbis,
        IReadOnlyList<string>? deviceAbis, string? problem = null, int? minimumSdk = null, int? targetSdk = null)
    {
        string[] matches = deviceAbis?.Where(abi => apkAbis.Contains(abi, StringComparer.Ordinal)).ToArray() ?? [];
        int? floor = MinimumInstallTargetSdk(apiLevel);
        return new AndroidDeviceCompatibility(device, apiLevel, deviceAbis ?? [], matches,
            deviceAbis is null ? null : matches.Length > 0, problem,
            Meets(apiLevel, minimumSdk), floor, Meets(targetSdk, floor));
    }

    private static bool? Meets(int? actual, int? required) =>
        actual is int level && required is int minimum ? level >= minimum : null;

    // Standard Android fresh-install target policy. Future platform versions need their own evidence.
    // https://developer.android.com/about/versions/14/behavior-changes-all#minimum-target-api-level
    // https://developer.android.com/about/versions/15/behavior-changes-all#minimum-target-api-level
    // https://android.googlesource.com/platform/frameworks/base/+/android16-release/services/core/java/com/android/server/pm/PackageManagerService.java
    private static int? MinimumInstallTargetSdk(int? apiLevel) => apiLevel switch
    {
        >= 1 and < 34 => 1,
        34 => 23,
        35 or 36 => 24,
        _ => null,
    };

    // ===== 3. RUN: what executes when this file is used =====
    // The Android compatibility action supplies the archive entries and adb output.
}
