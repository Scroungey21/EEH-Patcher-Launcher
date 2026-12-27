// FILE: launcher/Core/Rules/AndroidCompatibilityRules.cs
// WHAT: Checks APK native-library paths and ELF headers and compares Android ABI and SDK requirements.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceCompatibility.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class AndroidCompatibilityRules
{
    internal const int MaximumElfHeaderBytes = 64;
    private const int Elf32HeaderBytes = 52;
    private const byte Elf32 = 1;
    private const byte Elf64 = 2;
    private const byte LittleEndian = 1;
    private const ushort SharedObject = 3;
    private static readonly Dictionary<string, (byte Class, ushort Machine)> KnownAbis = new(StringComparer.Ordinal)
    {
        ["armeabi"] = (Elf32, 40),
        ["armeabi-v7a"] = (Elf32, 40),
        ["arm64-v8a"] = (Elf64, 183),
        ["x86"] = (Elf32, 3),
        ["x86_64"] = (Elf64, 62),
        ["mips"] = (Elf32, 8),
        ["mips64"] = (Elf64, 8),
        ["riscv64"] = (Elf64, 243),
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    internal static string? LibraryAbi(string name)
    {
        string[] parts = name.Split('/');
        return parts is ["lib", string abi, string library] && KnownAbis.ContainsKey(abi) &&
            library.StartsWith("lib", StringComparison.Ordinal) && library.EndsWith(".so", StringComparison.Ordinal) && library.Length > 6
            ? abi : null;
    }

    // One unreadable or mismatched native library leaves its whole ABI unverified.
    internal static (IReadOnlyList<string> Verified, IReadOnlyList<string> Unverified) InspectNativeAbis(
        IReadOnlyList<(string Abi, byte[] Header)> headers)
    {
        var verified = new List<string>();
        var unverified = new List<string>();
        foreach (var group in headers.GroupBy(entry => entry.Abi, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var result = group.All(entry => ElfHeaderMatches(group.Key, entry.Header)) ? verified : unverified;
            result.Add(group.Key);
        }

        return (verified, unverified);
    }

    // The ELF class and machine distinguish CPU families and bitness. ARM variants can share both values.
    private static bool ElfHeaderMatches(string abi, ReadOnlySpan<byte> header)
    {
        var (elfClass, machine) = KnownAbis[abi];
        int size = elfClass == Elf32 ? Elf32HeaderBytes : MaximumElfHeaderBytes;
        int sizeOffset = elfClass == Elf32 ? 40 : 52;
        return header.Length >= size && header[..4].SequenceEqual("\u007fELF"u8) &&
            header[4] == elfClass && header[5] == LittleEndian && header[6] == 1 &&
            BinaryPrimitives.ReadUInt16LittleEndian(header[16..]) == SharedObject &&
            BinaryPrimitives.ReadUInt16LittleEndian(header[18..]) == machine &&
            BinaryPrimitives.ReadUInt32LittleEndian(header[20..]) == 1 &&
            BinaryPrimitives.ReadUInt16LittleEndian(header[sizeOffset..]) == size;
    }

    // A missing or malformed getprop response is unknown; it cannot prove a mismatch.
    public static IReadOnlyList<string>? DeviceAbis(string? value)
    {
        string[] abis = value?.Trim().Split(',', StringSplitOptions.TrimEntries) ?? [];
        return abis.Length > 0 && abis.All(KnownAbis.ContainsKey) ? abis.Distinct(StringComparer.Ordinal).ToArray() : null;
    }

    public static AndroidDeviceCompatibility Compare(AndroidDevice device, int? apiLevel, IReadOnlyList<string> apkAbis,
        IReadOnlyList<string>? deviceAbis, string? problem = null, int? minimumSdk = null, int? targetSdk = null,
        IReadOnlyList<string>? unverifiedApkAbis = null)
    {
        string[] matches = deviceAbis?.Where(abi => apkAbis.Contains(abi, StringComparer.Ordinal)).ToArray() ?? [];
        string? preferred = deviceAbis?.FirstOrDefault(abi => apkAbis.Contains(abi, StringComparer.Ordinal) ||
            unverifiedApkAbis?.Contains(abi, StringComparer.Ordinal) == true);
        bool unverified = preferred is not null && unverifiedApkAbis?.Contains(preferred, StringComparer.Ordinal) == true;
        if (unverified) problem = $"Could not verify the APK's native libraries for {preferred}.";

        int? floor = MinimumInstallTargetSdk(apiLevel);
        return new AndroidDeviceCompatibility(device, apiLevel, deviceAbis ?? [], matches,
            deviceAbis is null || unverified ? null : matches.Length > 0, problem,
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
    // The Android archive reader supplies the header prefixes, and the compatibility action supplies the adb output.
}
