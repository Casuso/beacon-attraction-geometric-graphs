using System.Numerics;

namespace BeaconAttraction.Numerics;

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

        // 2D uses the P2 tangent form:
        // |pq × pb|·(pr·pb) < 2^(2·bits + 1) · 2^(2·bits + 1) = 2^(4·bits + 2).
        // P1, P3 and the angular order need less: |pq·pb|, |pq × pr| < 2^(2·bits + 1).
        if (dimension == 2)
        {
            return 4 * bits + 2 <= 127 ? ArithmeticPath.Int128 : ArithmeticPath.BigInteger;
        }

        // Other dimensions use the P2 cosine form: (pq·pb)²·|pr|² < d³ · 2^(6·bits).
        var largest = BigInteger.Pow(dimension, 3) << (6 * bits);
        return largest <= BigInteger.One << 127 ? ArithmeticPath.Int128 : ArithmeticPath.BigInteger;
    }

    /// <summary>
    /// The arithmetic for products of two coordinate differences, summed over the axes: dot
    /// products and 2×2 minors (validation, MODEL.md §2 M2). They stay below
    /// <c>d · 2^(2·bits)</c> in absolute value.
    /// </summary>
    public static ArithmeticPath ChooseDegreeTwo(int bits, int dimension)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bits);
        ArgumentOutOfRangeException.ThrowIfLessThan(dimension, 1);
        var largest = new BigInteger(Math.Max(dimension, 2)) << (2 * bits);
        return largest <= BigInteger.One << 127 ? ArithmeticPath.Int128 : ArithmeticPath.BigInteger;
    }
}
