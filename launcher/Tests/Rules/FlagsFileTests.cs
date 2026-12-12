// FILE: launcher/Tests/Rules/FlagsFileTests.cs
// WHAT: Tests the helper's strict eeh_flags.json reader (OfflineHelper/FlagsFile.cs, linked into the tests) case by case: a well-formed file gives its bools (a leading byte order mark and JSON whitespace accepted, escapes decoded, the last of a duplicate key wins, a non-bool value listed apart), and every malformed text (empty, not an object, trailing comma, text after the brace, a non-JSON literal, a bad escape, a raw control character, nesting too deep) counts as absent with a reason and no values.
// ROLE: Tests
// TALKS TO: OfflineHelper/FlagsFile.cs

using EEHOffline;
using Xunit;

namespace EEH.Tests;

public class FlagsFileTests
{
    [Fact]
    public void AnObjectOfBoolsReadsAsItsValues()
    {
        FlagsFile file = FlagsFile.Parse("{\"A\": true, \"B\": false}");
        Assert.True(file.Ok);
        Assert.True(file.Values["A"]);
        Assert.False(file.Values["B"]);
        Assert.Empty(file.NonBool);
    }

    [Fact]
    public void AnEmptyObjectReadsAsNoValues()
    {
        FlagsFile file = FlagsFile.Parse(" {\r\n\t} \n");
        Assert.True(file.Ok);
        Assert.Empty(file.Values);
    }

    [Fact]
    public void ALeadingByteOrderMarkIsAccepted()
    {
        FlagsFile file = FlagsFile.Parse("﻿{\"A\": true}");
        Assert.True(file.Ok);
        Assert.True(file.Values["A"]);
    }

    [Fact]
    public void AByteOrderMarkAnywhereElseIsMalformed()
    {
        Assert.False(FlagsFile.Parse(" ﻿{\"A\": true}").Ok);
    }

    [Fact]
    public void EscapesInKeysAreDecoded()
    {
        FlagsFile file = FlagsFile.Parse("{\"a\\\"b\\\\c\\/d\\u0041\\n\": true}");
        Assert.True(file.Ok);
        Assert.True(file.Values["a\"b\\c/dA\n"]);
    }

    [Fact]
    public void KeysCompareWithCase()
    {
        FlagsFile file = FlagsFile.Parse("{\"a\": true, \"A\": false}");
        Assert.True(file.Values["a"]);
        Assert.False(file.Values["A"]);
    }

    [Fact]
    public void TheLastOfADuplicateKeyWins()
    {
        Assert.False(FlagsFile.Parse("{\"A\": true, \"A\": false}").Values["A"]);
        FlagsFile toBool = FlagsFile.Parse("{\"A\": 1, \"A\": true}");
        Assert.True(toBool.Values["A"]);
        Assert.Empty(toBool.NonBool);
        FlagsFile toNumber = FlagsFile.Parse("{\"A\": true, \"A\": 1}");
        Assert.False(toNumber.Values.ContainsKey("A"));
        Assert.Equal(new[] { "A" }, toNumber.NonBool);
    }

    [Theory]
    [InlineData("\"yes\"")]
    [InlineData("1")]
    [InlineData("-0.5e+3")]
    [InlineData("null")]
    [InlineData("{\"x\": [1, {\"y\": false}]}")]
    [InlineData("[]")]
    public void AValueThatIsNotABoolIsListedApartAndLeftOut(string value)
    {
        FlagsFile file = FlagsFile.Parse("{\"A\": " + value + ", \"B\": true}");
        Assert.True(file.Ok);
        Assert.False(file.Values.ContainsKey("A"));
        Assert.Equal(new[] { "A" }, file.NonBool);
        Assert.True(file.Values["B"]);
    }

    [Fact]
    public void AnUnknownKeyIsKeptForTheCallerToFilter()
    {
        Assert.True(FlagsFile.Parse("{\"NotInAnyCatalogue\": true}").Values["NotInAnyCatalogue"]);
    }

    [Theory]
    [InlineData(null, "empty file")]
    [InlineData("", "empty file")]
    [InlineData(" \r\n\t", "empty file")]
    [InlineData("﻿", "empty file")]
    [InlineData("[true]", "the top level is not an object")]
    [InlineData("true", "the top level is not an object")]
    [InlineData("{\"A\": true,}", "trailing comma")]
    [InlineData("{\"A\": true} x", "text after the closing brace")]
    [InlineData("{\"A\": true}{}", "text after the closing brace")]
    [InlineData("{\"A\": True}", "unexpected character")]
    [InlineData("{\"A\": tru}", "unexpected character")]
    [InlineData("{\"A\" true}", "expected ':'")]
    [InlineData("{\"A\": true \"B\": false}", "expected ',' or '}'")]
    [InlineData("{\"A\": true", "unexpected end of file")]
    [InlineData("{\"A: true}", "unclosed string")]
    [InlineData("{\"A\\x\": true}", "bad escape")]
    [InlineData("{\"A\\u00G0\": true}", "bad \\u escape")]
    [InlineData("{\"A\\u00\"}", "bad \\u escape")]
    [InlineData("{\"A\tB\": true}", "control character")]
    [InlineData("{A: true}", "trailing comma or missing key")]
    [InlineData("{\"A\": 01}", "expected ',' or '}'")]
    [InlineData("{\"A\": 1.}", "bad number")]
    [InlineData("{\"A\": -}", "bad number")]
    public void AMalformedTextCountsAsAbsentWithAReason(string? text, string reason)
    {
        FlagsFile file = FlagsFile.Parse(text!);
        Assert.False(file.Ok);
        Assert.Contains(reason, file.Error);
        Assert.Empty(file.Values);
        Assert.Empty(file.NonBool);
    }

    [Fact]
    public void NestingDeeperThanTheLimitIsMalformed()
    {
        string deep = new string('[', FlagsFile.MaxDepth) + new string(']', FlagsFile.MaxDepth);
        string tooDeep = new string('[', FlagsFile.MaxDepth + 1) + new string(']', FlagsFile.MaxDepth + 1);
        Assert.True(FlagsFile.Parse("{\"A\": " + deep + "}").Ok);
        FlagsFile file = FlagsFile.Parse("{\"A\": " + tooDeep + "}");
        Assert.False(file.Ok);
        Assert.Contains("nested deeper than", file.Error);
    }

    [Fact]
    public void AMalformedFileLeavesNoValuesFromBeforeTheFault()
    {
        FlagsFile file = FlagsFile.Parse("{\"A\": true, \"B\": 1, \"C\": nope}");
        Assert.False(file.Ok);
        Assert.Empty(file.Values);
        Assert.Empty(file.NonBool);
    }
}
