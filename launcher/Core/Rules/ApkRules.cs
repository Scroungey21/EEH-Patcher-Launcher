// FILE: launcher/Core/Rules/ApkRules.cs
// WHAT: Pure decisions of the Android APK record (BUILD_PROMPT 5.1 Android, 11 phase 9 not built yet): which chosen file apk-record accepts, and the record it writes (path, SHA-256, size, time; the file itself is never opened as an archive, copied or changed).
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ApkRecord.cs, launcher/Core/Shapes/ErrorCode.cs
// EDIT HERE: the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ApkRules
{
    private const string Extension = ".apk";
    private const string EmptyMessage = "Give the APK file to record as \"file\". Nothing was recorded.";
    private const string ExtensionMessage = "{0} is not an .apk file. Nothing was recorded.";
    private const string MissingMessage = "There is no file {0}. Nothing was recorded.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // INVALID_ARGUMENT for no file or a name not ending in .apk (case ignored), NOT_FOUND when it does not exist; null when it may be recorded.
    public static (ErrorCode Code, string Message)? Refusal(string? file, bool exists)
    {
        if (string.IsNullOrWhiteSpace(file))
        {
            return (ErrorCode.InvalidArgument, EmptyMessage);
        }
        if (!file.Trim().EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            return (ErrorCode.InvalidArgument, string.Format(ExtensionMessage, file));
        }
        return exists ? null : (ErrorCode.NotFound, string.Format(MissingMessage, file));
    }

    // The record of a chosen file: its full path, upper-case SHA-256, size and the time it was recorded (passed in).
    public static ApkRecord RecordOf(string fullPath, string sha256, long size, DateTimeOffset now)
    {
        return new ApkRecord(fullPath, sha256.ToUpperInvariant(), size, now);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidActions.cs and launcher/Tests/Rules/ApkRulesTests.cs)
}
