// FILE: launcher/Tests/Rules/ApkRulesTests.cs
// WHAT: Tests the APK rules: no file and a name not ending in .apk are INVALID_ARGUMENT, a missing file NOT_FOUND, an existing .apk (any case) accepted; the record keeps the path, upper-cases the hash and takes the time passed in.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/ApkRules.cs, launcher/Core/Shapes/ApkRecord.cs, launcher/Core/Shapes/ErrorCode.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class ApkRulesTests
{
    [Fact]
    public void WhichFilesAreRecorded()
    {
        Assert.Equal(ErrorCode.InvalidArgument, ApkRules.Refusal(null, false)!.Value.Code);
        Assert.Equal(ErrorCode.InvalidArgument, ApkRules.Refusal("  ", false)!.Value.Code);
        Assert.Equal(ErrorCode.InvalidArgument, ApkRules.Refusal("C:\\game.zip", true)!.Value.Code);
        Assert.Equal(ErrorCode.NotFound, ApkRules.Refusal("C:\\missing.apk", false)!.Value.Code);
        Assert.Null(ApkRules.Refusal("C:\\Game.APK", true));
    }

    [Fact]
    public void TheRecord()
    {
        DateTimeOffset now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(new ApkRecord("C:\\eeh.apk", "AB12", 10, now), ApkRules.RecordOf("C:\\eeh.apk", "ab12", 10, now));
    }
}
