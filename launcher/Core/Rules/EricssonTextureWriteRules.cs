// FILE: launcher/Core/Rules/EricssonTextureWriteRules.cs
// WHAT: Encodes edited RGB blocks in the ETC1 layout, also a valid subset of ETC2 RGB. Keeps the original bytes of untouched blocks.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/RgbaImage.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

internal static class EricssonTextureWriteRules
{
    private const int BlockSide = 4;
    private const int BlockBytes = 8;

    // Khronos OES_compressed_ETC1_RGB8_texture, tables 3.17.2–3.17.3, listed in selector order.
    private static ReadOnlySpan<short> Modifiers =>
        [2, 8, -2, -8, 5, 17, -5, -17, 9, 29, -9, -29, 13, 42, -13, -42,
         18, 60, -18, -60, 24, 80, -24, -80, 33, 106, -33, -106, 47, 183, -47, -183];

    private readonly record struct SubblockFit(int Color, int Table, uint Selectors, int Error);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static bool CanEncode(int format) => format is 34 or 45;

    public static void WriteLevel(RgbaImage image, RgbaImage reference, ReadOnlySpan<byte> original, Span<byte> destination)
    {
        original.CopyTo(destination);
        Span<int> samples = stackalloc int[BlockSide * BlockSide];
        int offset = 0;
        for (int bottom = 0; bottom < image.Height; bottom += BlockSide)
        {
            for (int left = 0; left < image.Width; left += BlockSide)
            {
                if (ReadBlock(image, reference, left, bottom, samples))
                {
                    BinaryPrimitives.WriteUInt64BigEndian(destination[offset..], EncodeBlock(samples));
                }
                offset += BlockBytes;
            }
        }
    }

    // ETC selectors index columns first. Unity's first stored row is the bottom row.
    // Pixels outside a partial block do not contribute to its color fit.
    private static bool ReadBlock(RgbaImage image, RgbaImage reference, int left, int bottom, Span<int> samples)
    {
        bool changed = false;
        for (int x = 0; x < BlockSide; x++)
        {
            int sampleX = left + x;
            for (int y = 0; y < BlockSide; y++)
            {
                int sampleY = image.Height - 1 - (bottom + y);
                if (sampleX >= image.Width || sampleY < 0)
                {
                    samples[x * BlockSide + y] = -1;
                    continue;
                }
                int index = 4 * (sampleY * image.Width + sampleX);
                int rgb = ReadRgb(image.Pixels.AsSpan(index, 3));
                samples[x * BlockSide + y] = rgb;
                changed |= rgb != ReadRgb(reference.Pixels.AsSpan(index, 3));
            }
        }
        return changed;
    }

    private static int ReadRgb(ReadOnlySpan<byte> pixel) => (pixel[0] << 16) | (pixel[1] << 8) | pixel[2];

    private static ulong EncodeBlock(ReadOnlySpan<int> samples)
    {
        ulong best = 0;
        int lowest = int.MaxValue;
        Span<int> first = stackalloc int[8];
        Span<int> second = stackalloc int[8];
        for (int orientation = 0; orientation < 2; orientation++)
        {
            bool flip = orientation == 1;
            SplitIndices(flip, first, second);
            CompareMode(samples, first, second, flip, differential: false, ref best, ref lowest);
            if (lowest == 0)
            {
                break;
            }
            CompareMode(samples, first, second, flip, differential: true, ref best, ref lowest);
            if (lowest == 0)
            {
                break;
            }
        }
        return best;
    }

    private static void SplitIndices(bool flip, Span<int> first, Span<int> second)
    {
        for (int index = 0; index < first.Length; index++)
        {
            first[index] = flip ? index / 2 * BlockSide + index % 2 : index;
            second[index] = first[index] + (flip ? 2 : 8);
        }
    }

    private static void CompareMode(ReadOnlySpan<int> samples, ReadOnlySpan<int> first, ReadOnlySpan<int> second, bool flip,
        bool differential, ref ulong best, ref int lowest)
    {
        int bits = differential ? 5 : 4;
        SubblockFit a = FitSubblock(samples, first, bits);
        SubblockFit b = FitSubblock(samples, second, bits);
        int error = a.Error + b.Error;
        if (error < lowest && (!differential || CanUseDelta(a.Color, b.Color)))
        {
            lowest = error;
            best = PackBlock(a, b, flip, differential);
        }
    }

    private static bool CanUseDelta(int first, int second) =>
        Red(second) - Red(first) is >= -4 and <= 3 &&
        Green(second) - Green(first) is >= -4 and <= 3 &&
        Blue(second) - Blue(first) is >= -4 and <= 3;

    private static ulong PackBlock(SubblockFit first, SubblockFit second, bool flip, bool differential)
    {
        int a = first.Color, b = second.Color;
        uint high = (uint)(PackEndpoints(Red(a), Red(b), differential) << 24 |
            PackEndpoints(Green(a), Green(b), differential) << 16 |
            PackEndpoints(Blue(a), Blue(b), differential) << 8 |
            first.Table << 5 | second.Table << 2 | (differential ? 2 : 0) | (flip ? 1 : 0));
        return ((ulong)high << 32) | first.Selectors | second.Selectors;
    }

    private static int PackEndpoints(int first, int second, bool differential) =>
        differential ? (first << 3) | ((second - first) & 7) : (first << 4) | second;

    private static SubblockFit FitSubblock(ReadOnlySpan<int> samples, ReadOnlySpan<int> indices, int bits)
    {
        int red = 0, green = 0, blue = 0, count = 0;
        foreach (int index in indices)
        {
            int pixel = samples[index];
            if (pixel < 0)
            {
                continue;
            }
            red += Red(pixel);
            green += Green(pixel);
            blue += Blue(pixel);
            count++;
        }
        if (count == 0)
        {
            return new SubblockFit(0, 0, 0, 0);
        }
        int color = Quantize(red / count, green / count, blue / count, bits);
        SubblockFit first = FitTables(samples, indices, color, bits);
        if (first.Error == 0)
        {
            return first;
        }
        int refined = Refine(samples, indices, first, bits, count);
        SubblockFit next = color == refined ? first : FitTables(samples, indices, refined, bits);
        return next.Error < first.Error ? next : first;
    }

    // Move the endpoint toward the observed RGB residual, then try all modifier tables again.
    private static int Refine(ReadOnlySpan<int> samples, ReadOnlySpan<int> indices, SubblockFit fit, int bits, int count)
    {
        int red = 0, green = 0, blue = 0;
        int expanded = Expand(fit.Color, bits);
        foreach (int index in indices)
        {
            if (samples[index] < 0)
            {
                continue;
            }
            int selector = (int)((fit.Selectors >> index) & 1) | (int)((fit.Selectors >> (index + 15)) & 2);
            int adjusted = Adjust(expanded, Modifier(fit.Table, selector));
            red += Red(samples[index]) - Red(adjusted);
            green += Green(samples[index]) - Green(adjusted);
            blue += Blue(samples[index]) - Blue(adjusted);
        }
        return Quantize(Red(expanded) + red / count, Green(expanded) + green / count, Blue(expanded) + blue / count, bits);
    }

    // WHY LONG: Keeps the palette search, selector packing, and early error bound in the same hot loop.
    private static SubblockFit FitTables(ReadOnlySpan<int> samples, ReadOnlySpan<int> indices, int color, int bits)
    {
        int expanded = Expand(color, bits);
        var best = new SubblockFit(color, 0, 0, int.MaxValue);
        Span<int> palette = stackalloc int[4];
        for (int table = 0; table < 8; table++)
        {
            for (int selector = 0; selector < palette.Length; selector++)
            {
                palette[selector] = Adjust(expanded, Modifier(table, selector));
            }
            int error = 0;
            uint selectors = 0;
            foreach (int index in indices)
            {
                if (samples[index] < 0)
                {
                    continue;
                }
                int selector = Closest(samples[index], palette, out int pixelError);
                error += pixelError;
                if (error >= best.Error)
                {
                    break;
                }
                selectors |= ((uint)(selector & 1) << index) | ((uint)(selector & 2) << (index + 15));
            }
            if (error < best.Error)
            {
                best = new SubblockFit(color, table, selectors, error);
                if (error == 0)
                {
                    break;
                }
            }
        }
        return best;
    }

    private static int Closest(int pixel, ReadOnlySpan<int> palette, out int error)
    {
        error = int.MaxValue;
        int best = 0;
        for (int index = 0; index < palette.Length; index++)
        {
            int red = Red(pixel) - Red(palette[index]);
            int green = Green(pixel) - Green(palette[index]);
            int blue = Blue(pixel) - Blue(palette[index]);
            int distance = red * red + green * green + blue * blue;
            if (distance < error)
            {
                error = distance;
                best = index;
            }
        }
        return best;
    }

    private static int Modifier(int table, int selector) => Modifiers[table * 4 + selector];

    private static int Red(int color) => color >> 16;
    private static int Green(int color) => (color >> 8) & 255;
    private static int Blue(int color) => color & 255;
    private static int Rgb(int red, int green, int blue) => (red << 16) | (green << 8) | blue;

    private static int Adjust(int color, int modifier) => Rgb(Math.Clamp(Red(color) + modifier, 0, 255),
        Math.Clamp(Green(color) + modifier, 0, 255), Math.Clamp(Blue(color) + modifier, 0, 255));

    private static int Quantize(int red, int green, int blue, int bits) =>
        Rgb(QuantizeChannel(red, bits), QuantizeChannel(green, bits), QuantizeChannel(blue, bits));

    private static int QuantizeChannel(int value, int bits) => (Math.Clamp(value, 0, 255) * ((1 << bits) - 1) + 127) / 255;

    private static int Expand(int color, int bits) =>
        Rgb(ExpandChannel(Red(color), bits), ExpandChannel(Green(color), bits), ExpandChannel(Blue(color), bits));

    private static int ExpandChannel(int value, int bits) => bits == 5 ? (value << 3) | (value >> 2) : (value << 4) | value;

    // ===== 3. RUN: what executes when this file is used =====
    // TextureWriteRules passes original and edited pixels at each mip level.
}
