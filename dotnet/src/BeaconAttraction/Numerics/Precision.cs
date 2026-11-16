using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>Outcome of scaling one input coordinate (MODEL.md §8.1, §8.2).</summary>
internal enum ScaleResult
{
    /// <summary>The coordinate was scaled exactly.</summary>
    Ok,

    /// <summary>The coordinate has more decimals than the graph's precision <c>k</c>.</summary>
    TooManyDecimals,

    /// <summary>The scaled coordinate exceeds <see cref="Precision.Limit"/> in absolute value.</summary>
    OverLimit,
}

/// <summary>
/// The fixed number of decimals <c>k</c> of a graph, and every conversion between
/// <see cref="decimal"/> and the stored integers <c>X = value · 10^k</c> (MODEL.md §8.1).
/// </summary>
internal readonly struct Precision
{
    /// <summary>The largest allowed <c>k</c>: the most decimals a <see cref="decimal"/> can hold.</summary>
    public const int MaxDecimals = 28;

    /// <summary>Hard limit on a scaled coordinate: <c>|X| ≤ 2^126 − 1</c>, so any difference fits in <see cref="Int128"/>.</summary>
    public static readonly Int128 Limit = (Int128.One << 126) - 1;

    private static readonly Int128[] _powersOf10 = BuildPowersOf10();

    private static readonly Int128 _maxDecimalMantissa = (Int128.One << 96) - 1;

    private Precision(int decimals)
    {
        Decimals = decimals;
        Scale = _powersOf10[decimals];
    }

    /// <summary>The number of decimals <c>k</c>.</summary>
    public int Decimals { get; }

    /// <summary><c>10^k</c>.</summary>
    public Int128 Scale { get; }

    /// <summary>Creates a precision of <paramref name="decimals"/> places, <c>0 ≤ k ≤ 28</c>.</summary>
    public static Precision Create(int decimals)
    {
        if (decimals is < 0 or > MaxDecimals)
        {
            throw new ArgumentOutOfRangeException(
                nameof(decimals), decimals, $"The number of decimals must be between 0 and {MaxDecimals}.");
        }

        return new Precision(decimals);
    }

    /// <summary>Scales a <see cref="decimal"/> exactly. Trailing zeros beyond <c>k</c> are accepted.</summary>
    public ScaleResult TryScale(decimal value, out Int128 scaled)
    {
        scaled = Int128.Zero;
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(value, bits);

        // value = mantissa / 10^scale, with a 96-bit unsigned mantissa.
        var mantissa = (Int128)new UInt128((uint)bits[2], ((ulong)(uint)bits[1] << 32) | (uint)bits[0]);
        var scale = (bits[3] >> 16) & 0xFF;
        var negative = bits[3] < 0;

        if (scale > Decimals)
        {
            var divisor = _powersOf10[scale - Decimals];
            if (mantissa % divisor != Int128.Zero)
            {
                return ScaleResult.TooManyDecimals;
            }

            mantissa /= divisor;
        }
        else
        {
            var factor = _powersOf10[Decimals - scale];
            if (mantissa > Limit / factor)
            {
                return ScaleResult.OverLimit;
            }

            mantissa *= factor;
        }

        if (mantissa > Limit)
        {
            return ScaleResult.OverLimit;
        }

        scaled = negative ? -mantissa : mantissa;
        return ScaleResult.Ok;
    }

    /// <summary>
    /// The inverse of <see cref="TryScale"/>: a stored value back in original units,
    /// <c>scaled / 10^k</c>, exactly. Trailing zeros are dropped, so <c>0.10</c> comes back as
    /// <c>0.1</c>.
    /// </summary>
    /// <exception cref="OverflowException">
    /// The value does not fit a <see cref="decimal"/>. Values stored through
    /// <see cref="TryScale"/> always fit, because each came from a <see cref="decimal"/>.
    /// </exception>
    public decimal ToDecimal(Int128 scaled)
    {
        var negative = scaled < Int128.Zero;
        var mantissa = Int128.Abs(scaled);
        var scale = Decimals;
        while (scale > 0 && mantissa % 10 == Int128.Zero)
        {
            mantissa /= 10;
            scale--;
        }

        if (mantissa > _maxDecimalMantissa)
        {
            throw new OverflowException("The value does not fit a decimal.");
        }

        return MakeDecimal((UInt128)mantissa, negative, scale);
    }

    /// <summary>
    /// A scaled fraction in original units, <c>numerator / (denominator · 10^k)</c>, rounded to
    /// the nearest <see cref="decimal"/> with as many digits as it holds (ties to even). Exact
    /// whenever the value has a short enough decimal form. Used for dead points (MODEL.md §5).
    /// </summary>
    public decimal ToDecimal(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.Sign <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator), "The denominator must be positive.");
        }

        var negative = numerator.Sign < 0;
        var magnitude = BigInteger.Abs(numerator);
        var divisor = denominator * (BigInteger)Scale;
        var maxMantissa = (BigInteger)_maxDecimalMantissa;

        // Try the largest decimal scale first: it keeps the most digits.
        for (var scale = MaxDecimals; scale >= 0; scale--)
        {
            var mantissa = RoundHalfEven(magnitude * BigInteger.Pow(10, scale), divisor);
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

            return MakeDecimal((UInt128)mantissa, negative && !mantissa.IsZero, scale);
        }

        throw new OverflowException("The value does not fit a decimal.");
    }

    private static decimal MakeDecimal(UInt128 mantissa, bool negative, int scale) =>
        new((int)(uint)mantissa, (int)(uint)(mantissa >> 32), (int)(uint)(mantissa >> 64), negative, (byte)scale);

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

    private static Int128[] BuildPowersOf10()
    {
        var table = new Int128[39];
        table[0] = Int128.One;
        for (var i = 1; i < table.Length; i++)
        {
            table[i] = table[i - 1] * 10;
        }

        return table;
    }
}
