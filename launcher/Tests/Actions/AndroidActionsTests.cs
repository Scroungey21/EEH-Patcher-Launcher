// FILE: launcher/Tests/Actions/AndroidActionsTests.cs
// WHAT: Tests apk-record on a scratch file: a .apk is recorded with its full path, SHA-256 and size in the test data folder's android\apk.json and read back, the file itself unchanged; a missing file is NOT_FOUND, another extension, no file or a file held open without sharing INVALID_ARGUMENT, and nothing is recorded for them.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/AndroidActions.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ApkArguments.cs, launcher/Core/Shapes/ApkRecord.cs, launcher/Core/Shapes/ErrorCode.cs

using System.Security.Cryptography;
using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class AndroidActionsTests
{
    [Fact]
    public void AnApkIsRecordedAndReadBack()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"eeh-apk-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            byte[] bytes = "not really an android package"u8.ToArray();
            string file = Path.Combine(folder, "eeh.apk");
            File.WriteAllBytes(file, bytes);
            ActionResult result = AndroidActions.RecordApk(new ApkArguments(file));
            Assert.True(result.Ok, result.Error?.Message);
            var record = (ApkRecord)result.Data![AndroidActions.ApkKey]!;
            Assert.Equal((file, Convert.ToHexString(SHA256.HashData(bytes)), (long)bytes.Length), (record.Path, record.Sha256, record.Size));
            Assert.Equal(record, AndroidActions.ReadApk().Data![AndroidActions.ApkKey]);
            Assert.Equal(bytes, File.ReadAllBytes(file));
            Assert.Equal(ErrorCode.NotFound, AndroidActions.RecordApk(new ApkArguments(Path.Combine(folder, "missing.apk"))).Error!.Code);
            File.WriteAllBytes(Path.Combine(folder, "game.zip"), bytes);
            Assert.Equal(ErrorCode.InvalidArgument, AndroidActions.RecordApk(new ApkArguments(Path.Combine(folder, "game.zip"))).Error!.Code);
            Assert.Equal(ErrorCode.InvalidArgument, AndroidActions.RecordApk(new ApkArguments()).Error!.Code);
            // Review finding 27: a file another program holds open without sharing is INVALID_ARGUMENT with a reason, not INTERNAL.
            string locked = Path.Combine(folder, "locked.apk");
            File.WriteAllBytes(locked, bytes);
            using (var open = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                ActionResult refused = AndroidActions.RecordApk(new ApkArguments(locked));
                Assert.Equal(ErrorCode.InvalidArgument, refused.Error!.Code);
                Assert.Contains("could not be read", refused.Error.Message);
            }
            Assert.Equal(record, AndroidFolderConnection.ReadRecord());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
            File.Delete(AndroidFolderConnection.RecordPath);
        }
    }
}
