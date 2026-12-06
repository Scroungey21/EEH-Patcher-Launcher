// FILE: launcher/Tests/Rules/LogRulesTests.cs
// WHAT: Tests of the pure log rules: line kinds from real lines of the three logs, keeping the last lines of a long log, and case-insensitive, non-overlapping filter matches.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/LogRules.cs, launcher/Core/Shapes/LogLine.cs, launcher/Core/Shapes/LogLineKind.cs
// EDIT HERE: the classification rows are real lines from output_log.txt, patcher.log and launcher.log (2026-12-06).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public sealed class LogRulesTests
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: each test reads its own rows)

    // ===== 3. RUN: what executes when this file is used =====
    [Theory]
    [InlineData("[report] 81 applied, 1 no-op, 0 failed", LogLineKind.Ok)]
    [InlineData("[validate] all branch/switch/handler targets present, no short-branch overflow.", LogLineKind.Ok)]
    [InlineData("[NetGuard] blocked http://example.invalid/api", LogLineKind.Warn)]
    [InlineData("NullReferenceException: Object reference not set to an instance of an object", LogLineKind.Warn)]
    [InlineData("[patch] SomePatch: no-op (already in place)", LogLineKind.Warn)]
    [InlineData("Platform assembly: H:\\game\\epic_Data\\Managed\\UnityEngine.dll (this message is harmless)", LogLineKind.Dim)]
    [InlineData("Loading H:\\game\\epic_Data\\Managed\\Assembly-CSharp.dll into Unity Child Domain", LogLineKind.Dim)]
    [InlineData("(Filename: C:/BuildAgent/work/d63dfc6385190b60/artifacts/StandalonePlayerGenerated/UnityEngineDebug.cpp Line: 49)", LogLineKind.Dim)]
    [InlineData("   ", LogLineKind.Dim)]
    [InlineData("[patch] AlertManager.ShowLoadingAlert -> no-op x2 (kills stuck loading overlays)", LogLineKind.Plain)]
    [InlineData("Patch_Connection_ShowReconnectAlert: no-op (target method absent, ISS-003)", LogLineKind.Warn)]
    [InlineData("[patch] ApplyOfflineLogin: applied", LogLineKind.Plain)]
    [InlineData("Initialize engine version: 4.6.3f1 (4753d8b6ef2b)", LogLineKind.Plain)]
    [InlineData("2026-12-06 10:36:52.585 +00:00 PatchActions.GetPatchState: PatchedVerified, live 7DEA6F83", LogLineKind.Ok)]
    public void ClassifiesRealLines(string line, LogLineKind expected)
    {
        Assert.Equal(expected, LogRules.Classify(line));
    }

    [Fact]
    public void KeepsTheLastLinesAndDropsTheEmptyPieceAfterTheLastNewline()
    {
        string text = string.Join("\r\n", Enumerable.Range(1, 10).Select(number => $"line {number}")) + "\r\n";
        (IReadOnlyList<LogLine> lines, bool truncated) = LogRules.Lines(text, 4);
        Assert.True(truncated);
        Assert.Equal(["line 7", "line 8", "line 9", "line 10"], lines.Select(line => line.Text));
        (IReadOnlyList<LogLine> all, bool cut) = LogRules.Lines(text, 100);
        Assert.False(cut);
        Assert.Equal(10, all.Count);
        Assert.Empty(LogRules.Lines(string.Empty, 10).Lines);
    }

    // A line without breaks (a 20 MB one in the review) is cut to MaximumLineLength characters ending with an ellipsis.
    [Fact]
    public void ALongLineIsCutWithAnEllipsis()
    {
        string line = new('x', LogRules.MaximumLineLength * 3);

        LogLine kept = Assert.Single(LogRules.Lines(line, 10).Lines);

        Assert.Equal(LogRules.MaximumLineLength, kept.Text.Length);
        Assert.EndsWith("…", kept.Text);
        Assert.Equal("short", Assert.Single(LogRules.Lines("short", 10).Lines).Text);
    }

    public static TheoryData<string, byte[], string> Encodings() => new()
    {
        { "UTF-8 with BOM", [0xEF, 0xBB, 0xBF, .. "héllo\n"u8], "héllo\n" },
        { "UTF-8 without BOM", [.. "héllo\n"u8], "héllo\n" },
        { "Latin-1 without BOM", [0x68, 0xE9, 0x6C, 0x6C, 0x6F, 0x0A], "héllo\n" },
        { "UTF-16 LE with BOM", [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("héllo\n")], "héllo\n" },
        { "UTF-16 LE without BOM", System.Text.Encoding.Unicode.GetBytes("hello there\n"), "hello there\n" },
        { "UTF-16 BE without BOM", System.Text.Encoding.BigEndianUnicode.GetBytes("hello there\n"), "hello there\n" },
    };

    // A whole small file: the encoding comes from the byte-order mark, the zero bytes of UTF-16, or strict UTF-8 with Latin-1 as the fallback (no U+FFFD, no NULs).
    [Theory]
    [MemberData(nameof(Encodings))]
    public void DecodesEachEncodingOfAWholeFile(string name, byte[] bytes, string expected)
    {
        Assert.True(expected == LogRules.Decode(bytes[..Math.Min(4, bytes.Length)], bytes, whole: true), name);
    }

    // The end of a larger file starts mid-line: that partial first line is dropped, also in UTF-16 (two bytes per line feed).
    [Fact]
    public void ThePartialFirstLineOfAnEndIsDropped()
    {
        byte[] utf8 = "tail of an earlier line\nsecond\nthird\n"u8.ToArray();
        Assert.Equal("second\nthird\n", LogRules.Decode([0xEF, 0xBB, 0xBF, 0x41], utf8, whole: false));
        byte[] utf16 = System.Text.Encoding.Unicode.GetBytes("partial\nsecond\n");
        Assert.Equal("second\n", LogRules.Decode([0xFF, 0xFE, 0x41, 0x00], utf16, whole: false));
        Assert.Equal(string.Empty, LogRules.Decode([0x41], "no line break at all"u8.ToArray(), whole: false));
    }

    [Fact]
    public void MatchesAreCaseInsensitiveAndDoNotOverlap()
    {
        Assert.Equal([(0, 2), (2, 2)], LogRules.Matches("aaaa", "AA"));
        Assert.Equal([(9, 5), (23, 5)],LogRules.Matches("[report] Error one and error two", "error"));
        Assert.Empty(LogRules.Matches("anything", string.Empty));
        Assert.Empty(LogRules.Matches("anything", "missing"));
    }

    [Fact]
    public void FilterKeepsMatchingLinesInOrderAndEveryLineForAnEmptyFilter()
    {
        LogLine[] lines = [new(LogLineKind.Plain, "Loading one"), new(LogLineKind.Plain, "two"), new(LogLineKind.Plain, "loading three")];
        var kept = LogRules.Filter(lines, "loading");
        Assert.Equal(["Loading one", "loading three"], kept.Select(pair => pair.Line.Text));
        Assert.All(kept, pair => Assert.Single(pair.Matches));
        Assert.Equal(3, LogRules.Filter(lines, string.Empty).Count);
    }
}
