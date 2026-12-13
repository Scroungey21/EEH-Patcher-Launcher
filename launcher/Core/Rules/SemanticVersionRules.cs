// FILE: launcher/Core/Rules/SemanticVersionRules.cs
// WHAT: The launcher's own semantic version and range reader (eeh-mod.json "version", "game", "depends"): MAJOR.MINOR.PATCH[-PRERELEASE] without build metadata, precedence as semver 2.0.0 section 11, and ranges of comparators that must all hold (=, <, <=, >, >=, ^, ~, x-ranges), with npm's prerelease rule.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/SemanticVersion.cs, launcher/Core/Shapes/VersionComparator.cs, launcher/Core/Shapes/VersionRange.cs
// EDIT HERE: the limits and the refusal phrases are the constants in SETUP; a phrase completes a sentence such as "\"version\" <phrase>".

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class SemanticVersionRules
{
    public const string Equal = "=";
    public const string Less = "<";
    public const string LessOrEqual = "<=";
    public const string Greater = ">";
    public const string GreaterOrEqual = ">=";
    public const int MaximumVersionLength = 64;
    public const int MaximumRangeLength = 128;
    public const int MaximumComparators = 8;
    private const string Caret = "^";
    private const string Tilde = "~";
    private static readonly string[] Operators = [GreaterOrEqual, LessOrEqual, Greater, Less, Equal, Caret, Tilde];
    private static readonly string[] Wildcards = ["x", "X", "*"];
    private static readonly char[] Separators = [',', ' ', '\t', '\r', '\n'];
    private static readonly Regex VersionPattern = new(@"^(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z");
    private static readonly Regex NumberPattern = new(@"^(0|[1-9]\d{0,8})\z");
    private static readonly Regex IdentifierPattern = new(@"^[0-9A-Za-z-]+\z");
    private const string EmptyPhrase = "is empty";
    private const string TooLongPhrase = "is longer than {0} characters";
    private const string MetadataPhrase = "carries build metadata (+...), which the launcher does not accept";
    private const string ShapePhrase = "is not MAJOR.MINOR.PATCH with an optional -PRERELEASE (whole numbers without leading zeros, at most 999999999)";
    private const string LeadingZeroPhrase = "has a numeric prerelease identifier with a leading zero";
    private const string OrPhrase = "uses ||; write one range whose parts must all hold";
    private const string HyphenPhrase = "uses a hyphen range (1.0.0 - 2.0.0); write >=1.0.0 <=2.0.0 instead";
    private const string TooManyPhrase = "has more than {0} comparisons";
    private const string LonelyOperatorPhrase = "has an operator without a version";
    private const string WildcardOperatorPhrase = "puts x or * after an operator ({0}); use 1.x or ^1.0.0 instead";
    private const string ComparatorPhrase = "has a part that is not a version ({0})";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // A version, or the phrase that says why the text is not one.
    public static (SemanticVersion? Version, string? Problem) Parse(string? text)
    {
        string? problem = string.IsNullOrEmpty(text) ? EmptyPhrase
            : text.Length > MaximumVersionLength ? string.Format(CultureInfo.InvariantCulture, TooLongPhrase, MaximumVersionLength)
            : text.Contains('+') ? MetadataPhrase
            : !VersionPattern.IsMatch(text) ? ShapePhrase
            : null;
        if (problem is not null)
        {
            return (null, problem);
        }
        Match match = VersionPattern.Match(text!);
        IReadOnlyList<string> prerelease = match.Groups[4].Success ? match.Groups[4].Value.Split('.') : [];
        if (prerelease.Any(identifier => identifier.Length > 1 && identifier[0] == '0' && identifier.All(char.IsAsciiDigit)))
        {
            return (null, LeadingZeroPhrase);
        }
        return (new SemanticVersion(NumberOf(match.Groups[1].Value), NumberOf(match.Groups[2].Value), NumberOf(match.Groups[3].Value), prerelease), null);
    }

    public static string TextOf(SemanticVersion version)
    {
        string core = $"{version.Major}.{version.Minor}.{version.Patch}";
        return version.Prerelease.Count == 0 ? core : core + "-" + string.Join('.', version.Prerelease);
    }

    // Precedence (semver 2.0.0 section 11): numbers first; a prerelease sorts below its release; identifiers compare numerically when both are numbers,
    // else by ASCII; a number sorts below text; a shorter list below a longer one with the same start.
    public static int Compare(SemanticVersion first, SemanticVersion second)
    {
        int numbers = first.Major != second.Major ? first.Major.CompareTo(second.Major)
            : first.Minor != second.Minor ? first.Minor.CompareTo(second.Minor)
            : first.Patch.CompareTo(second.Patch);
        if (numbers != 0 || (first.Prerelease.Count == 0 && second.Prerelease.Count == 0))
        {
            return numbers;
        }
        if (first.Prerelease.Count == 0 || second.Prerelease.Count == 0)
        {
            return first.Prerelease.Count == 0 ? 1 : -1;
        }
        for (int index = 0; index < Math.Min(first.Prerelease.Count, second.Prerelease.Count); index++)
        {
            int identifiers = CompareIdentifiers(first.Prerelease[index], second.Prerelease[index]);
            if (identifiers != 0)
            {
                return identifiers;
            }
        }
        return first.Prerelease.Count.CompareTo(second.Prerelease.Count);
    }

    private static int CompareIdentifiers(string first, string second)
    {
        bool firstNumber = first.All(char.IsAsciiDigit), secondNumber = second.All(char.IsAsciiDigit);
        if (firstNumber && secondNumber)
        {
            return first.Length != second.Length ? first.Length.CompareTo(second.Length) : string.CompareOrdinal(first, second);
        }
        return firstNumber ? -1 : secondNumber ? 1 : Math.Sign(string.CompareOrdinal(first, second));
    }

    // A range, or the phrase that says why the text is not one. Empty, "*" and "x" mean any version.
    public static (VersionRange? Range, string? Problem) ParseRange(string? text)
    {
        string? problem = text is null ? EmptyPhrase
            : text.Length > MaximumRangeLength ? string.Format(CultureInfo.InvariantCulture, TooLongPhrase, MaximumRangeLength)
            : text.Contains("||", StringComparison.Ordinal) ? OrPhrase
            : null;
        string[] parts = problem is null ? text!.Split(Separators, StringSplitOptions.RemoveEmptyEntries) : [];
        problem ??= parts.Contains("-") ? HyphenPhrase
            : parts.Length > MaximumComparators ? string.Format(CultureInfo.InvariantCulture, TooManyPhrase, MaximumComparators)
            : null;
        var comparators = new List<VersionComparator>();
        foreach (string part in problem is null ? parts : [])
        {
            (IReadOnlyList<VersionComparator>? expanded, string? partProblem) = ComparatorsOf(part);
            if (partProblem is not null)
            {
                return (null, partProblem);
            }
            comparators.AddRange(expanded!);
        }
        return problem is null ? (new VersionRange(text!, comparators), null) : (null, problem);
    }

    // One written comparison expanded into primitive ones (an x-range or ^ or ~ gives two, "*" none).
    private static (IReadOnlyList<VersionComparator>? Comparators, string? Problem) ComparatorsOf(string part)
    {
        string operation = Operators.FirstOrDefault(candidate => part.StartsWith(candidate, StringComparison.Ordinal)) ?? "";
        string rest = part[operation.Length..];
        if (rest.Length == 0)
        {
            return (null, operation.Length == 0 ? EmptyPhrase : LonelyOperatorPhrase);
        }
        (int[]? numbers, IReadOnlyList<string> prerelease, bool wildcard) = PartialOf(rest);
        if (numbers is null)
        {
            return (null, string.Format(CultureInfo.InvariantCulture, ComparatorPhrase, part));
        }
        if (wildcard && operation.Length > 0 && operation != Equal)
        {
            return (null, string.Format(CultureInfo.InvariantCulture, WildcardOperatorPhrase, part));
        }
        return (Expand(operation, numbers, prerelease), null);
    }

    // The numbers written before any wildcard (0 to 3 of them), the prerelease (only after three numbers) and whether a wildcard was written; null
    // numbers when the text is not a full or partial version (a wildcard in the middle, a leading zero, a fourth part).
    private static (int[]? Numbers, IReadOnlyList<string> Prerelease, bool Wildcard) PartialOf(string text)
    {
        int dash = text.IndexOf('-');
        string core = dash < 0 ? text : text[..dash];
        string[] prerelease = dash < 0 ? [] : text[(dash + 1)..].Split('.');
        string[] pieces = core.Split('.');
        int numbered = pieces.TakeWhile(piece => !Wildcards.Contains(piece)).Count();
        bool shapeFits = pieces.Length <= 3 && pieces.Skip(numbered).All(piece => Wildcards.Contains(piece)) && pieces.Take(numbered).All(NumberPattern.IsMatch);
        bool prereleaseFits = dash < 0 || (numbered == 3 && prerelease.All(IdentifierPattern.IsMatch) && Parse(text).Version is not null);
        return shapeFits && prereleaseFits
            ? (pieces.Take(numbered).Select(NumberOf).ToArray(), prerelease, numbered < pieces.Length)
            : (null, [], false);
    }

    private static IReadOnlyList<VersionComparator> Expand(string operation, int[] numbers, IReadOnlyList<string> prerelease)
    {
        SemanticVersion low = new(At(numbers, 0), At(numbers, 1), At(numbers, 2), prerelease);
        return operation switch
        {
            "" or Equal when numbers.Length == 3 => [new VersionComparator(Equal, low)],
            "" or Equal => numbers.Length == 0 ? [] : Between(low, UpperOf(numbers, numbers.Length == 1)),
            Caret => Between(low, CaretUpper(numbers)),
            Tilde => Between(low, UpperOf(numbers, numbers.Length == 1)),
            _ => [new VersionComparator(operation, low)],
        };
    }

    private static IReadOnlyList<VersionComparator> Between(SemanticVersion low, SemanticVersion high) => [new(GreaterOrEqual, low), new(Less, high)];

    // The next major (wholeMajor) or the next minor.
    private static SemanticVersion UpperOf(int[] numbers, bool wholeMajor) => wholeMajor ? new(At(numbers, 0) + 1, 0, 0, []) : new(At(numbers, 0), At(numbers, 1) + 1, 0, []);

    // ^ raises the first number that is not zero, or the last one written: ^1.2.3 <2.0.0, ^0.2.3 <0.3.0, ^0.0.3 <0.0.4, ^0 <1.0.0, ^0.0 <0.1.0.
    private static SemanticVersion CaretUpper(int[] numbers)
    {
        if (At(numbers, 0) > 0 || numbers.Length == 1)
        {
            return UpperOf(numbers, true);
        }
        return At(numbers, 1) > 0 || numbers.Length == 2 ? UpperOf(numbers, false) : new SemanticVersion(0, 0, At(numbers, 2) + 1, []);
    }

    private static int At(int[] numbers, int index) => index < numbers.Length ? numbers[index] : 0;

    private static int NumberOf(string digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);

    // Every comparison holds, and a prerelease version only matches a range that names a prerelease of the same MAJOR.MINOR.PATCH (npm's rule).
    public static bool Satisfies(VersionRange range, SemanticVersion version)
    {
        if (!range.Comparators.All(comparator => Holds(comparator, version)))
        {
            return false;
        }
        return version.Prerelease.Count == 0 || range.Comparators.Any(comparator => comparator.Version.Prerelease.Count > 0
            && comparator.Version.Major == version.Major && comparator.Version.Minor == version.Minor && comparator.Version.Patch == version.Patch);
    }

    // The same from text; false when either text does not read.
    public static bool Satisfies(string rangeText, string versionText)
    {
        VersionRange? range = ParseRange(rangeText).Range;
        SemanticVersion? version = Parse(versionText).Version;
        return range is not null && version is not null && Satisfies(range, version);
    }

    private static bool Holds(VersionComparator comparator, SemanticVersion version)
    {
        int order = Compare(version, comparator.Version);
        return comparator.Operator switch
        {
            Less => order < 0,
            LessOrEqual => order <= 0,
            Greater => order > 0,
            GreaterOrEqual => order >= 0,
            _ => order == 0,
        };
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/ModManifestRules.cs, launcher/Core/Rules/ModOrderRules.cs, launcher/Core/Rules/ModStoreRules.cs and the tests)
}
