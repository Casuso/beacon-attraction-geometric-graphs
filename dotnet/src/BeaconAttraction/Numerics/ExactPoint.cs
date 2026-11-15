using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>
/// An exact rational point in original units: <c>Numerators[i] / Denominator</c>. Used for
/// dead points (MODEL.md §5, P3): <c>f = (m·u + n·(v − u)) / m</c>.
/// </summary>
internal readonly struct ExactPoint
{
    private readonly BigInteger[] _numerators;

    private ExactPoint(BigInteger[] numerators, BigInteger denominator)
    {
        _numerators = numerators;
        Denominator = denominator;
    }

    /// <summary>The numerators, one per coordinate.</summary>
    public ReadOnlySpan<BigInteger> Numerators => _numerators;

    /// <summary>The common denominator, positive.</summary>
    public BigInteger Denominator { get; }

    /// <summary>The number of coordinates.</summary>
    public int Dimension => _numerators.Length;

    /// <summary>
    /// The dead point on the edge from <paramref name="u"/> to <paramref name="v"/> (scaled
    /// coordinates), with P3's integers <paramref name="n"/> and <paramref name="m"/>.
    /// </summary>
    public static ExactPoint DeadPoint(
        ReadOnlySpan<Int128> u, ReadOnlySpan<Int128> v, BigInteger n, BigInteger m, Precision precision)
    {
        if (u.Length != v.Length)
        {
            throw new ArgumentException("u and v must have the same dimension.");
        }

        if (m.Sign <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(m), "m must be positive.");
        }

        var numerators = new BigInteger[u.Length];
        for (var i = 0; i < u.Length; i++)
        {
            BigInteger ui = u[i];
            BigInteger vi = v[i];
            numerators[i] = (m * ui) + (n * (vi - ui));
        }

        return new ExactPoint(numerators, m * (BigInteger)precision.Scale);
    }

    /// <summary>Coordinate <paramref name="i"/> as a reduced fraction, denominator positive.</summary>
    public (BigInteger Numerator, BigInteger Denominator) Coordinate(int i)
    {
        var gcd = BigInteger.GreatestCommonDivisor(_numerators[i], Denominator);
        return (_numerators[i] / gcd, Denominator / gcd);
    }

    /// <summary>Coordinate <paramref name="i"/> as <c>"n/d"</c>, or <c>"n"</c> when the denominator is 1.</summary>
    public string CoordinateString(int i)
    {
        var (num, den) = Coordinate(i);
        return den.IsOne ? num.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : $"{num.ToString(System.Globalization.CultureInfo.InvariantCulture)}/{den.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// The point as <see cref="decimal"/> coordinates, each rounded to the nearest value with
    /// as many digits as a <see cref="decimal"/> holds (ties to even). Exact when the value has a
    /// short enough decimal form.
    /// </summary>
    public decimal[] ToDecimal()
    {
        var result = new decimal[_numerators.Length];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = RationalToDecimal(_numerators[i], Denominator);
        }

        return result;
    }

    /// <summary>Rounds <c>numerator / denominator</c> (denominator &gt; 0) to a <see cref="decimal"/>.</summary>
    internal static decimal RationalToDecimal(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.Sign <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator), "The denominator must be positive.");
        }

        var negative = numerator.Sign < 0;
        var magnitude = BigInteger.Abs(numerator);
        var maxMantissa = (BigInteger.One << 96) - 1;

        // Try the largest scale first: it keeps the most digits.
        for (var scale = 28; scale >= 0; scale--)
        {
            var mantissa = RoundHalfEven(magnitude * BigInteger.Pow(10, scale), denominator);
            if (mantissa > maxMantissa)
            {
                continue;
            }

            // Drop trailing zeros, so 1/4 prints as 0.25 rather than 0.2500…0.
            while (scale > 0 && (mantissa % 10).IsZero)
            {
                mantissa /= 10;
                scale--;
            }

            var bytes = mantissa.ToByteArray(isUnsigned: true, isBigEndian: false);
            Span<byte> padded = stackalloc byte[12];
            bytes.AsSpan().CopyTo(padded);
            var lo = BitConverter.ToInt32(padded[..4]);
            var mid = BitConverter.ToInt32(padded[4..8]);
            var hi = BitConverter.ToInt32(padded[8..12]);
            return new decimal(lo, mid, hi, negative && !mantissa.IsZero, (byte)scale);
        }

        throw new OverflowException("The value is too large for a decimal.");
    }

    private static BigInteger RoundHalfEven(BigInteger dividend, BigInteger divisor)
    {
        var quotient = BigInteger.DivRem(dividend, divisor, out var remainder);
        var twice = remainder * 2;
        if (twice > divisor || (twice == divisor && !quotient.IsEven))
        {
            quotient += 1;
        }

        return quotient;
    }
}
