// FILE: launcher/Tests/Shapes/ErrorCodeTests.cs
// WHAT: Tests that every ErrorCode serializes to its UPPER_SNAKE_CASE wire name and reads back (BUILD_PROMPT 7.1).
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/ErrorCode.cs

using System.Text.Json;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class ErrorCodeTests
{
    [Theory]
    [InlineData(ErrorCode.GameRunning, "GAME_RUNNING")]
    [InlineData(ErrorCode.NotFound, "NOT_FOUND")]
    [InlineData(ErrorCode.InvalidArgument, "INVALID_ARGUMENT")]
    [InlineData(ErrorCode.UnknownCommand, "UNKNOWN_COMMAND")]
    [InlineData(ErrorCode.Internal, "INTERNAL")]
    [InlineData(ErrorCode.InstallNotFound, "INSTALL_NOT_FOUND")]
    [InlineData(ErrorCode.BaselineMissing, "BASELINE_MISSING")]
    [InlineData(ErrorCode.BaselineInvalid, "BASELINE_INVALID")]
    [InlineData(ErrorCode.PythonMissing, "PYTHON_MISSING")]
    [InlineData(ErrorCode.UnityPyMissing, "UNITYPY_MISSING")]
    [InlineData(ErrorCode.PythonModuleMissing, "PYTHON_MODULE_MISSING")]
    [InlineData(ErrorCode.ArtSourceMissing, "ART_SOURCE_MISSING")]
    [InlineData(ErrorCode.ArtFormatUnsupported, "ART_FORMAT_UNSUPPORTED")]
    [InlineData(ErrorCode.ArtExtractionFailed, "ART_EXTRACTION_FAILED")]
    [InlineData(ErrorCode.Cancelled, "CANCELLED")]
    [InlineData(ErrorCode.OriginalMissing, "ORIGINAL_MISSING")]
    [InlineData(ErrorCode.PatcherMissing, "PATCHER_MISSING")]
    [InlineData(ErrorCode.PatchFailed, "PATCH_FAILED")]
    [InlineData(ErrorCode.BackupFailed, "BACKUP_FAILED")]
    [InlineData(ErrorCode.BackupNotFound, "BACKUP_NOT_FOUND")]
    [InlineData(ErrorCode.BackupDamaged, "BACKUP_DAMAGED")]
    [InlineData(ErrorCode.GameWriteFailed, "GAME_WRITE_FAILED")]
    [InlineData(ErrorCode.VerifyMismatch, "VERIFY_MISMATCH")]
    [InlineData(ErrorCode.OperationInProgress, "OPERATION_IN_PROGRESS")]
    [InlineData(ErrorCode.ProfileNotFound, "PROFILE_NOT_FOUND")]
    [InlineData(ErrorCode.ProfileActive, "PROFILE_ACTIVE")]
    [InlineData(ErrorCode.ProfileLast, "PROFILE_LAST")]
    [InlineData(ErrorCode.ProfileNameInvalid, "PROFILE_NAME_INVALID")]
    [InlineData(ErrorCode.ProfileNameTaken, "PROFILE_NAME_TAKEN")]
    [InlineData(ErrorCode.SaveNotFound, "SAVE_NOT_FOUND")]
    [InlineData(ErrorCode.SaveBackupFailed, "SAVE_BACKUP_FAILED")]
    [InlineData(ErrorCode.SaveWriteFailed, "SAVE_WRITE_FAILED")]
    [InlineData(ErrorCode.RegistryFailed, "REGISTRY_FAILED")]
    [InlineData(ErrorCode.RecoveryPending, "RECOVERY_PENDING")]
    [InlineData(ErrorCode.SaveLocationInvalid, "SAVE_LOCATION_INVALID")]
    [InlineData(ErrorCode.PatchNotReady, "PATCH_NOT_READY")]
    [InlineData(ErrorCode.GameStartFailed, "GAME_START_FAILED")]
    [InlineData(ErrorCode.ReshadeNotInstalled, "RESHADE_NOT_INSTALLED")]
    [InlineData(ErrorCode.ReshadeConflict, "RESHADE_CONFLICT")]
    [InlineData(ErrorCode.DisplayInvalid, "DISPLAY_INVALID")]
    [InlineData(ErrorCode.AndroidSourceInvalid, "ANDROID_SOURCE_INVALID")]
    [InlineData(ErrorCode.AndroidPackageMismatch, "ANDROID_PACKAGE_MISMATCH")]
    [InlineData(ErrorCode.AndroidVersionExists, "ANDROID_VERSION_EXISTS")]
    [InlineData(ErrorCode.DiskFull, "DISK_FULL")]
    [InlineData(ErrorCode.AdbNotFound, "ADB_NOT_FOUND")]
    [InlineData(ErrorCode.AdbNoDevice, "ADB_NO_DEVICE")]
    [InlineData(ErrorCode.AdbSeveralDevices, "ADB_SEVERAL_DEVICES")]
    [InlineData(ErrorCode.AdbUnauthorized, "ADB_UNAUTHORIZED")]
    [InlineData(ErrorCode.AdbDeviceOffline, "ADB_DEVICE_OFFLINE")]
    [InlineData(ErrorCode.AdbPackageNotInstalled, "ADB_PACKAGE_NOT_INSTALLED")]
    [InlineData(ErrorCode.AdbFailed, "ADB_FAILED")]
    [InlineData(ErrorCode.FlagsUnsupported, "FLAGS_UNSUPPORTED")]
    [InlineData(ErrorCode.FlagsWriteFailed, "FLAGS_WRITE_FAILED")]
    [InlineData(ErrorCode.ModInvalid, "MOD_INVALID")]
    [InlineData(ErrorCode.ModUnsupported, "MOD_UNSUPPORTED")]
    [InlineData(ErrorCode.ModNotFound, "MOD_NOT_FOUND")]
    [InlineData(ErrorCode.ModVersionExists, "MOD_VERSION_EXISTS")]
    [InlineData(ErrorCode.ModConflict, "MOD_CONFLICT")]
    [InlineData(ErrorCode.ModDependency, "MOD_DEPENDENCY")]
    [InlineData(ErrorCode.ModGameVersion, "MOD_GAME_VERSION")]
    [InlineData(ErrorCode.ModBlocked, "MOD_BLOCKED")]
    [InlineData(ErrorCode.ModDamaged, "MOD_DAMAGED")]
    [InlineData(ErrorCode.ModInstallMismatch, "MOD_INSTALL_MISMATCH")]
    [InlineData(ErrorCode.ModRecordInvalid, "MOD_RECORD_INVALID")]
    [InlineData(ErrorCode.ModApplyFailed, "MOD_APPLY_FAILED")]
    [InlineData(ErrorCode.RepositoryInvalid, "REPOSITORY_INVALID")]
    [InlineData(ErrorCode.RepositoryUnreachable, "REPOSITORY_UNREACHABLE")]
    [InlineData(ErrorCode.RepositoryNotFound, "REPOSITORY_NOT_FOUND")]
    [InlineData(ErrorCode.RepositoryDownloadMismatch, "REPOSITORY_DOWNLOAD_MISMATCH")]
    public void EachCodeWritesAndReadsItsWireName(ErrorCode code, string wireName)
    {
        string json = JsonSerializer.Serialize(code);

        Assert.Equal($"\"{wireName}\"", json);
        Assert.Equal(code, JsonSerializer.Deserialize<ErrorCode>(json));
    }

    [Fact]
    public void EveryMemberHasAnUpperSnakeCaseWireName()
    {
        foreach (ErrorCode code in Enum.GetValues<ErrorCode>())
        {
            string wireName = JsonSerializer.Deserialize<string>(JsonSerializer.Serialize(code))!;

            Assert.Matches(new Regex("^[A-Z]+(_[A-Z]+)*$"), wireName);
        }
    }
}
