// FILE: launcher/Core/Connections/ImageConnection.cs
// WHAT: The one image library of Core, SkiaSharp (MIT; BUILD_PROMPT 5.6): encodes straight RGBA as a lossless PNG (colour under transparent pixels kept), decodes a PNG or JPEG into straight RGBA, and makes the art's resized JPEG, blurred and dimmed JPEG and cropped, scaled PNG. Works on bytes in memory only; never reads or writes a file.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/RgbaImage.cs, launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the resampler is Sampling (Catmull-Rom cubic); Skia writes baseline JPEG (Pillow wrote progressive), logged in DECISIONS.md.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Runtime.InteropServices;
using EEH.Core.Shapes;
using SkiaSharp;

namespace EEH.Core.Connections;

public static class ImageConnection
{
    private static readonly SKSamplingOptions Sampling = new(SKCubicResampler.CatmullRom);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The image as PNG bytes (unpremultiplied RGBA, lossless); null when Skia cannot encode it.
    public static byte[]? EncodePng(RgbaImage image)
    {
        using SKBitmap bitmap = Bitmap(image);
        return Encode(bitmap, SKEncodedImageFormat.Png, 100, "EncodePng");
    }

    // A PNG or JPEG (the upscaled exports) as straight RGBA; null when it cannot be decoded or has more than maximumPixels pixels.
    public static RgbaImage? DecodeRgba(byte[] bytes, long maximumPixels) => DecodeRgba(bytes, maximumPixels, completePngOnly: false);

    internal static RgbaImage? DecodeCompletePng(byte[] bytes, long maximumPixels) => DecodeRgba(bytes, maximumPixels, completePngOnly: true);

    private static RgbaImage? DecodeRgba(byte[] bytes, long maximumPixels, bool completePngOnly)
    {
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        if (codec is null || (long)codec.Info.Width * codec.Info.Height > maximumPixels ||
            (completePngOnly && codec.EncodedFormat != SKEncodedImageFormat.Png))
        {
            return null;
        }
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());
        if (result != SKCodecResult.Success && (completePngOnly || result != SKCodecResult.IncompleteInput))
        {
            DataFolderConnection.AppendLogLine($"ImageConnection.DecodeRgba: the image could not be decoded ({result})");
            return null;
        }
        return new RgbaImage(info.Width, info.Height, Pixels(bitmap));
    }

    // The image without its alpha, scaled to width x height with a cubic filter, as a JPEG of that quality.
    public static byte[]? ResizedJpeg(RgbaImage image, int width, int height, int quality)
    {
        using SKBitmap opaque = Opaque(image);
        using SKBitmap scaled = Scaled(opaque, width, height);
        return Encode(scaled, SKEncodedImageFormat.Jpeg, quality, "ResizedJpeg");
    }

    // The image without its alpha, scaled, blurred (Gaussian, sigma in pixels, edges clamped) and dimmed (RGB times brightness), as a JPEG.
    public static byte[]? BlurredJpeg(RgbaImage image, int width, int height, float sigma, float brightness, int quality)
    {
        using SKBitmap opaque = Opaque(image);
        using SKBitmap scaled = Scaled(opaque, width, height);
        using var surface = SKSurface.Create(scaled.Info);
        using var paint = new SKPaint
        {
            ImageFilter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp),
            ColorFilter = SKColorFilter.CreateColorMatrix(
            [
                brightness, 0, 0, 0, 0,
                0, brightness, 0, 0, 0,
                0, 0, brightness, 0, 0,
                0, 0, 0, 1, 0,
            ]),
        };
        surface.Canvas.DrawBitmap(scaled, 0, 0, paint);
        using SKImage blurred = surface.Snapshot();
        using SKData? data = blurred.Encode(SKEncodedImageFormat.Jpeg, quality);
        return data?.ToArray();
    }

    // The box (x, y, width, height in the image's pixels) cut out and scaled to width x height, as a PNG.
    public static byte[]? CroppedPng(RgbaImage image, (int X, int Y, int Width, int Height) box, int width, int height)
    {
        using SKBitmap source = Bitmap(image);
        using var cropped = new SKBitmap(new SKImageInfo(box.Width, box.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        if (!source.ExtractSubset(cropped, new SKRectI(box.X, box.Y, box.X + box.Width, box.Y + box.Height)))
        {
            DataFolderConnection.AppendLogLine($"ImageConnection.CroppedPng: the box {box} is outside the {image.Width} by {image.Height} image");
            return null;
        }
        using SKBitmap scaled = Scaled(cropped, width, height);
        return Encode(scaled, SKEncodedImageFormat.Png, 100, "CroppedPng");
    }

    private static SKBitmap Bitmap(RgbaImage image)
    {
        var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        Marshal.Copy(image.Pixels, 0, bitmap.GetPixels(), image.Pixels.Length);
        return bitmap;
    }

    private static byte[] Pixels(SKBitmap bitmap)
    {
        var pixels = new byte[bitmap.Width * bitmap.Height * 4];
        Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
        return pixels;
    }

    // Every alpha set to 255 (Pillow's convert("RGB") keeps the colour and drops the alpha), as an opaque bitmap.
    private static SKBitmap Opaque(RgbaImage image)
    {
        byte[] pixels = (byte[])image.Pixels.Clone();
        for (int alpha = 3; alpha < pixels.Length; alpha += 4)
        {
            pixels[alpha] = 255;
        }
        var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
        return bitmap;
    }

    private static SKBitmap Scaled(SKBitmap source, int width, int height)
    {
        return source.Resize(new SKImageInfo(width, height, SKColorType.Rgba8888, source.AlphaType), Sampling);
    }

    private static byte[]? Encode(SKBitmap bitmap, SKEncodedImageFormat format, int quality, string caller)
    {
        using SKData? data = bitmap.Encode(format, quality);
        if (data is null)
        {
            DataFolderConnection.AppendLogLine($"ImageConnection.{caller}: Skia could not encode a {bitmap.Width} by {bitmap.Height} {format}");
        }
        return data?.ToArray();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs and launcher/Core/Actions/ArtExtractActions.cs)
}
