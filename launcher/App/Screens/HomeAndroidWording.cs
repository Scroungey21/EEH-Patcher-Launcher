// FILE: launcher/App/Screens/HomeAndroidWording.cs
// WHAT: The pure sentences of Home's Android cluster and its import sheet (BUILD_PROMPT 5.1, 5.1.1): the waiting line, the imported-build lines, the sheet's titles and bodies, the five sources' names, sub-lines, field names and picker titles, the phone rows and the reason no phone is ready, the progress step words and amounts, the result lines and the checks it states, and the replace and remove questions; sizes in decimal units ("187 MB") so the progress, the result and the remove question agree.
// ROLE: Screens
// TALKS TO: launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidWarningKind.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/AndroidCompatibilityReport.cs, launcher/Core/Shapes/AndroidDeviceCompatibility.cs
// EDIT HERE: every fixed sentence is a constant in SETUP; the warnings' own sentences come from the core (AndroidWarning.Message) and are shown as written; the step words are the core's wire values (AndroidActions.ReadingStep and the others), never repeated here.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class HomeAndroidWording
{
    public const string WaitingLine = "Waiting for the Android build. Add it from an APK, an XAPK, separate files, a folder or your phone so it can be inspected, patched and tested. Windows keeps working meanwhile.";
    public const string PatchLine = "Offline export supports Android 1.6.7 with its main OBB.";
    public const string ExportWord = "Export offline APK";
    public const string ExportBody = "Include the expansion for a single APK. Android won't replace the publisher's app with a locally signed APK. Use a separate emulator or device to keep the original.";
    public const string ExportRunning = "Building and signing the APK…";
    public const string ExportDone = "The signed Android export is ready.";
    public const string ExportFailed = "The Android export could not be completed.";
    public const string AddName = "Add the Android build";
    public const string AddObbName = "Add the OBB file";
    public const string CompatibilityWord = "Check device compatibility";
    public const string CompatibilityTitle = "Android device compatibility";
    public const string CompatibilityRunning = "Checking connected devices…";
    public const string CompatibilityUnavailable = "The compatibility report is unavailable.";
    public const string SheetBody = "Choose where the build comes from. The launcher only reads your files; it never changes them.";
    public const string ImportWord = "Import";
    public const string StopWord = "Stop";
    public const string StoppingWord = "Stopping";
    public const string DoneWord = "Done";
    public const string CancelWord = "Cancel";
    public const string BrowseWord = "Browse…";
    public const string RefreshWord = "Refresh";
    public const string ChooseAdbWord = "Choose adb.exe…";
    public const string RemoveWord = "Remove";
    public const string ImportingTitle = "Importing the Android build";
    public const string ReplaceTitle = "Replace the imported build?";
    public const string ReplaceWord = "Replace";
    public const string RemoveConfirmWord = "Remove build";
    public const string BuildsTitle = "Imported builds";
    public const string ChecksName = "What was checked";
    public const string ProgressName = "Import progress";
    public const string PhoneFinding = "Looking for adb and the phone…";
    public const string NoPhone = "No phone is connected over USB with USB debugging on. Connect it, allow USB debugging, then Refresh.";
    public const string ObbHint = "The APKs already imported are listed. Add the OBB file's path after them, or use Browse.";
    public const string NoResult = "The import returned no result.";
    public const string FilesSeparator = "; ";
    private const string CopyingBody = "Copying the files into the launcher's data folder. Stop leaves nothing behind.";
    private const string PullingBody = "Pulling the files from the phone into the launcher's data folder. Stop leaves nothing behind.";
    private const string BuildLineFormat = "Android build {0} (version code {1}) is imported.";
    private const string AddObbNameFormat = "Add the OBB file for Android build {0}";
    private const string RemoveTitleFormat = "Remove Android build {0}?";
    private const string RemoveBodyFormat = "Delete the imported Android build {0} ({1}) from the launcher's data folder? Your own APK, XAPK or OBB files are not touched.";
    private const string RemovedFormat = "Removed Android build {0}.";
    private const string RowLineFormat = "Version code {0}, {1}, from {2}";
    private const string AdbFoundFormat = "adb: {0} ({1})";
    private const string NotReadyFormat = "No phone is ready: {0}.";
    private const double Kilo = 1000;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // "Android build 1.6.7 (version code 914) is imported."
    public static string BuildLine(AndroidBuild build) => string.Format(CultureInfo.InvariantCulture, BuildLineFormat, build.VersionName, build.VersionCode);

    // Home's own "Add the OBB file" for UI Automation, so it never shares its name with the sheet's confirm button of the same word.
    public static string AddObbNameFor(AndroidBuild build) => string.Format(CultureInfo.InvariantCulture, AddObbNameFormat, build.VersionName);

    // The five sources in the sheet's order: the source word, its line under it, the path field's screen-reader name and the picker's title.
    public static (string Title, string Line, string Field, string Picker) SourceWords(AndroidSourceKind kind) => kind switch
    {
        AndroidSourceKind.Apk => ("APK file", "One .apk; the OBB next to it is found too", "APK file path", "Choose the APK file"),
        AndroidSourceKind.Xapk => ("XAPK file", "One .xapk holding the APK and its OBB", "XAPK file path", "Choose the XAPK file"),
        AndroidSourceKind.Files => ("Separate files", "One APK and its OBB files, picked together", "APK and OBB file paths, separated by semicolons", "Choose the APK and OBB files"),
        AndroidSourceKind.Folder => ("Folder", "A folder holding the APK and its OBB", "Folder path", "Choose the folder"),
        _ => ("Phone over USB", "Needs adb and USB debugging on the phone", "Phone", "Phone"),
    };

    // The importing sheet's body: the phone source pulls, every other source copies.
    public static string ImportingBody(AndroidSourceKind kind) => kind == AndroidSourceKind.Adb ? PullingBody : CopyingBody;

    // "SM G973F (R58M12ABCDE)": adb's model with spaces, and the serial so two phones of one model can be told apart (shown only, never stored).
    public static string PhoneName(AndroidDevice device) =>
        device.Model is null ? device.Serial : $"{device.Model.Replace('_', ' ')} ({device.Serial})";

    // The state words under a phone row; only a ready phone can be imported from.
    public static string PhoneState(AndroidDevice device) => device.State switch
    {
        AndroidDeviceState.Ready => "Ready",
        AndroidDeviceState.Unauthorized => "Waiting for you: unlock the phone and accept \"Allow USB debugging?\"",
        AndroidDeviceState.Offline => "Offline: reconnect the cable or turn USB debugging off and on",
        _ => $"Not ready ({device.StateText})",
    };

    public static string CompatibilityText(AndroidCompatibilityReport report)
    {
        string verified = report.ApkAbis.Count > 0 ? string.Join(", ", report.ApkAbis) : "none verified";
        var lines = new List<string>
        {
            $"Build {report.VersionCode} APK native ABIs: {verified}.\n" +
            $"Minimum SDK: {SdkLevel(report.MinimumSdk)}. Target SDK: {SdkLevel(report.TargetSdk)}.",
        };
        if (report.UnverifiedApkAbis is { Count: > 0 } unverified)
        {
            lines.Add($"APK library headers could not be verified for {string.Join(", ", unverified)}.");
        }
        if (report.DeviceCheckProblem is { } problem)
        {
            lines.Add(problem);
        }
        else if (report.Devices.Count == 0)
        {
            lines.Add("No connected devices were found. Connect a device with USB debugging or start an emulator, then check again.");
        }
        lines.AddRange(report.Devices.Select(CompatibilityDeviceText));
        lines.Add("These are standard fresh-install checks. Other installation requirements and gameplay still need testing.");
        return string.Join("\n\n", lines);
    }

    private static string CompatibilityDeviceText(AndroidDeviceCompatibility check)
    {
        string api = check.ApiLevel is int level ? $" (API {level})" : string.Empty;
        string status = check.AbiMatch switch
        {
            true => $"ABI match: {string.Join(", ", check.MatchingAbis)}.",
            false => "No matching native ABI.",
            null => check.Problem ?? "Device ABI support is unknown.",
        };
        string advertised = check.DeviceAbis.Count > 0 ? $"\nDevice ABIs: {string.Join(", ", check.DeviceAbis)}." : string.Empty;
        return $"{PhoneName(check.Device)}{api}: {CompatibilityVerdict(check)}\n{status}{advertised}\n{SdkStatus(check)}";
    }

    private static string CompatibilityVerdict(AndroidDeviceCompatibility check) =>
        (check.AbiMatch, check.MinimumSdkMet, check.TargetSdkPolicyMet) switch
        {
            (true, true, true) => "Fresh-install preflight passed.",
            (false, _, _) or (_, false, _) or (_, _, false) => "Fresh-install preflight failed.",
            _ => "Fresh-install preflight incomplete.",
        };

    private static string SdkLevel(int? level) => level?.ToString(CultureInfo.InvariantCulture) ?? "unknown";

    private static string SdkStatus(AndroidDeviceCompatibility check)
    {
        string minimum = check.MinimumSdkMet switch
        {
            true => "Minimum SDK met.",
            false => "Device API is below the APK's minimum SDK.",
            null => "Minimum SDK check unknown.",
        };
        string policy = check.TargetSdkPolicyMet switch
        {
            true => "Standard target SDK policy met.",
            false => $"Fresh install requires target SDK {SdkLevel(check.MinimumInstallTargetSdk)} or higher.",
            null => "Target SDK policy check unknown.",
        };
        return $"{minimum} {policy}";
    }

    // The sentence added to the adb line when phones are listed but none is ready: "No phone is ready: SM G973F (R58M) is waiting for you: unlock ...".
    public static string? NotReadyLine(IReadOnlyList<AndroidDevice> phones)
    {
        if (phones.Count == 0 || phones.Any(phone => phone.State == AndroidDeviceState.Ready))
        {
            return null;
        }
        string reasons = string.Join("; ", phones.Select(phone => $"{PhoneName(phone)} is {Lower(PhoneState(phone))}"));
        return string.Format(CultureInfo.InvariantCulture, NotReadyFormat, reasons);
    }

    private static string Lower(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    // "adb: C:\...\adb.exe (Android Debug Bridge version 1.0.41)".
    public static string AdbLine(SdkTool adb) => string.Format(CultureInfo.InvariantCulture, AdbFoundFormat, adb.Path, adb.Version);

    // The step words of a progress line, which change only when the step changes (the polite live line): "Copying the files", "Checking the build".
    public static string StepWords(string step) => step switch
    {
        AndroidActions.ReadingStep => "Reading the source",
        AndroidActions.CopyingStep => "Copying the files",
        AndroidActions.PullingStep => "Pulling from the phone",
        AndroidActions.CheckingStep => "Checking the build",
        AndroidActions.StoringStep => "Storing the build",
        _ => step,
    };

    // The amounts of a byte step ("84 of 187 MB", KiB from the core shown in decimal units); empty for the steps that count files or stages.
    public static string AmountLine(ProgressLine line) =>
        line.Step is AndroidActions.CopyingStep or AndroidActions.PullingStep ? Amounts(line.Done * 1024L, line.Total * 1024L) : string.Empty;

    // The result's title and first line per outcome.
    public static (string Title, string Line) Outcome(AndroidImportOutcome outcome, AndroidBuild build)
    {
        string version = $"{build.VersionName} (version code {build.VersionCode.ToString(CultureInfo.InvariantCulture)})";
        return outcome switch
        {
            AndroidImportOutcome.Unchanged => ("Already imported", $"Version {version} was already imported with these files. Nothing was changed."),
            AndroidImportOutcome.Completed => ("Android build completed", $"Version {version} now has the files it lacked."),
            AndroidImportOutcome.Replaced => ("Android build replaced", $"Version {version} was replaced with the files you chose."),
            AndroidImportOutcome.Repaired => ("Android build repaired", $"A stored file of version {version} was missing or damaged; the build was stored again from your files."),
            _ => ("Android build imported", $"Version {version} is stored in the launcher's data folder."),
        };
    }

    // The checks the import passed, in plain words, for the result; a warning about the OBB replaces its line (the warning says what is wrong instead).
    public static IReadOnlyList<string> Checks(AndroidBuild build)
    {
        var lines = new List<string> { $"Package {build.Package}, version code {build.VersionCode.ToString(CultureInfo.InvariantCulture)}, read from the APK" };
        bool obbWarned = build.Warnings.Any(warning => warning.Code is AndroidWarningKind.MainObbMissing or AndroidWarningKind.ObbVersionMismatch);
        if (!obbWarned)
        {
            lines.Add($"OBB matches version code {build.VersionCode.ToString(CultureInfo.InvariantCulture)}");
        }
        int splits = build.Files.Count(file => file.Role == AndroidFileRole.Split);
        lines.Add(splits == 0 ? "No split APKs" : splits == 1 ? "1 split APK kept with the base" : $"{splits} split APKs kept with the base");
        lines.Add("Every file's SHA-256 recorded");
        return lines;
    }

    // "base.apk, 25 MB".
    public static string FileLine(AndroidBuildFile file) => $"{file.Name}, {Size(file.Size)}";

    // One imported build's row: "Android build 1.6.7" and "Version code 914, 187 MB, from Elements.xapk".
    public static (string Title, string Line) BuildRow(AndroidBuild build) =>
        ($"Android build {build.VersionName}",
         string.Format(CultureInfo.InvariantCulture, RowLineFormat, build.VersionCode, Size(TotalSize(build)), build.Source.Description));

    public static (string Title, string Body) RemoveQuestion(AndroidBuild build) =>
        (string.Format(CultureInfo.InvariantCulture, RemoveTitleFormat, build.VersionName),
         string.Format(CultureInfo.InvariantCulture, RemoveBodyFormat, build.VersionName, Size(TotalSize(build))));

    public static string RemovedLine(AndroidBuild build) => string.Format(CultureInfo.InvariantCulture, RemovedFormat, build.VersionName);

    public static string StoppedSentence(string problem) => $"The Android import stopped: {problem}";

    public static long TotalSize(AndroidBuild build) => build.Files.Sum(file => file.Size);

    // Decimal units, as Explorer's own "MB" reads for these sizes: 25,397,896 bytes is "25 MB", 400,000 is "400 kB", 3,480 is "3.5 kB". The core's DISK_FULL
    // sentence keeps its own one-decimal "186.6 MB" (AndroidImportRules.SizeText) on purpose: a free-space shortfall needs the decimal.
    public static string Size(long bytes)
    {
        (double divisor, string unit) = Unit(bytes);
        return divisor == 1 ? $"{bytes.ToString(CultureInfo.InvariantCulture)} {unit}" : $"{Scaled(bytes, divisor)} {unit}";
    }

    // "84 of 187 MB": both amounts in the total's unit.
    public static string Amounts(long doneBytes, long totalBytes)
    {
        (double divisor, string unit) = Unit(totalBytes);
        return $"{Scaled(doneBytes, divisor)} of {Scaled(totalBytes, divisor)} {unit}";
    }

    private static (double Divisor, string Unit) Unit(long bytes) =>
        bytes >= Kilo * Kilo * Kilo ? (Kilo * Kilo * Kilo, "GB") : bytes >= Kilo * Kilo ? (Kilo * Kilo, "MB") : bytes >= Kilo ? (Kilo, "kB") : (1, "bytes");

    // Whole numbers from 10 up, one decimal below ("2.5 MB").
    private static string Scaled(long bytes, double divisor)
    {
        double value = bytes / divisor;
        string format = value < 10 && divisor > 1 ? "0.#" : "0";
        return Math.Round(value, value < 10 ? 1 : 0, MidpointRounding.AwayFromZero).ToString(format, CultureInfo.InvariantCulture);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/HomeAndroidSection.axaml.cs and launcher/App/Screens/HomeAndroidImportSection.axaml.cs call these)
}
