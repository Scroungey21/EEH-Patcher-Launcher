// FILE: launcher/Tests/Design/TokenParityTests.cs
// WHAT: Token parity: parses the concept's :root, :root[data-theme="light"] and @media (reduced transparency, more contrast) blocks and checks every token against launcher/App/Design/Tokens.axaml, value for value.
// ROLE: Tests
// TALKS TO: launcher/App/Design/Tokens.axaml, launcher/concept/launcher-concept.html
// EDIT HERE: the name mapping is: CSS --a-b-c becomes AbC (each hyphen part capitalised: --r-sm is RSm, --glass-text-2 is GlassText2).
//   A colour token X is <Color x:Key="X"> plus <SolidColorBrush x:Key="XBrush"> of the same value; rgba alpha byte = floor(alpha * 255 + 0.5).
//   Tokens of the dark :root block that the light block redefines live in ThemeDictionaries Dark and Light; the others are shared at the top level.
//   @media tokens keep their name plus the suffix ReducedTransparency or HighContrast, in the theme dictionary of their block.
//   px values are x:Double, ms values are x:TimeSpan, shadows are BoxShadows ("x y blur spread colour", var() resolved in the same theme).
//   Mapped by hand (HandMapped below): the three font lists keep only names Windows has, art-fallback is the brushes ArtFallbackGlow, ArtFallbackMoss
//   and ArtFallbackBase (their stops carry the CSS colours), panel-width is its 1080 cap (the min() with the window is computed in code), ease-out is a SplineEasing.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace EEH.Tests;

public sealed class TokenParityTests
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly Regex Declaration = new(@"--([\w-]+)\s*:\s*([^;]+);", RegexOptions.Compiled);
    private static readonly Regex ShadowPiece = new(@"rgba\([^)]*\)|var\([^)]*\)|#[0-9a-fA-F]+|\S+", RegexOptions.Compiled);
    private const string DarkBlock = ":root {";
    private const string LightBlock = ":root[data-theme=\"light\"] {";

    private static readonly Dictionary<string, Action<string, TokenSet>> HandMapped = new()
    {
        ["Font"] = (css, tokens) => CheckFontList(css, tokens.Text("Font")),
        ["FontDisplay"] = (css, tokens) => CheckFontList(css, tokens.Text("FontDisplay")),
        ["FontMono"] = (css, tokens) => CheckFontList(css, tokens.Text("FontMono")),
        ["ArtFallback"] = CheckArtFallback,
        ["PanelWidth"] = (css, tokens) => Assert.Equal(Number(Regex.Match(css, @"min\((\d+)px").Groups[1].Value), Number(tokens.Text("PanelWidth"))),
        ["EaseOut"] = CheckEasing,
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One theme's view of Tokens.axaml: its theme dictionary first, then the shared entries; Css holds that theme's CSS values for var().
    private sealed record TokenSet(Dictionary<string, XElement> Themed, Dictionary<string, XElement> Shared, Dictionary<string, string> Css)
    {
        public XElement Find(string key) =>
            Themed.GetValueOrDefault(key) ?? Shared.GetValueOrDefault(key) ?? throw new Xunit.Sdk.XunitException($"Tokens.axaml has no x:Key=\"{key}\"");

        public string Text(string key) => Find(key).Value.Trim();
    }

    private static DirectoryInfo LauncherFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "concept", "launcher-concept.html"))
                && File.Exists(Path.Combine(folder.FullName, "App", "Design", "Tokens.axaml")))
            {
                return folder;
            }
        }
        throw new DirectoryNotFoundException("launcher/ (with concept/launcher-concept.html and App/Design/Tokens.axaml) was not found above the test binaries");
    }

    private static string Concept() => File.ReadAllText(Path.Combine(LauncherFolder().FullName, "concept", "launcher-concept.html"));

    private static XElement Tokens() => XElement.Load(Path.Combine(LauncherFolder().FullName, "App", "Design", "Tokens.axaml"));

    // The declarations of the first block that starts with header at or after start (comments removed).
    private static Dictionary<string, string> Block(string css, string header, int start = 0)
    {
        int open = css.IndexOf(header, start, StringComparison.Ordinal);
        Assert.True(open >= 0, $"the concept has no '{header}' block after position {start}");
        int bodyStart = css.IndexOf('{', open) + 1;
        string body = Regex.Replace(css[bodyStart..css.IndexOf('}', bodyStart)], @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        return Declaration.Matches(body).ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value.Trim());
    }

    private static Dictionary<string, XElement> Keyed(IEnumerable<XElement> elements) =>
        elements.Where(element => element.Attribute(Xaml + "Key") is not null).ToDictionary(element => element.Attribute(Xaml + "Key")!.Value);

    private static Dictionary<string, XElement> ThemeDictionary(XElement tokens, string variant) =>
        Keyed(tokens.Element(Avalonia + "ResourceDictionary.ThemeDictionaries")!.Elements(Avalonia + "ResourceDictionary")
            .Single(dictionary => dictionary.Attribute(Xaml + "Key")?.Value == variant).Elements());

    private static string Pascal(string cssName) =>
        string.Concat(cssName.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    // "#rrggbb" or "rgba(r, g, b, a)" as Avalonia "#AARRGGBB"; null when the value is not a plain colour.
    private static string? Colour(string css)
    {
        var hex = Regex.Match(css.Trim(), @"^#([0-9a-fA-F]{6})$");
        if (hex.Success)
        {
            return "#FF" + hex.Groups[1].Value.ToUpperInvariant();
        }
        var rgba = Regex.Match(css.Trim(), @"^rgba\((\d+),\s*(\d+),\s*(\d+),\s*([\d.]+)\)$");
        if (!rgba.Success)
        {
            return null;
        }
        int alpha = (int)Math.Floor(Number(rgba.Groups[4].Value) * 255 + 0.5);
        return $"#{alpha:X2}{int.Parse(rgba.Groups[1].Value):X2}{int.Parse(rgba.Groups[2].Value):X2}{int.Parse(rgba.Groups[3].Value):X2}";
    }

    private static string ResolveColour(string css, TokenSet tokens)
    {
        var variable = Regex.Match(css, @"^var\(--([\w-]+)\)$");
        string value = variable.Success ? tokens.Css[variable.Groups[1].Value] : css;
        return Colour(value) ?? throw new Xunit.Sdk.XunitException($"'{css}' is not a colour");
    }

    // "0 30px 80px rgba(0,0,0,.55), inset 0 0 0 2px #a19c93" as Avalonia BoxShadows text "0 30 80 0 #8C000000, inset 0 0 0 2 #FFA19C93".
    private static string Shadows(string css, TokenSet tokens)
    {
        var shadows = Regex.Split(css, @",(?![^(]*\))").Select(shadow =>
        {
            var pieces = ShadowPiece.Matches(shadow.Trim()).Select(match => match.Value).ToList();
            bool inset = pieces.Remove("inset");
            var lengths = pieces.Where(piece => Regex.IsMatch(piece, @"^-?[\d.]+(px)?$")).Select(piece => piece.Replace("px", string.Empty)).ToList();
            string colour = ResolveColour(pieces.Single(piece => !lengths.Contains(piece.Replace("px", string.Empty))), tokens);
            while (lengths.Count < 4)
            {
                lengths.Add("0");
            }
            return (inset ? "inset " : string.Empty) + string.Join(" ", lengths) + " " + colour;
        });
        return string.Join(", ", shadows);
    }

    private static string Normalised(string text) => Regex.Replace(text.Trim(), @"\s+", " ").ToUpperInvariant();

    private static void CheckColour(string key, string expected, TokenSet tokens)
    {
        var colour = tokens.Find(key);
        Assert.True(colour.Name == Avalonia + "Color", $"{key} should be a Color, found {colour.Name.LocalName}");
        Assert.True(expected == colour.Value.Trim().ToUpperInvariant(), $"{key}: concept {expected}, Tokens.axaml {colour.Value.Trim()}");
        string? brush = tokens.Find(key + "Brush").Attribute("Color")?.Value;
        Assert.True(expected == brush?.ToUpperInvariant(), $"{key}Brush: expected {expected}, found {brush}");
    }

    private static void CheckToken(string cssName, string css, TokenSet tokens)
    {
        string key = Pascal(cssName);
        string? colour = Colour(css);
        var pixels = Regex.Match(css, @"^(-?[\d.]+)px$");
        var milliseconds = Regex.Match(css, @"^(\d+)ms$");
        if (colour is not null)
        {
            CheckColour(key, colour, tokens);
        }
        else if (HandMapped.TryGetValue(key, out var check))
        {
            check(css, tokens);
        }
        else if (pixels.Success)
        {
            Assert.True(Number(pixels.Groups[1].Value) == Number(tokens.Text(key)), $"{key}: concept {css}, Tokens.axaml {tokens.Text(key)}");
        }
        else if (milliseconds.Success)
        {
            Assert.Equal(TimeSpan.FromMilliseconds(Number(milliseconds.Groups[1].Value)), TimeSpan.Parse(tokens.Text(key), CultureInfo.InvariantCulture));
        }
        else if (key.Contains("Shadow"))
        {
            Assert.True(Normalised(Shadows(css, tokens)) == Normalised(tokens.Text(key)), $"{key}: concept '{css}' means '{Shadows(css, tokens)}', Tokens.axaml '{tokens.Text(key)}'");
        }
        else
        {
            Assert.Fail($"--{cssName}: '{css}' has no mapping; add one to HandMapped and to the header of this file");
        }
    }

    private static void CheckFontList(string css, string avalonia)
    {
        var web = css.Split(',').Select(family => family.Trim().Trim('"')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var windows = avalonia.Split(',').Select(family => family.Trim()).ToList();
        Assert.NotEmpty(windows);
        Assert.All(windows, family => Assert.Contains(family, web));
    }

    private static void CheckArtFallback(string css, TokenSet tokens)
    {
        var stops = tokens.Shared.Where(entry => entry.Key.StartsWith("ArtFallback", StringComparison.Ordinal))
            .SelectMany(entry => entry.Value.Elements(Avalonia + "GradientStop")).Select(stop => stop.Attribute("Color")!.Value.ToUpperInvariant()).ToHashSet();
        var colours = Regex.Matches(css, @"#[0-9a-fA-F]{6}").Select(match => Colour(match.Value)!).ToList();
        Assert.Equal(4, colours.Count);
        Assert.All(colours, colour => Assert.Contains(colour, stops));
    }

    private static void CheckEasing(string css, TokenSet tokens)
    {
        var points = Regex.Match(css, @"cubic-bezier\(([^)]*)\)").Groups[1].Value.Split(',').Select(point => Number(point.Trim())).ToList();
        var easing = tokens.Find("EaseOut");
        var attributes = new[] { "X1", "Y1", "X2", "Y2" }.Select(name => Number(easing.Attribute(name)!.Value)).ToList();
        Assert.Equal(points, attributes);
    }

    private static (TokenSet Dark, TokenSet Light) Themes(Dictionary<string, string> darkCss, Dictionary<string, string> lightOverrides)
    {
        var tokens = Tokens();
        var shared = Keyed(tokens.Elements());
        var lightCss = new Dictionary<string, string>(darkCss);
        foreach (var (name, value) in lightOverrides)
        {
            lightCss[name] = value;
        }
        return (new TokenSet(ThemeDictionary(tokens, "Dark"), shared, darkCss), new TokenSet(ThemeDictionary(tokens, "Light"), shared, lightCss));
    }

    // ===== 3. RUN: what executes when this file is used =====
    [Fact]
    public void EveryRootTokenMatchesInBothThemes()
    {
        string css = Concept();
        var dark = Block(css, DarkBlock);
        var light = Block(css, LightBlock);
        var (darkTokens, lightTokens) = Themes(dark, light);
        Assert.True(dark.Count >= 40, $"only {dark.Count} :root tokens parsed; the concept's block was not found whole");
        foreach (var (name, value) in dark)
        {
            CheckToken(name, value, darkTokens);
            CheckToken(name, lightTokens.Css[name], lightTokens);
        }
    }

    [Fact]
    public void LightBlockTokensAreThemedNotShared()
    {
        string css = Concept();
        var tokens = Tokens();
        var shared = Keyed(tokens.Elements());
        var darkKeys = ThemeDictionary(tokens, "Dark").Keys.ToHashSet();
        var lightKeys = ThemeDictionary(tokens, "Light").Keys.ToHashSet();
        foreach (string key in Block(css, LightBlock).Keys.Select(Pascal))
        {
            Assert.DoesNotContain(key, shared.Keys);
            Assert.Contains(key, darkKeys);
            Assert.Contains(key, lightKeys);
        }
    }

    [Theory]
    [InlineData("prefers-reduced-transparency", "ReducedTransparency")]
    [InlineData("prefers-contrast", "HighContrast")]
    public void MediaOverridesMatchWithTheirSuffix(string media, string suffix)
    {
        string css = Concept();
        int start = css.IndexOf(media, StringComparison.Ordinal);
        Assert.True(start >= 0, $"the concept has no {media} block");
        var dark = Block(css, DarkBlock, start);
        var light = Block(css, LightBlock, start);
        var (darkTokens, lightTokens) = Themes(Block(css, DarkBlock), Block(css, LightBlock));
        Assert.NotEmpty(dark);
        foreach (var (name, value) in dark)
        {
            CheckColour(Pascal(name) + suffix, Colour(value)!, darkTokens with { Shared = new() });
        }
        foreach (var (name, value) in light)
        {
            CheckColour(Pascal(name) + suffix, Colour(value)!, lightTokens with { Shared = new() });
        }
    }
}
