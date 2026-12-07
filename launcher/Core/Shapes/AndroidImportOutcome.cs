// FILE: launcher/Core/Shapes/AndroidImportOutcome.cs
// WHAT: What an Android import did to <data folder>\android\<versionCode>\ (BUILD_PROMPT 5.1.1 re-import and replace): a new build, nothing (the same build again, or only some of its files again), a build completed with files it lacked, a damaged stored build repaired from the same files, or a build replaced after the user agreed.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Decided by AndroidImportRules from the stored build's key and the new one's, and whether the stored files are intact: equal keys over an intact store
// are Unchanged (the folder and build.json are not touched), and so are new files that are all byte-identical stored files (a subset, such as the APK
// alone again); equal keys over a damaged store (a stored file missing or changed) are Repaired; a new key that keeps every stored file byte-identical
// and only adds files (the OBB added after an APK-only or adb import) is Completed; any other difference is ANDROID_VERSION_EXISTS unless the caller
// passed replace, then Replaced.
[JsonConverter(typeof(JsonStringEnumConverter<AndroidImportOutcome>))]
public enum AndroidImportOutcome
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // No build had this version code; the folder was created.
    [JsonStringEnumMemberName("imported")]
    Imported,

    // The same build (or a subset of its files) was already imported intact; nothing was written (the copy made in the temporary folder was removed).
    [JsonStringEnumMemberName("unchanged")]
    Unchanged,

    // The stored build gained files it lacked (every stored file kept byte-identical).
    [JsonStringEnumMemberName("completed")]
    Completed,

    // replace was passed: the stored build was set aside, the new one moved in, the old one deleted.
    [JsonStringEnumMemberName("replaced")]
    Replaced,

    // The same build again while a stored file was missing or changed on disk: the store was replaced by the fresh copies, which build.json describes.
    [JsonStringEnumMemberName("repaired")]
    Repaired,
}
