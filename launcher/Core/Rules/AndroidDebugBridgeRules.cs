// FILE: launcher/Core/Rules/AndroidDebugBridgeRules.cs
// WHAT: Everything the launcher decides about adb's text (BUILD_PROMPT 5.1 source 5): the read-only command lines it runs (version, devices -l, shell pm path, shell stat, shell ls, pull) and the words a sentence uses for each (never the serial), the parsing of their output (devices and states, package paths, sizes, the OBB folder listing), which phone to use, the per-command timeouts and the refusal sentences. Pure: text in, decisions out; no process is started here.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/AndroidDebugBridgeRun.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Rules/AndroidArchiveRules.cs
// EDIT HERE: the commands, the OBB folder, the timeouts and the sentences are the constants in SETUP. Only read-only commands may ever be added here.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class AndroidDebugBridgeRules
{
    public const string ToolId = "android-platform-tools";
    public const string ToolName = "Android platform-tools (adb)";
    public const string ProgramName = "adb.exe";
    public const string ObbFolder = "/sdcard/Android/obb/com.gamevil.elements/";
    public const string VersionPrefix = "Android Debug Bridge version";
    public static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan DevicesTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan PackageTimeout = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan ShellTimeout = TimeSpan.FromSeconds(15);
    public const string NotFound = "adb.exe (Android platform-tools) was not found on PATH or at the path chosen in Tools. Install platform-tools (or scrcpy) yourself, then try again; the launcher never downloads it.";
    private const string ListHeader = "List of devices attached";
    private const string NoPermissions = "no permissions";
    private const string NoDevice = "No phone is connected over USB with USB debugging on.";
    private const string NotListed = "adb does not list the phone {0}.";
    private const string Several = "Several phones are connected ({0}); choose one.";
    private const string Unauthorized = "The phone {0} has not allowed this PC yet: unlock it and accept \"Allow USB debugging?\", then try again.";
    private const string Offline = "The phone {0} is {1}: reconnect the cable or turn USB debugging off and on.";
    private const string NotInstalled = "Elements: Epic Heroes (com.gamevil.elements) is not installed on {0}.";
    private const string Failed = "adb {0} failed: {1}.";
    private const string TimedOut = "timed out after {0} s";
    private const string NotStarted = "adb.exe could not be started";
    private const string ExitedWith = "it exited with code {0}";
    private const string SizeDiffers = "the copy has {0} bytes, the phone reported {1}";
    private const string MissingFolder = "No such file or directory";
    private const string NoPermissionsSentence = "The phone {0} does not let adb in (no permissions): reconnect the cable, choose \"File transfer\" for USB on the phone, then try again.";
    private const string CopyUnreadable = "the copy could not be read";
    private const string NotQuotable = "the path holds a quote or a line break";
    private const string SizeTooLarge = "the phone reported {0} bytes, more than the 4 GiB the launcher copies";
    private const string SerialFlag = "-s";
    private const string PullWord = "pull";
    private const long MaximumFileBytes = AndroidArchiveRules.MaximumEntryBytes;
    private const long PullBytesPerSecond = 4L * 1024 * 1024;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static IReadOnlyList<string> VersionArguments() => ["version"];

    public static IReadOnlyList<string> DevicesArguments() => ["devices", "-l"];

    public static IReadOnlyList<string> PackageArguments(string serial, string package) => ["-s", serial, "shell", "pm", "path", package];

    public static IReadOnlyList<string> SizeArguments(string serial, string quotedRemote) => ["-s", serial, "shell", "stat", "-c", "%s", quotedRemote];

    public static IReadOnlyList<string> ListArguments(string serial) => ["-s", serial, "shell", "ls", "-1", ObbFolder];

    public static IReadOnlyList<string> PullArguments(string serial, string remote, string local) => ["-s", serial, "pull", remote, local];

    // 120 s plus one second per 4 MiB.
    public static TimeSpan PullTimeout(long bytes) => TimeSpan.FromSeconds(120 + Math.Max(0, bytes) / PullBytesPerSecond);

    // The words a sentence uses for one command: its arguments without "-s <serial>" (a serial is never put in a sentence), and for a pull only the remote
    // path (never the import folder's local file): "devices -l", "shell pm path com.gamevil.elements", "pull /data/app/.../base.apk".
    public static string Label(IReadOnlyList<string> arguments)
    {
        var words = new List<string>();
        for (int index = 0; index < arguments.Count; index++)
        {
            if (arguments[index] == SerialFlag)
            {
                index++;
                continue;
            }
            words.Add(arguments[index]);
        }
        return words.Count > 1 && words[0] == PullWord ? PullWord + " " + words[1] : string.Join(' ', words);
    }

    // The phones of "adb devices -l": only the lines after the "List of devices attached" header (a stray line before it, such as a server version
    // notice, is never a phone); the server's own lines ("* daemon ...") and empty lines are skipped.
    public static IReadOnlyList<AndroidDevice> Devices(string output)
    {
        var devices = new List<AndroidDevice>();
        bool listed = false;
        foreach (string raw in Lines(output))
        {
            string line = raw.Trim();
            listed = listed || line.StartsWith(ListHeader, StringComparison.Ordinal);
            if (!listed || line.Length == 0 || line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith(ListHeader, StringComparison.Ordinal))
            {
                continue;
            }
            string[] words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string rest = line[words[0].Length..].Trim();
            string stateText = rest.StartsWith(NoPermissions, StringComparison.Ordinal) ? NoPermissions : words.Length > 1 ? words[1] : string.Empty;
            devices.Add(new AndroidDevice(words[0], StateOf(stateText), stateText, Pair(words, "model"), Pair(words, "product"), Pair(words, "device")));
        }
        return devices;
    }

    private static AndroidDeviceState StateOf(string word) => word switch
    {
        "device" => AndroidDeviceState.Ready,
        "unauthorized" or "authorizing" => AndroidDeviceState.Unauthorized,
        "offline" => AndroidDeviceState.Offline,
        _ => AndroidDeviceState.Other,
    };

    private static string? Pair(string[] words, string key)
    {
        string prefix = key + ":";
        string? word = words.Skip(2).FirstOrDefault(item => item.StartsWith(prefix, StringComparison.Ordinal));
        return word is null || word.Length == prefix.Length ? null : word[prefix.Length..];
    }

    // The phone to import from, or the refusal: a serial adb does not list, no phone, several without a serial, not authorised, offline or another state.
    public static (AndroidDevice? Device, ErrorCode? Code, string? Problem) Choose(IReadOnlyList<AndroidDevice> devices, string? serial)
    {
        AndroidDevice? chosen = serial is null ? (devices.Count == 1 ? devices[0] : null) : devices.FirstOrDefault(device => device.Serial == serial);
        (ErrorCode, string)? refused = serial is not null && chosen is null ? (ErrorCode.AdbNoDevice, Format(NotListed, serial))
            : devices.Count == 0 ? (ErrorCode.AdbNoDevice, NoDevice)
            : chosen is null ? (ErrorCode.AdbSeveralDevices, Format(Several, string.Join(", ", devices.Select(device => device.Serial))))
            : chosen.State == AndroidDeviceState.Unauthorized ? (ErrorCode.AdbUnauthorized, Format(Unauthorized, DeviceName(chosen)))
            : chosen.StateText == NoPermissions ? (ErrorCode.AdbDeviceOffline, Format(NoPermissionsSentence, chosen.Serial))
            : chosen.State != AndroidDeviceState.Ready ? (ErrorCode.AdbDeviceOffline, Format(Offline, chosen.Serial, chosen.StateText))
            : null;
        return refused is (ErrorCode code, string problem) ? (null, code, problem) : (chosen, null, null);
    }

    // The model with spaces for underscores, or the serial when adb gave no model.
    public static string DeviceName(AndroidDevice device) => device.Model is { Length: > 0 } model ? model.Replace('_', ' ') : device.Serial;

    // The remote paths of "pm path": every "package:<path>" line.
    public static IReadOnlyList<string> PackagePaths(string output)
    {
        return Lines(output)
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("package:", StringComparison.Ordinal) && line.Length > "package:".Length)
            .Select(line => line["package:".Length..])
            .ToList();
    }

    public static string NotInstalledOn(AndroidDevice device) => Format(NotInstalled, DeviceName(device));

    // The size "stat -c %s" printed, or null.
    public static long? Size(string output)
    {
        return long.TryParse(FirstLine(output), NumberStyles.None, CultureInfo.InvariantCulture, out long size) ? size : null;
    }

    // The remote path in single quotes for the phone's shell; null when it holds a quote or a line break (never sent).
    public static string? Quoted(string remotePath) => remotePath.IndexOfAny(['\'', '\r', '\n']) >= 0 ? null : "'" + remotePath + "'";

    // The OBB folder listing: its names; Missing when the folder does not exist (main_obb_missing); Unreadable with the reason for any other error
    // ("Permission denied": obb_unreadable). Older adb versions exit 0 even when the command failed, so the text decides first.
    public static (IReadOnlyList<string> Names, bool Missing, string? Unreadable) ObbListing(string output, string error, int exitCode)
    {
        string all = output + "\n" + error;
        if (all.Contains(MissingFolder, StringComparison.OrdinalIgnoreCase))
        {
            return ([], true, null);
        }
        string reason = FirstLine(error) is { Length: > 0 } line ? line : FirstLine(output);
        if (exitCode != 0 || all.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
        {
            return ([], false, reason.Length > 0 ? reason : Format(ExitedWith, exitCode));
        }
        List<string> names = Lines(output).Select(item => item.Trim()).Where(item => item.Length > 0 && !item.Contains('/')).ToList();
        return (names, false, null);
    }

    public static bool IsVersionLine(string output) => FirstLine(output).StartsWith(VersionPrefix, StringComparison.Ordinal);

    public static string FirstLine(string text) => Lines(text).Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? string.Empty;

    // ADB_FAILED's sentence for a run that did not succeed: adb's last error line, the timeout, or the exit code.
    public static string FailedSentence(string command, AndroidDebugBridgeRun run, TimeSpan timeout)
    {
        string lastError = Lines(run.Error + "\n" + run.Output).Select(line => line.Trim()).LastOrDefault(line => line.Length > 0) ?? string.Empty;
        string reason = !run.Started ? NotStarted
            : run.TimedOut ? Format(TimedOut, (int)timeout.TotalSeconds)
            : lastError.Length > 0 ? lastError
            : Format(ExitedWith, run.ExitCode);
        return Format(Failed, command, reason);
    }

    // ADB_FAILED's sentence for a pull whose copy does not have the size the phone reported.
    public static string SizeSentence(string remote, long copied, long expected) => Format(Failed, PullWord + " " + remote, Format(SizeDiffers, copied, expected));

    // ADB_FAILED's sentence for a pulled copy that has the right size but could not be read back to be hashed.
    public static string UnreadableCopySentence(string remote) => Format(Failed, PullWord + " " + remote, CopyUnreadable);

    // ADB_FAILED's sentence for a remote path the launcher will not send to the phone's shell (it holds a quote or a line break).
    public static string UnquotableSentence(string remote) => Format(Failed, "shell stat " + remote, NotQuotable);

    // ADB_FAILED's sentence when "stat" reports a size above the largest file the launcher copies (4 GiB, as for an archive entry); null otherwise.
    public static string? SizeProblem(IReadOnlyList<string> arguments, long size)
    {
        return size > MaximumFileBytes ? Format(Failed, Label(arguments), Format(SizeTooLarge, size)) : null;
    }

    private static IEnumerable<string> Lines(string text) => text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');

    private static string Format(string template, params object[] values) => string.Format(CultureInfo.InvariantCulture, template, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidPhoneActions.cs and launcher/Core/Actions/AndroidActions.cs)
}
