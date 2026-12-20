// FILE: launcher/Core/Rules/TextureWriteRules.cs
// WHAT: Encodes edited pixels into the fixed-size image payload of a supported Unity 4 Texture2D.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/DxtTextureWriteRules.cs, launcher/Core/Rules/EricssonTextureWriteRules.cs, launcher/Core/Rules/PowerTextureRules.cs, launcher/Core/Rules/TextureDecodeRules.cs, launcher/Core/Shapes/TextureObject.cs, launcher/Core/Shapes/RgbaImage.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using AssetRipper.TextureDecoder.Rgb;
using AssetRipper.TextureDecoder.Rgb.Formats;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class TextureWriteRules
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string? LayoutProblem(TextureObject texture)
    {
        if (texture.Format is not (1 or 2 or 3 or 4 or 5 or 7 or 13 or 14) && !CanEncodeCompressed(texture.Format))
        {
            return "uses texture format " + TextureDecodeRules.FormatName(texture.Format) + ", which the launcher cannot replace.";
        }
        if (texture.ImageCount != 1 || TextureDecodeRules.IsEmpty(texture))
        {
            return "does not contain one nonempty image.";
        }
        return TextureDecodeRules.Problem(texture) ?? (ChainBytes(texture) == texture.ImageData.Length
            ? null : "has a mip layout the launcher cannot replace safely.");
    }

    private static long ChainBytes(TextureObject texture)
    {
        int width = texture.Width, height = texture.Height;
        long length = TextureDecodeRules.LevelZeroBytes(texture.Format, width, height);
        while (texture.MipMap && (width > 1 || height > 1))
        {
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
            length += TextureDecodeRules.LevelZeroBytes(texture.Format, width, height);
        }
        return length;
    }

    public static byte[] Encode(TextureObject texture, RgbaImage image) => Encode(texture, image, null);

    internal static byte[] Encode(TextureObject texture, RgbaImage image, RgbaImage? original)
    {
        var output = new byte[texture.ImageData.Length];
        RgbaImage? reference = CanEncodeCompressed(texture.Format) ? original ?? TextureDecodeRules.Decode(texture) : null;
        int offset = 0;
        while (true)
        {
            offset += WriteLevel(texture, image, reference, output, offset);
            if (!texture.MipMap || (image.Width == 1 && image.Height == 1))
            {
                return output;
            }
            image = Downsample(image);
            reference = reference is null ? null : Downsample(reference);
        }
    }

    private static bool CanEncodeCompressed(int format) =>
        DxtTextureWriteRules.CanEncode(format) || EricssonTextureWriteRules.CanEncode(format) || PowerTextureRules.CanEncode(format);

    private static int WriteLevel(TextureObject texture, RgbaImage image, RgbaImage? reference, byte[] output, int offset)
    {
        if (reference is null)
        {
            byte[] level = EncodeLevel(texture.Format, image);
            level.CopyTo(output, offset);
            return level.Length;
        }
        int length = (int)TextureDecodeRules.LevelZeroBytes(texture.Format, image.Width, image.Height);
        var source = texture.ImageData.AsSpan(offset, length);
        var destination = output.AsSpan(offset, length);
        if (PowerTextureRules.CanEncode(texture.Format))
        {
            PowerTextureRules.WriteLevel(image, reference, source, destination, opaque: texture.Format == 32);
        }
        else if (DxtTextureWriteRules.CanEncode(texture.Format))
        {
            DxtTextureWriteRules.WriteLevel(image, reference, source, destination, fullAlpha: texture.Format == 12);
        }
        else
        {
            EricssonTextureWriteRules.WriteLevel(image, reference, source, destination);
        }
        return length;
    }

    private static byte[] EncodeLevel(int format, RgbaImage image)
    {
        byte[] pixels = TextureDecodeRules.FlipRows(image.Pixels, image.Width, image.Height);
        return format switch
        {
            1 => Convert<ColorA<byte>>(pixels, image.Width, image.Height),
            2 => Encode4444(pixels, alphaFirst: true),
            3 => Convert<ColorRGB<byte>>(pixels, image.Width, image.Height),
            4 => pixels,
            5 => Convert<ColorARGB<byte>>(pixels, image.Width, image.Height),
            7 => EncodeRgb565(pixels),
            13 => Encode4444(pixels, alphaFirst: false),
            14 => Convert<ColorBGRA<byte>>(pixels, image.Width, image.Height),
            _ => throw new ArgumentException("Unsupported replacement texture format."),
        };
    }

    private static byte[] Convert<T>(byte[] pixels, int width, int height)
        where T : unmanaged, IColor<T, byte>
    {
        _ = RgbConverter.Convert<ColorRGBA<byte>, byte, T, byte>(pixels, width, height, out byte[] output);
        return output;
    }

    private static byte[] EncodeRgb565(byte[] rgba)
    {
        var output = new byte[rgba.Length / 2];
        for (int offset = 0; offset < rgba.Length; offset += 4)
        {
            int red = (rgba[offset] * 31 + 127) / 255;
            int green = (rgba[offset + 1] * 63 + 127) / 255;
            int blue = (rgba[offset + 2] * 31 + 127) / 255;
            BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(offset / 2), (ushort)((red << 11) | (green << 5) | blue));
        }
        return output;
    }

    private static byte[] Encode4444(byte[] rgba, bool alphaFirst)
    {
        var output = new byte[rgba.Length / 2];
        for (int offset = 0; offset < rgba.Length; offset += 4)
        {
            int rgb = (((rgba[offset] + 8) / 17) << 8) | (((rgba[offset + 1] + 8) / 17) << 4) | ((rgba[offset + 2] + 8) / 17);
            int alpha = (rgba[offset + 3] + 8) / 17;
            ushort value = (ushort)(alphaFirst ? (alpha << 12) | rgb : (rgb << 4) | alpha);
            BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(offset / 2), value);
        }
        return output;
    }

    private static RgbaImage Downsample(RgbaImage source)
    {
        int width = Math.Max(1, source.Width / 2), height = Math.Max(1, source.Height / 2);
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                AveragePixel(source, x * source.Width / width, (x + 1) * source.Width / width,
                    y * source.Height / height, (y + 1) * source.Height / height, pixels.AsSpan((y * width + x) * 4, 4));
            }
        }
        return new RgbaImage(width, height, pixels);
    }

    private static void AveragePixel(RgbaImage source, int left, int right, int top, int bottom, Span<byte> target)
    {
        int count = (right - left) * (bottom - top);
        for (int channel = 0; channel < 4; channel++)
        {
            int sum = 0;
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right; x++)
                {
                    sum += source.Pixels[(y * source.Width + x) * 4 + channel];
                }
            }
            target[channel] = (byte)((sum + count / 2) / count);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // WorkspaceTextureActions validates the original layout before encoding.
}
