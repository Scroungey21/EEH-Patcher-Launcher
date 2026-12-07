// FILE: launcher/App/Screens/HomeAndroidWording.cs
// WHAT: The pure sentences of Home's Android cluster (BUILD_PROMPT 5.1 Android): the waiting line, the APK picker's title and button name, the reading line, the line naming the recorded APK and the start of its SHA-256, and the cluster's no-result and stopped sentences.
// ROLE: Screens
// TALKS TO: launcher/Core/Shapes/ApkRecord.cs
// EDIT HERE: the concept's texts are the constants in SETUP (launcher/concept/launcher-concept.html, the Android Home state).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class HomeAndroidWording
{
    public const string AndroidLine = "Waiting for the Android build. Choose its APK so it can be inspected, patched and tested. Windows keeps working meanwhile.";
    public const string ApkPickerTitle = "Choose the Android APK";
    public const string ApkReadingLine = "Reading the APK";
    public const string ApkName = "Choose APK file";
    public const string NoResult = "Recording the APK returned no result.";
    private const string ApkRecordedLine = "Recorded {0} (SHA-256 {1}…). The Android pipeline is not built yet.";
    private const int ShortHash = 12;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // "Recorded eeh.apk (SHA-256 0123456789ab…). The Android pipeline is not built yet."
    public static string ApkLine(ApkRecord record)
    {
        string name = record.Path[(record.Path.LastIndexOfAny(['\\', '/']) + 1)..];
        string hash = record.Sha256[..Math.Min(ShortHash, record.Sha256.Length)].ToLowerInvariant();
        return string.Format(CultureInfo.InvariantCulture, ApkRecordedLine, name, hash);
    }

    public static string StoppedSentence(string problem) => $"Recording the APK stopped: {problem}";

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/HomeAndroidSection.axaml.cs calls these)
}
