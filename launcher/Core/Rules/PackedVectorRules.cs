// FILE: launcher/Core/Rules/PackedVectorRules.cs
// WHAT: Unpacks a compressed mesh's packed bit vector into integers (bits taken low first, byte by byte) or into doubles (value * range / (2^bits - 1) + start, computed in double), exactly as UnityPy 1.25.4's unpack_ints and unpack_floats do, so the OBJ text matches it number for number.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/PackedVector.cs
// EDIT HERE: MaximumBitSize; the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class PackedVectorRules
{
    public const int MaximumBitSize = 32;
    private const string BitSizeTooLarge = "A packed vector uses {0} bits per item, more than the launcher unpacks ({1}).";
    private const string DataTooShort = "A packed vector holds {0} bytes, too few for {1} items of {2} bits.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // count items from item start (every item when count is null); throws FormatException when the bytes are too few or the bit size too large.
    public static long[] Integers(PackedVector packed, long start = 0, long? count = null)
    {
        long items = count ?? packed.ItemCount;
        Check(packed, start, items);
        var values = new long[items];
        long bitPosition = packed.BitSize * start;
        long index = bitPosition / 8;
        int bit = (int)(bitPosition % 8);
        for (long item = 0; item < items; item++)
        {
            long value = 0;
            int bits = 0;
            while (bits < packed.BitSize)
            {
                value |= (long)(packed.Data[index] >> bit) << bits;
                int taken = Math.Min(packed.BitSize - bits, 8 - bit);
                bit += taken;
                bits += taken;
                if (bit == 8)
                {
                    index++;
                    bit = 0;
                }
            }
            values[item] = value & ((1L << packed.BitSize) - 1);
        }
        return values;
    }

    // The same items as doubles; a bit size of 0 gives the start value for every item.
    public static double[] Floats(PackedVector packed, long start = 0, long? count = null)
    {
        long items = count ?? packed.ItemCount;
        if (packed.BitSize == 0)
        {
            return Enumerable.Repeat((double)packed.Start, (int)items).ToArray();
        }
        double scale = packed.Range / (double)((1L << packed.BitSize) - 1);
        return Integers(packed, start, count).Select(value => (value * scale) + packed.Start).ToArray();
    }

    private static void Check(PackedVector packed, long start, long items)
    {
        if (packed.BitSize > MaximumBitSize)
        {
            throw new FormatException(string.Format(BitSizeTooLarge, packed.BitSize, MaximumBitSize));
        }
        long lastBit = packed.BitSize * (start + items);
        if (items < 0 || (lastBit + 7) / 8 > packed.Data.Length)
        {
            throw new FormatException(string.Format(DataTooShort, packed.Data.Length, items, packed.BitSize));
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/MeshGeometryRules.cs)
}
