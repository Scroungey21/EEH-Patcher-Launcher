// FILE: launcher/Core/Rules/PowerTextureRules.cs
// WHAT: Decodes PVRTC1 4-bpp RGB and RGBA texels and re-encodes edits while keeping words outside the interpolation footprint.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/RgbaImage.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

internal static class PowerTextureRules
{
    private const int Side = 4;
    private const int WordBytes = 8;
    private const byte Edited = 1;
    private const byte EndpointsChanged = 2;
    private readonly record struct Pixel(byte Red, byte Green, byte Blue, byte Alpha);
    private readonly record struct ColorPair(Pixel Low, Pixel High);
    private readonly record struct Modulation(uint Bits, int Error);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static bool CanEncode(int format) => format is 32 or 33;

    public static byte[] Decode(ReadOnlySpan<byte> source, int width, int height, bool opaque)
    {
        int columns = Math.Max(2, width / Side), rows = Math.Max(2, height / Side);
        var grid = new ColorPair[columns * rows];
        for (int index = 0; index < grid.Length; index++)
        {
            int position = WordOffset(index % columns, index / columns, columns, rows);
            grid[index] = DecodeColors(BinaryPrimitives.ReadUInt32LittleEndian(source[(position + 4)..]));
        }
        var output = new byte[width * height * 4];
        for (int bottom = 0; bottom < height; bottom += Side)
        {
            for (int left = 0; left < width; left += Side)
            {
                int position = WordOffset(left / Side, bottom / Side, columns, rows);
                DecodeWord(source[position..], grid, columns, left, bottom, (width, height), output, opaque);
            }
        }
        return output;
    }

    private static void DecodeWord(ReadOnlySpan<byte> source, ReadOnlySpan<ColorPair> grid, int columns, int left, int bottom,
        (int Width, int Height) size, Span<byte> output, bool opaque)
    {
        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(source);
        bool punch = (source[4] & 1) != 0;
        for (int y = bottom; y < Math.Min(bottom + Side, size.Height); y++)
        {
            for (int x = left; x < Math.Min(left + Side, size.Width); x++)
            {
                int selector = (int)((bits >> (((y - bottom) * Side + x - left) * 2)) & 3);
                Pixel pixel = Mix(Interpolate(grid, x, y, columns), selector, punch);
                int position = (y * size.Width + x) * 4;
                output[position] = pixel.Red;
                output[position + 1] = pixel.Green;
                output[position + 2] = pixel.Blue;
                output[position + 3] = opaque ? byte.MaxValue : pixel.Alpha;
            }
        }
    }

    public static void WriteLevel(RgbaImage image, RgbaImage reference, ReadOnlySpan<byte> source, Span<byte> destination, bool opaque)
    {
        source.CopyTo(destination);
        int columns = Math.Max(2, image.Width / Side), rows = Math.Max(2, image.Height / Side);
        byte[] changes = MarkEdits(image, reference, columns, rows, opaque);
        if (Array.IndexOf(changes, Edited) < 0)
        {
            return;
        }
        var original = new ColorPair[changes.Length];
        var fitted = new ColorPair[changes.Length];
        FitColors(image, source, destination, changes, original, fitted, columns, opaque);
        for (int index = 0; index < changes.Length; index++)
        {
            int x = index % columns, y = index / columns;
            if (Affected(changes, x, y, columns, rows))
            {
                int offset = WordOffset(x, y, columns, rows);
                FitSelectors(image, reference, original, fitted, columns, x, y, source[offset..], destination[offset..], opaque);
            }
        }
    }

    private static byte[] MarkEdits(RgbaImage image, RgbaImage reference, int columns, int rows, bool opaque)
    {
        var words = new byte[columns * rows];
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                if (HasEdits(image, reference, x * Side, y * Side, opaque))
                {
                    words[y * columns + x] = Edited;
                }
            }
        }
        return words;
    }

    private static bool HasEdits(RgbaImage image, RgbaImage reference, int left, int bottom, bool opaque)
    {
        for (int y = bottom; y < bottom + Side; y++)
        {
            for (int x = left; x < left + Side; x++)
            {
                if (Error(At(image, x, y), At(reference, x, y), opaque) != 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static void FitColors(RgbaImage image, ReadOnlySpan<byte> source, Span<byte> destination, Span<byte> changes,
        Span<ColorPair> original, Span<ColorPair> fitted, int columns, bool opaque)
    {
        int rows = changes.Length / columns;
        for (int index = 0; index < changes.Length; index++)
        {
            int x = index % columns, y = index / columns;
            int position = WordOffset(x, y, columns, rows) + 4;
            uint before = BinaryPrimitives.ReadUInt32LittleEndian(source[position..]);
            uint after = before;
            if (changes[index] != 0)
            {
                ColorPair endpoints = ChooseColors(image, x * Side, y * Side, opaque);
                after = EncodeColors(endpoints, opaque) | (before & 1);
                if (after != before)
                {
                    changes[index] |= EndpointsChanged;
                    BinaryPrimitives.WriteUInt32LittleEndian(destination[position..], after);
                }
            }
            original[index] = DecodeColors(before);
            fitted[index] = DecodeColors(after);
        }
    }

    // A PVRTC endpoint contributes to texels up to three positions from its center on either axis.
    private static ColorPair ChooseColors(RgbaImage image, int left, int bottom, bool opaque)
    {
        Pixel first = Farthest(image, left, bottom, At(image, left + 2, bottom + 2), opaque);
        Pixel second = Farthest(image, left, bottom, first, opaque);
        return Order(first, opaque) <= Order(second, opaque) ? new ColorPair(first, second) : new ColorPair(second, first);
    }

    private static Pixel Farthest(RgbaImage image, int left, int bottom, Pixel origin, bool opaque)
    {
        Pixel best = origin;
        int largest = 0;
        for (int y = bottom - 1; y <= bottom + 5; y++)
        {
            for (int x = left - 1; x <= left + 5; x++)
            {
                Pixel sample = At(image, x, y);
                int distance = Error(sample, origin, opaque);
                if (distance > largest)
                {
                    best = sample;
                    largest = distance;
                }
            }
        }
        return best;
    }

    private static int Order(Pixel color, bool opaque) =>
        3 * color.Red + 6 * color.Green + color.Blue + (opaque ? 0 : 8 * color.Alpha);

    private static bool Affected(ReadOnlySpan<byte> changes, int x, int y, int columns, int rows)
    {
        if (changes[y * columns + x] != 0)
        {
            return true;
        }
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if ((changes[GridIndex(x + dx, y + dy, columns, rows)] & EndpointsChanged) != 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static void FitSelectors(RgbaImage image, RgbaImage reference, ColorPair[] original, ColorPair[] fitted,
        int columns, int wordX, int wordY, ReadOnlySpan<byte> source, Span<byte> destination, bool opaque)
    {
        uint prior = BinaryPrimitives.ReadUInt32LittleEndian(source);
        bool priorPunch = (source[4] & 1) != 0;
        Modulation normal = default, punch = default;
        for (int index = 0; index < Side * Side; index++)
        {
            int x = wordX * Side + index % Side, y = wordY * Side + index / Side;
            int selector = (int)((prior >> (index * 2)) & 3u);
            Pixel target = At(image, x, y);
            if (Error(target, At(reference, x, y), opaque) == 0)
            {
                // The source may have authored mip pixels that differ from the downscaled level-zero reference.
                target = Mix(Interpolate(original, x, y, columns), selector, priorPunch);
            }
            ColorPair ends = Interpolate(fitted, x, y, columns);
            var costs = (Low: Error(target, ends.Low, opaque), High: Error(target, ends.High, opaque));
            normal = ChooseSelector(normal, ends, target, costs, selector, index, usePunch: false, opaque);
            punch = ChooseSelector(punch, ends, target, costs, selector, index, usePunch: true, opaque);
        }
        bool usePunch = punch.Error < normal.Error || (priorPunch && punch.Error == normal.Error);
        BinaryPrimitives.WriteUInt32LittleEndian(destination, usePunch ? punch.Bits : normal.Bits);
        destination[4] = (byte)((destination[4] & ~1) | (usePunch ? 1 : 0));
    }

    private static Modulation ChooseSelector(Modulation result, ColorPair pair, Pixel target, (int Low, int High) costs,
        int previous, int index, bool usePunch, bool opaque)
    {
        int best = previous, lowest = SelectorError(pair, target, costs, previous, usePunch, opaque);
        for (int selector = 0; selector < 4 && lowest > 0; selector++)
        {
            if (selector == previous)
            {
                continue;
            }
            int distance = SelectorError(pair, target, costs, selector, usePunch, opaque);
            if (distance < lowest)
            {
                best = selector;
                lowest = distance;
            }
        }
        return new Modulation(result.Bits | ((uint)best << (index * 2)), result.Error + lowest);
    }

    private static int SelectorError(ColorPair pair, Pixel target, (int Low, int High) costs, int selector, bool punch, bool opaque) =>
        selector switch { 0 => costs.Low, 3 => costs.High, _ => Error(target, Mix(pair, selector, punch), opaque) };

    private static ColorPair Interpolate(ReadOnlySpan<ColorPair> grid, int x, int y, int columns)
    {
        int rows = grid.Length / columns;
        int left = (x - 2) >> 2, bottom = (y - 2) >> 2;
        int rightWeight = (x - 2) & 3, topWeight = (y - 2) & 3;
        ColorPair corner = grid[GridIndex(left, bottom, columns, rows)];
        ColorPair right = grid[GridIndex(left + 1, bottom, columns, rows)];
        ColorPair top = grid[GridIndex(left, bottom + 1, columns, rows)];
        ColorPair diagonal = grid[GridIndex(left + 1, bottom + 1, columns, rows)];
        return new ColorPair(
            Bilinear(corner.Low, right.Low, top.Low, diagonal.Low, rightWeight, topWeight),
            Bilinear(corner.High, right.High, top.High, diagonal.High, rightWeight, topWeight));
    }

    private static Pixel Bilinear(Pixel corner, Pixel right, Pixel top, Pixel diagonal, int x, int y)
    {
        int cornerWeight = (Side - x) * (Side - y), rightWeight = x * (Side - y);
        int topWeight = (Side - x) * y, diagonalWeight = x * y;
        int red = corner.Red * cornerWeight + right.Red * rightWeight + top.Red * topWeight + diagonal.Red * diagonalWeight;
        int green = corner.Green * cornerWeight + right.Green * rightWeight + top.Green * topWeight + diagonal.Green * diagonalWeight;
        int blue = corner.Blue * cornerWeight + right.Blue * rightWeight + top.Blue * topWeight + diagonal.Blue * diagonalWeight;
        int alpha = corner.Alpha * cornerWeight + right.Alpha * rightWeight + top.Alpha * topWeight + diagonal.Alpha * diagonalWeight;
        return new Pixel((byte)((red >> 1) + (red >> 6)), (byte)((green >> 1) + (green >> 6)),
            (byte)((blue >> 1) + (blue >> 6)), (byte)(alpha + (alpha >> 4)));
    }

    private static Pixel Mix(ColorPair pair, int selector, bool punch)
    {
        int weight = selector switch { 0 => 0, 3 => 8, _ when punch => 4, 1 => 3, _ => 5 };
        int inverse = 8 - weight;
        return new Pixel(
            (byte)((pair.Low.Red * inverse + pair.High.Red * weight) >> 3),
            (byte)((pair.Low.Green * inverse + pair.High.Green * weight) >> 3),
            (byte)((pair.Low.Blue * inverse + pair.High.Blue * weight) >> 3),
            punch && selector == 2 ? (byte)0 : (byte)((pair.Low.Alpha * inverse + pair.High.Alpha * weight) >> 3));
    }

    // Endpoint field widths, fixed-point interpolation, and word order follow sections 24.2.1–24.2.5 of the Khronos data format.
    private static uint EncodeColors(ColorPair colors, bool opaque) =>
        PackColor(colors.Low, lowEndpoint: true, opaque) | (PackColor(colors.High, lowEndpoint: false, opaque) << 16);

    private static uint PackColor(Pixel pixel, bool lowEndpoint, bool opaque)
    {
        int lowBit = lowEndpoint ? 1 : 0;
        if (opaque || pixel.Alpha >= 247)
        {
            return (uint)(0x8000 | (Quantize(pixel.Red, 5) << 10) | (Quantize(pixel.Green, 5) << 5)
                | (Quantize(pixel.Blue, 5 - lowBit) << lowBit));
        }
        return (uint)((Math.Min(7, (pixel.Alpha + 17) / 34) << 12)
            | (Quantize(pixel.Red, 4) << 8) | (Quantize(pixel.Green, 4) << 4) | (Quantize(pixel.Blue, 4 - lowBit) << lowBit));
    }

    private static ColorPair DecodeColors(uint word) =>
        new(UnpackColor((int)(word & 0xffff), lowEndpoint: true), UnpackColor((int)(word >> 16), lowEndpoint: false));

    private static Pixel UnpackColor(int code, bool lowEndpoint)
    {
        int lowBit = lowEndpoint ? 1 : 0, blue = code >> lowBit;
        if ((code & 0x8000) != 0)
        {
            return new Pixel((byte)((code >> 10) & 31), (byte)((code >> 5) & 31),
                lowEndpoint ? ExpandFour(blue & 15) : (byte)(blue & 31), 15);
        }
        return new Pixel(ExpandFour((code >> 8) & 15), ExpandFour((code >> 4) & 15),
            lowEndpoint ? ExpandThree(blue & 7) : ExpandFour(blue & 15), (byte)((code >> 11) & 14));
    }

    private static byte ExpandFour(int value) => (byte)((value << 1) | (value >> 3));
    private static byte ExpandThree(int value) => (byte)((value << 2) | (value >> 1));
    private static int Quantize(byte value, int bits) => (value * ((1 << bits) - 1) + 127) / 255;

    private static int GridIndex(int x, int y, int columns, int rows) =>
        (y & (rows - 1)) * columns + (x & (columns - 1));

    private static int WordOffset(int x, int y, int columns, int rows)
    {
        int shorter = Math.Min(columns, rows);
        int index = 0, shift = 0;
        for (int mask = 1; mask < shorter; mask <<= 1, shift++)
        {
            index |= ((x & mask) << (shift + 1)) | ((y & mask) << shift);
        }
        int extra = columns > rows ? x : y;
        return (index | ((extra & ~(shorter - 1)) << shift)) * WordBytes;
    }

    private static Pixel At(RgbaImage image, int x, int y)
    {
        x &= image.Width - 1;
        y &= image.Height - 1;
        int offset = ((image.Height - 1 - y) * image.Width + x) * 4;
        return new Pixel(image.Pixels[offset], image.Pixels[offset + 1], image.Pixels[offset + 2], image.Pixels[offset + 3]);
    }

    private static int Error(Pixel first, Pixel second, bool opaque)
    {
        int red = first.Red - second.Red, green = first.Green - second.Green, blue = first.Blue - second.Blue;
        int alpha = opaque ? 0 : first.Alpha - second.Alpha;
        return red * red + green * green + blue * blue + 2 * alpha * alpha;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // TextureWriteRules passes one logical mip level and its original encoded bytes.
}
