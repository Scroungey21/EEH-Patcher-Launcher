// FILE: launcher/Core/Actions/ArtExtractActions.cs
// WHAT: Extracts the launcher backdrop, sprites and font from Unity 4 asset files into staging.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AssetReadActions.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/ImageConnection.cs, launcher/Core/Connections/UnityAssetFileConnection.cs, launcher/Core/Rules/FontObjectRules.cs, launcher/Core/Rules/TextureDecodeRules.cs, launcher/Core/Rules/TextureObjectRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ArtSource.cs, launcher/Core/Shapes/AssetFileIndex.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RgbaImage.cs, launcher/Core/Shapes/TextureObject.cs, launcher/Core/Shapes/UnityObjectEntry.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class ArtExtractActions
{
    public const string SourceKey = "source";
    public const string FilesKey = "files";
    private const string SplashFile = "sharedassets0.assets";
    private const string AtlasFile = "sharedassets2.assets";
    private const string SplashName = "splash_screen_w_o_logo";
    private const string FontName = "Lithos";
    private static readonly string[] Steps = ["key-art", "sprites", "font"];
    private static readonly (string Name, int X, int Y, int Width, int Height)[] MenuSprites =
    [
        ("play-button", 4, 395, 378, 113), ("hero-warrior", 0, 165, 55, 48),
        ("hero-knight", 56, 165, 68, 48), ("hero-ranger", 125, 165, 57, 48),
    ];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Write(string data, string staging, string? upscaled, IProgress<ProgressLine>? progress)
    {
        try
        {
            return WriteAll(data, staging, upscaled, progress);
        }
        catch (FormatException problem)
        {
            return ActionResult.Failure(ErrorCode.ArtExtractionFailed, problem.Message);
        }
    }

    private static ActionResult WriteAll(string data, string staging, string? upscaled, IProgress<ProgressLine>? progress)
    {
        Report(progress, 0);
        (RgbaImage? image, _, ArtSource source, ActionResult? failure) = OpenTexture(data, SplashFile, SplashName, upscaled);
        if (failure is not null)
        {
            return failure;
        }
        var files = new List<string>();
        Save(staging, files, "key-art.jpg", ImageConnection.ResizedJpeg(image!, 2880, 1440, 84));
        Save(staging, files, "key-art-blur.jpg", ImageConnection.BlurredJpeg(image!, 960, 480, 14, 0.62f, 80));
        Report(progress, 1);
        failure = WriteSprites(data, staging, upscaled, files);
        if (failure is not null)
        {
            return failure;
        }
        Report(progress, 2);
        byte[]? font = ReadFont(data);
        if (font is null)
        {
            return Missing($"The game data folder has no {FontName} font.");
        }
        Save(staging, files, "lithos.ttf", font);
        WriteSummary(data, staging, source, files);
        Report(progress, 3);
        return ActionResult.Success(new Dictionary<string, object?> { [SourceKey] = source, [FilesKey] = files });
    }

    private static ActionResult? WriteSprites(string data, string staging, string? upscaled, List<string> files)
    {
        var menu = OpenTexture(data, AtlasFile, "MainMenuAtlas", upscaled);
        if (menu.Failure is not null)
        {
            return menu.Failure;
        }
        var common = OpenTexture(data, AtlasFile, "CommonScreenAtlas", upscaled);
        if (common.Failure is not null)
        {
            return common.Failure;
        }
        foreach (var sprite in MenuSprites)
        {
            SaveSprite(staging, files, menu.Image!, menu.Scale, sprite);
        }
        SaveSprite(staging, files, common.Image!, common.Scale, ("close-button", 66, 55, 58, 59));
        return null;
    }

    private static void SaveSprite(string staging, List<string> files, RgbaImage image, double scale,
        (string Name, int X, int Y, int Width, int Height) sprite)
    {
        int Scaled(int value) => (int)Math.Round(value * scale);
        int left = Scaled(sprite.X);
        int top = Scaled(sprite.Y);
        var box = (left, top, Scaled(sprite.X + sprite.Width) - left, Scaled(sprite.Y + sprite.Height) - top);
        Save(staging, files, sprite.Name + ".png", ImageConnection.CroppedPng(image, box, sprite.Width * 2, sprite.Height * 2));
    }

    private static (RgbaImage? Image, double Scale, ArtSource Source, ActionResult? Failure) OpenTexture(
        string data, string file, string name, string? upscaled)
    {
        (AssetFileIndex? index, string? problem) = AssetReadActions.Index(data, file);
        if (index is null)
        {
            ErrorCode code = UnityAssetFileConnection.Length(UnityAssetFileConnection.PathOf(data, file)) is null
                ? ErrorCode.ArtSourceMissing : ErrorCode.ArtExtractionFailed;
            return (null, 0, default, ActionResult.Failure(code, problem!));
        }
        UnityObjectEntry? entry = AssetReadActions.FindByName(data, index, TextureObjectRules.ClassId, name);
        if (entry is null)
        {
            return (null, 0, default, Missing($"{file} has no texture named {name}."));
        }
        (byte[]? bytes, problem) = AssetReadActions.ReadBody(data, file, entry);
        if (bytes is null)
        {
            throw new FormatException(problem);
        }
        TextureObject texture = TextureObjectRules.Read(bytes);
        return DecodeTexture(texture, file, entry.PathId, upscaled);
    }

    private static (RgbaImage? Image, double Scale, ArtSource Source, ActionResult? Failure) DecodeTexture(
        TextureObject texture, string file, long pathId, string? upscaled)
    {
        if (upscaled is not null)
        {
            string name = $"{file[..^7]}__pid{pathId}__{texture.Name}.png";
            string path = ExtractOutputConnection.Join(upscaled, name);
            byte[]? bytes = ExtractOutputConnection.ReadBounded(path, 256 * 1024 * 1024);
            if (bytes is not null)
            {
                RgbaImage image = ImageConnection.DecodeRgba(bytes, 64L * 1024 * 1024)
                    ?? throw new FormatException($"The upscaled image {path} could not be decoded.");
                return (image, (double)image.Width / texture.Width, ArtSource.Upscaled, null);
            }
        }
        string? problem = TextureDecodeRules.Problem(texture);
        return problem is null
            ? (TextureDecodeRules.Decode(texture), 1, ArtSource.Original, null)
            : (null, 0, default, ActionResult.Failure(ErrorCode.ArtFormatUnsupported, $"{texture.Name} {problem}"));
    }

    private static byte[]? ReadFont(string data)
    {
        var files = UnityAssetFileConnection.GameAssetFiles(data)
            .Where(file => file.EndsWith(".assets", StringComparison.OrdinalIgnoreCase) && file != SplashFile)
            .Prepend(SplashFile);
        foreach (string file in files)
        {
            (AssetFileIndex? index, _) = AssetReadActions.Index(data, file);
            UnityObjectEntry? entry = index is null ? null : AssetReadActions.FindByName(data, index, FontObjectRules.ClassId, FontName);
            if (entry is not null && AssetReadActions.ReadBody(data, file, entry).Body is { } body && FontObjectRules.Read(body).Data is { Length: > 0 } font)
            {
                return font;
            }
        }
        return null;
    }

    private static void Save(string staging, List<string> files, string name, byte[]? bytes)
    {
        if (bytes is null)
        {
            throw new FormatException($"The launcher could not encode {name}.");
        }
        string? problem = ExtractOutputConnection.WriteFile(staging, name, bytes, replace: false);
        if (problem is not null)
        {
            throw new FormatException(problem);
        }
        files.Add(name);
    }

    private static void WriteSummary(string data, string staging, ArtSource source, List<string> files)
    {
        byte[] summary = JsonSerializer.SerializeToUtf8Bytes(new
        {
            source = source.ToString().ToLowerInvariant(), gameData = data,
            files = files.Append("art.json"), engine = ExtractOutputConnection.Engine,
        });
        Save(staging, files, "art.json", summary);
    }

    private static void Report(IProgress<ProgressLine>? progress, int done) =>
        progress?.Report(new ProgressLine(Steps[Math.Min(done, Steps.Length - 1)], done, Steps.Length));

    private static ActionResult Missing(string problem) => ActionResult.Failure(ErrorCode.ArtSourceMissing, problem);

    // ===== 3. RUN: what executes when this file is used =====
    // Called by Tools after it creates and locks staging.
}
