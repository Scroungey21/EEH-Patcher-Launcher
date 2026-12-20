// FILE: launcher/Core/Rules/DxtTextureWriteRules.cs
// WHAT: Encodes changed DXT1 and DXT5 blocks in place while preserving all untouched compressed blocks.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/RgbaImage.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

internal static class DxtTextureWriteRules
{
    private const int BlockSide = 4;
    private const int Outside = -1;
    private readonly record struct BlockChanges(bool Color, bool Alpha);
    private readonly record struct ColorFit(ushort First, ushort Second, uint Selectors, int Error);
    private readonly record struct AlphaFit(byte First, byte Second, ulong Selectors, int Error);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static bool CanEncode(int format) => format is 10 or 12;

    public static void WriteLevel(RgbaImage image, RgbaImage reference, ReadOnlySpan<byte> original, Span<byte> destination, bool fullAlpha)
    {
        original.CopyTo(destination);
        Span<int> colors = stackalloc int[16];
        Span<byte> alphas = stackalloc byte[16];
        int blockBytes = fullAlpha ? 16 : 8;
        int offset = 0;
        for (int bottom = 0; bottom < image.Height; bottom += BlockSide)
        {
            for (int left = 0; left < image.Width; left += BlockSide)
            {
                BlockChanges changes = ReadBlock(image, reference, left, bottom, colors, alphas, fullAlpha);
                if (changes.Color || changes.Alpha)
                    WriteBlock(colors, alphas, original.Slice(offset, blockBytes), destination.Slice(offset, blockBytes), fullAlpha, changes);
                offset += blockBytes;
            }
        }
    }

    private static BlockChanges ReadBlock(RgbaImage image, RgbaImage reference, int left, int bottom, Span<int> colors,
        Span<byte> alphas, bool fullAlpha)
    {
        bool colorChanged = false, alphaChanged = false;
        for (int position = 0; position < colors.Length; position++)
        {
            int x = left + position % BlockSide;
            int y = image.Height - 1 - (bottom + position / BlockSide);
            if (x >= image.Width || y < 0)
            {
                colors[position] = Outside;
                alphas[position] = 0;
                continue;
            }
            int index = (y * image.Width + x) * 4;
            ReadOnlySpan<byte> edited = image.Pixels.AsSpan(index, 4);
            ReadOnlySpan<byte> baseline = reference.Pixels.AsSpan(index, 4);
            alphas[position] = edited[3];
            colors[position] = ReadColor(edited);
            colorChanged |= colors[position] != ReadColor(baseline);
            if (fullAlpha) alphaChanged |= edited[3] != baseline[3];
        }
        return new BlockChanges(colorChanged, alphaChanged);
    }

    // Unity TextureFormat.DXT1 stores RGB. DXT5 adds a separate interpolated alpha block.
    // See https://docs.unity.cn/550/Documentation/ScriptReference/TextureFormat.DXT1.html
    // Layout and interpolation: https://learn.microsoft.com/en-us/windows/win32/direct3d10/d3d10-graphics-programming-guide-resources-block-compression
    private static void WriteBlock(ReadOnlySpan<int> colors, ReadOnlySpan<byte> alphas, ReadOnlySpan<byte> original,
        Span<byte> destination, bool fullAlpha, BlockChanges changes)
    {
        if (fullAlpha)
        {
            if (changes.Alpha)
            {
                AlphaFit alpha = FitAlpha(colors, alphas, original[0], original[1]);
                BinaryPrimitives.WriteUInt64LittleEndian(destination, (alpha.Selectors << 16) | ((ulong)alpha.Second << 8) | alpha.First);
            }
            original = original[8..];
            destination = destination[8..];
        }
        if (!changes.Color) return;
        ColorFit fit = FitColors(colors, BinaryPrimitives.ReadUInt16LittleEndian(original),
            BinaryPrimitives.ReadUInt16LittleEndian(original[2..]));
        BinaryPrimitives.WriteUInt16LittleEndian(destination, fit.First);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[2..], fit.Second);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[4..], fit.Selectors);
    }

    private static int ReadColor(ReadOnlySpan<byte> pixel) => (pixel[0] << 16) | (pixel[1] << 8) | pixel[2];

    private static ColorFit FitColors(ReadOnlySpan<int> samples, ushort first, ushort second)
    {
        ColorFit best = ScoreColors(samples, first, second);
        if (best.Error == 0) return best;
        (int minimum, int maximum) = ColorBounds(samples);
        ConsiderColors(samples, Quantize(minimum), Quantize(maximum), ref best);
        if (best.Error != 0)
        {
            (int near, int far) = FarthestPair(samples);
            ConsiderColors(samples, Quantize(near), Quantize(far), ref best);
        }
        if (best.Error != 0) RefineColors(samples, ref best);
        return best;
    }

    private static (int Minimum, int Maximum) ColorBounds(ReadOnlySpan<int> samples)
    {
        int lowRed = 255, lowGreen = 255, lowBlue = 255;
        int highRed = 0, highGreen = 0, highBlue = 0;
        foreach (int color in samples)
        {
            if (color < 0) continue;
            int red = color >> 16, green = (color >> 8) & 255, blue = color & 255;
            lowRed = Math.Min(lowRed, red);
            lowGreen = Math.Min(lowGreen, green);
            lowBlue = Math.Min(lowBlue, blue);
            highRed = Math.Max(highRed, red);
            highGreen = Math.Max(highGreen, green);
            highBlue = Math.Max(highBlue, blue);
        }
        return ((lowRed << 16) | (lowGreen << 8) | lowBlue, (highRed << 16) | (highGreen << 8) | highBlue);
    }

    private static (int First, int Second) FarthestPair(ReadOnlySpan<int> samples)
    {
        int first = 0, second = 0, greatest = -1;
        for (int i = 0; i < samples.Length; i++)
        {
            if (samples[i] < 0) continue;
            for (int j = i; j < samples.Length; j++)
            {
                if (samples[j] < 0) continue;
                int distance = Distance(samples[i], samples[j]);
                if (distance <= greatest) continue;
                first = samples[i];
                second = samples[j];
                greatest = distance;
            }
        }
        return (first, second);
    }

    private static void RefineColors(ReadOnlySpan<int> samples, ref ColorFit best)
    {
        ReadOnlySpan<int> weights = [1, 32, 2048];
        ReadOnlySpan<int> limits = [31, 63, 31];
        for (int pass = 0; pass < 2 && best.Error != 0; pass++)
        {
            int previous = best.Error;
            for (int component = 0; component < weights.Length; component++)
            {
                int weight = weights[component], limit = limits[component];
                for (int delta = -1; delta <= 1; delta += 2)
                {
                    if (Neighbor(best.First, weight, limit, delta) is ushort first)
                        ConsiderColors(samples, first, best.Second, ref best);
                    if (Neighbor(best.Second, weight, limit, delta) is ushort second)
                        ConsiderColors(samples, best.First, second, ref best);
                }
            }
            if (best.Error == previous) break;
        }
    }

    private static ushort? Neighbor(ushort endpoint, int weight, int limit, int delta)
    {
        int value = ((endpoint / weight) & limit) + delta;
        return value >= 0 && value <= limit ? (ushort)(endpoint + delta * weight) : null;
    }

    private static void ConsiderColors(ReadOnlySpan<int> samples, ushort first, ushort second, ref ColorFit best)
    {
        ColorFit candidate = ScoreColors(samples, first, second);
        if (candidate.Error < best.Error) best = candidate;
    }

    private static ColorFit ScoreColors(ReadOnlySpan<int> samples, ushort first, ushort second)
    {
        OrderEndpoints(ref first, ref second);
        Span<int> palette = stackalloc int[4];
        palette[0] = Expand(first);
        palette[1] = Expand(second);
        palette[2] = Mix(palette[0], palette[1], 2, 1);
        palette[3] = Mix(palette[0], palette[1], 1, 2);
        uint selectors = 0;
        int error = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            if (samples[i] == Outside) continue;
            (int selector, int distance) = ClosestColor(samples[i], palette);
            selectors |= (uint)selector << (2 * i);
            error += distance;
        }
        return new ColorFit(first, second, selectors, error);
    }

    private static void OrderEndpoints(ref ushort first, ref ushort second)
    {
        if (first < second) (first, second) = (second, first);
        if (first != second) return;
        if (first == 0) first = 1;
        else second--;
    }

    private static (int Selector, int Distance) ClosestColor(int color, ReadOnlySpan<int> palette)
    {
        int best = 0, lowest = int.MaxValue;
        for (int index = 0; index < palette.Length; index++)
        {
            int distance = Distance(color, palette[index]);
            if (distance >= lowest) continue;
            best = index;
            lowest = distance;
        }
        return (best, lowest);
    }

    private static int Distance(int first, int second)
    {
        int red = (first >> 16) - (second >> 16);
        int green = ((first >> 8) & 255) - ((second >> 8) & 255);
        int blue = (first & 255) - (second & 255);
        return red * red + green * green + blue * blue;
    }

    private static ushort Quantize(int color)
    {
        int red = ((color >> 16) * 31 + 127) / 255;
        int green = (((color >> 8) & 255) * 63 + 127) / 255;
        int blue = ((color & 255) * 31 + 127) / 255;
        return (ushort)((red << 11) | (green << 5) | blue);
    }

    private static int Expand(ushort color)
    {
        int red = (color >> 11) & 31, green = (color >> 5) & 63, blue = color & 31;
        return (((red << 3) | (red >> 2)) << 16) | (((green << 2) | (green >> 4)) << 8) | ((blue << 3) | (blue >> 2));
    }

    private static int Mix(int first, int second, int firstWeight, int secondWeight)
    {
        int divisor = firstWeight + secondWeight;
        int red = ((first >> 16) * firstWeight + (second >> 16) * secondWeight) / divisor;
        int green = (((first >> 8) & 255) * firstWeight + ((second >> 8) & 255) * secondWeight) / divisor;
        int blue = ((first & 255) * firstWeight + (second & 255) * secondWeight) / divisor;
        return (red << 16) | (green << 8) | blue;
    }

    private static AlphaFit FitAlpha(ReadOnlySpan<int> colors, ReadOnlySpan<byte> alphas, byte first, byte second)
    {
        AlphaFit best = ScoreAlpha(colors, alphas, first, second);
        if (best.Error == 0) return best;
        byte low = 255, high = 0, innerLow = 255, innerHigh = 0;
        for (int i = 0; i < colors.Length; i++)
        {
            if (colors[i] == Outside) continue;
            byte alpha = alphas[i];
            low = Math.Min(low, alpha);
            high = Math.Max(high, alpha);
            if (alpha is 0 or 255) continue;
            innerLow = Math.Min(innerLow, alpha);
            innerHigh = Math.Max(innerHigh, alpha);
        }
        ConsiderAlpha(colors, alphas, high, low, ref best);
        ConsiderAlpha(colors, alphas, low, high, ref best);
        ConsiderAlpha(colors, alphas, 0, 255, ref best);
        if (innerLow <= innerHigh) ConsiderAlpha(colors, alphas, innerLow, innerHigh, ref best);
        if (best.Error != 0) RefineAlpha(colors, alphas, ref best);
        return best;
    }

    private static void RefineAlpha(ReadOnlySpan<int> colors, ReadOnlySpan<byte> alphas, ref AlphaFit best)
    {
        ReadOnlySpan<int> offsets = [-4, -1, 1, 4];
        for (int pass = 0; pass < 2 && best.Error != 0; pass++)
        {
            int previous = best.Error;
            foreach (int delta in offsets)
            {
                ConsiderAlpha(colors, alphas, (byte)Math.Clamp(best.First + delta, 0, 255), best.Second, ref best);
                ConsiderAlpha(colors, alphas, best.First, (byte)Math.Clamp(best.Second + delta, 0, 255), ref best);
            }
            if (best.Error == previous) break;
        }
    }

    private static void ConsiderAlpha(ReadOnlySpan<int> colors, ReadOnlySpan<byte> alphas, byte first, byte second, ref AlphaFit best)
    {
        AlphaFit candidate = ScoreAlpha(colors, alphas, first, second);
        if (candidate.Error < best.Error) best = candidate;
    }

    private static AlphaFit ScoreAlpha(ReadOnlySpan<int> colors, ReadOnlySpan<byte> alphas, byte first, byte second)
    {
        Span<byte> palette = stackalloc byte[8];
        AlphaPalette(first, second, palette);
        ulong selectors = 0;
        int error = 0;
        for (int i = 0; i < colors.Length; i++)
        {
            if (colors[i] == Outside) continue;
            int best = 0, lowest = int.MaxValue;
            for (int j = 0; j < palette.Length; j++)
            {
                int delta = alphas[i] - palette[j], distance = delta * delta;
                if (distance >= lowest) continue;
                best = j;
                lowest = distance;
            }
            selectors |= (ulong)best << (i * 3);
            error += lowest;
        }
        return new AlphaFit(first, second, selectors, error);
    }

    private static void AlphaPalette(byte first, byte second, Span<byte> palette)
    {
        palette[0] = first;
        palette[1] = second;
        int divisor = first > second ? 7 : 5;
        for (int index = 2; index <= divisor; index++)
            palette[index] = (byte)(((divisor + 1 - index) * first + (index - 1) * second) / divisor);
        if (first <= second)
        {
            palette[6] = 0;
            palette[7] = 255;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // TextureWriteRules writes a fixed-size DXT mip level at a time.
}
