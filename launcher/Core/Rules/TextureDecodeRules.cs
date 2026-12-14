// FILE: launcher/Core/Rules/TextureDecodeRules.cs
// WHAT: Turns a Texture2D's level-0 image data into straight RGBA, top row first (Unity stores the bottom row first): block and RGB formats through AssetRipper.TextureDecoder (MIT), RGB565 through this file's own floor(v * 255 / max) expansion (the one UnityPy and Pillow use); plus each format's name, the empty check and the size limits, each refusal a plain sentence.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/TextureObject.cs, launcher/Core/Shapes/RgbaImage.cs
// EDIT HERE: Formats lists every Unity TextureFormat decoded (id -> name, bytes per 4x4 block or per pixel); Convert picks the decoder. ETC and ETC2 have synthetic tests only (no Windows file of this game uses them).

// ===== 1. SETUP: imports, settings, connections, tools =====
using AssetRipper.TextureDecoder.Dxt;
using AssetRipper.TextureDecoder.Etc;
using AssetRipper.TextureDecoder.Rgb;
using AssetRipper.TextureDecoder.Rgb.Formats;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class TextureDecodeRules
{
    public const int MaximumSide = 16_384;
    public const long MaximumRgbaBytes = 256L * 1024 * 1024;
    private const string Unsupported = "uses Unity texture format {0}, which the launcher does not decode.";
    private const string TooLarge = "is {0} by {1} pixels, larger than the launcher decodes ({2} pixels a side and {3} MiB at most).";
    private const string TooShort = "holds {0} bytes of image data, but a {1} by {2} {3} image needs {4}.";

    // Unity TextureFormat id -> (name, block: bytes per 4x4 block when true, else bytes per pixel).
    private static readonly IReadOnlyDictionary<int, (string Name, bool Block, int Bytes)> Formats = new Dictionary<int, (string, bool, int)>
    {
        [1] = ("Alpha8", false, 1), [2] = ("ARGB4444", false, 2), [3] = ("RGB24", false, 3), [4] = ("RGBA32", false, 4),
        [5] = ("ARGB32", false, 4), [7] = ("RGB565", false, 2), [10] = ("DXT1", true, 8), [12] = ("DXT5", true, 16),
        [13] = ("RGBA4444", false, 2), [14] = ("BGRA32", false, 4), [34] = ("ETC_RGB4", true, 8), [45] = ("ETC2_RGB", true, 8),
        [46] = ("ETC2_RGBA1", true, 8), [47] = ("ETC2_RGBA8", true, 16),
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // "DXT1", "RGBA32", ...; "format <id>" for one the launcher does not know.
    public static string FormatName(int format) => Formats.TryGetValue(format, out var entry) ? entry.Name : $"format {format}";

    public static bool IsSupported(int format) => Formats.ContainsKey(format);

    // A 0 by 0 texture (Unity's dynamic font textures): nothing to decode or write.
    public static bool IsEmpty(TextureObject texture) => texture.Width <= 0 || texture.Height <= 0;

    // The bytes level 0 takes in a format; 0 for an unknown format.
    public static long LevelZeroBytes(int format, int width, int height)
    {
        if (!Formats.TryGetValue(format, out var entry))
        {
            return 0;
        }
        return entry.Block ? (long)((width + 3) / 4) * ((height + 3) / 4) * entry.Bytes : (long)width * height * entry.Bytes;
    }

    // Why this texture cannot be decoded (the sentence follows the texture's name), or null when it can. Empty textures are the caller's check.
    public static string? Problem(TextureObject texture)
    {
        if (!Formats.ContainsKey(texture.Format))
        {
            return string.Format(Unsupported, texture.Format);
        }
        if (texture.Width > MaximumSide || texture.Height > MaximumSide || (long)texture.Width * texture.Height * 4 > MaximumRgbaBytes)
        {
            return string.Format(TooLarge, texture.Width, texture.Height, MaximumSide, MaximumRgbaBytes / 1024 / 1024);
        }
        long needed = LevelZeroBytes(texture.Format, texture.Width, texture.Height);
        return texture.ImageData.Length < needed
            ? string.Format(TooShort, texture.ImageData.Length, texture.Width, texture.Height, FormatName(texture.Format), needed)
            : null;
    }

    // Level 0 as RGBA, top row first. Call only when Problem is null and the texture is not empty.
    public static RgbaImage Decode(TextureObject texture)
    {
        int width = texture.Width;
        int height = texture.Height;
        ReadOnlySpan<byte> level = texture.ImageData.AsSpan(0, (int)LevelZeroBytes(texture.Format, width, height));
        byte[] bottomFirst = texture.Format == 7 ? Rgb565(level, width, height) : Convert(texture.Format, level, width, height);
        return new RgbaImage(width, height, FlipRows(bottomFirst, width, height));
    }

    private static byte[] Convert(int format, ReadOnlySpan<byte> level, int width, int height)
    {
        byte[] rgba = [];
        _ = format switch
        {
            1 => RgbConverter.Convert<ColorA<byte>, byte, ColorRGBA<byte>, byte>(level, width, height, out rgba),
            2 => RgbConverter.Convert<ColorARGB16, byte, ColorRGBA<byte>, byte>(level, width, height, out rgba),
            3 => RgbConverter.Convert<ColorRGB<byte>, byte, ColorRGBA<byte>, byte>(level, width, height, out rgba),
            4 => RgbConverter.Convert<ColorRGBA<byte>, byte, ColorRGBA<byte>, byte>(level, width, height, out rgba),
            5 => RgbConverter.Convert<ColorARGB<byte>, byte, ColorRGBA<byte>, byte>(level, width, height, out rgba),
            10 => DxtDecoder.DecompressDXT1<ColorRGBA<byte>, byte>(level, width, height, out rgba),
            12 => DxtDecoder.DecompressDXT5<ColorRGBA<byte>, byte>(level, width, height, out rgba),
            13 => RgbConverter.Convert<ColorRGBA16, byte, ColorRGBA<byte>, byte>(level, width, height, out rgba),
            14 => RgbConverter.Convert<ColorBGRA<byte>, byte, ColorRGBA<byte>, byte>(level, width, height, out rgba),
            34 => EtcDecoder.DecompressETC<ColorRGBA<byte>, byte>(level, width, height, out rgba),
            45 => EtcDecoder.DecompressETC2<ColorRGBA<byte>, byte>(level, width, height, out rgba),
            46 => EtcDecoder.DecompressETC2A1<ColorRGBA<byte>, byte>(level, width, height, out rgba),
            _ => EtcDecoder.DecompressETC2A8<ColorRGBA<byte>, byte>(level, width, height, out rgba),
        };
        return rgba;
    }

    // RGB565 little-endian: each channel widened as floor(v * 255 / max), the expansion UnityPy (through Pillow) uses; the decoder library rounds
    // differently (up to 7 apart), so this one format is done here.
    public static byte[] Rgb565(ReadOnlySpan<byte> level, int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (int pixel = 0; pixel < width * height; pixel++)
        {
            int value = level[pixel * 2] | (level[(pixel * 2) + 1] << 8);
            rgba[pixel * 4] = (byte)(((value >> 11) & 31) * 255 / 31);
            rgba[(pixel * 4) + 1] = (byte)(((value >> 5) & 63) * 255 / 63);
            rgba[(pixel * 4) + 2] = (byte)((value & 31) * 255 / 31);
            rgba[(pixel * 4) + 3] = 255;
        }
        return rgba;
    }

    private static byte[] FlipRows(byte[] pixels, int width, int height)
    {
        var flipped = new byte[pixels.Length];
        int row = width * 4;
        for (int y = 0; y < height; y++)
        {
            Array.Copy(pixels, (height - 1 - y) * row, flipped, y * row, row);
        }
        return flipped;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs and launcher/Core/Actions/ArtExtractActions.cs)
}
