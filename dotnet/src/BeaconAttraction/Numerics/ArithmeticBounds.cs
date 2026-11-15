using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>The integer type a query computes with (MODEL.md §8.2).</summary>
internal enum ArithmeticPath
{
    /// <summary>Every predicate of the query fits in <see cref="Int128"/> (checked arithmetic).</summary>
    Int128,

    /// <summary>Some predicate may exceed <see cref="Int128"/>: compute with <see cref="BigInteger"/>.</summary>
    BigInteger,
}

/// <summary>Chooses the arithmetic of a query from the size of the coordinate differences.</summary>
internal static class ArithmeticBounds
{
    /// <summary>Bit length of a non-negative value: the smallest <c>b</c> with <c>value &lt; 2^b</c>.</summary>
    public static int BitLength(Int128 value)
    {
        if (value < Int128.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Expected a non-negative value.");
        }

        return 128 - (int)Int128.LeadingZeroCount(value);
    }

    /// <summary>
    /// The arithmetic for a query on a graph whose coordinate differences are all below
    /// <c>2^bits</c> in absolute value.
    /// </summary>
    /// <param name="bits">Bit length of the largest coordinate difference.</param>
    /// <param name="dimension">The graph's dimension (at least 1).</param>
    /// <param name="reference">Reference mode: always <see cref="ArithmeticPath.BigInteger"/>.</param>
    public static ArithmeticPath Choose(int bits, int dimension, bool reference)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bits);
        ArgumentOutOfRangeException.ThrowIfLessThan(dimension, 1);
        if (reference)
        {
            return ArithmeticPath.BigInteger;
        }

        // 2D uses the P2 tangent form: |r1 × g|·(r2·g) < 2^(2b+1) · 2^(2b+1) = 2^(4b+2).
        // P1 and P3 need less: |r·g| < 2^(2b+1).
        if (dimension == 2)
        {
            return 4 * bits + 2 <= 127 ? ArithmeticPath.Int128 : ArithmeticPath.BigInteger;
        }

        // Other dimensions use the P2 cosine form: (r1·g)²·|r2|² < d³ · 2^(6b).
        var largest = BigInteger.Pow(dimension, 3) << (6 * bits);
        return largest <= BigInteger.One << 127 ? ArithmeticPath.Int128 : ArithmeticPath.BigInteger;
    }

    /// <summary>
    /// The arithmetic for products of two coordinate differences, summed over the axes: dot
    /// products and 2×2 minors (validation, MODEL.md §2 M2). They stay below
    /// <c>d · 2^(2b)</c> in absolute value.
    /// </summary>
    public static ArithmeticPath ChooseDegreeTwo(int bits, int dimension)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bits);
        ArgumentOutOfRangeException.ThrowIfLessThan(dimension, 1);
        var largest = new BigInteger(Math.Max(dimension, 2)) << (2 * bits);
        return largest <= BigInteger.One << 127 ? ArithmeticPath.Int128 : ArithmeticPath.BigInteger;
    }
}
