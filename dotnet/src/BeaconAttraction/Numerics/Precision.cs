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

    /// <summary>The coordinate is NaN or infinite.</summary>
    NotFinite,
}

/// <summary>
/// The fixed number of decimals <c>k</c> of a graph, and the exact conversion of input
/// coordinates to scaled integers <c>X = value · 10^k</c> (MODEL.md §8.1).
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

    /// <summary><c>10^e</c> for <c>0 ≤ e ≤ 38</c>.</summary>
    public static Int128 PowerOf10(int e) => _powersOf10[e];

    /// <summary>
    /// Scales a value of any supported input type (<see cref="decimal"/>, <see cref="double"/>,
    /// <see cref="float"/>, <see cref="long"/>, <see cref="int"/>) by forwarding to its overload.
    /// The JIT compiles one copy per type, in which the type tests are constants.
    /// </summary>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not a supported input type.</exception>
    public ScaleResult TryScale<T>(T value, out Int128 scaled)
        where T : struct, INumberBase<T>
    {
        if (typeof(T) == typeof(decimal))
        {
            return TryScale((decimal)(object)value, out scaled);
        }

        if (typeof(T) == typeof(double))
        {
            return TryScale((double)(object)value, out scaled);
        }

        if (typeof(T) == typeof(float))
        {
            return TryScale((float)(object)value, out scaled);
        }

        if (typeof(T) == typeof(long))
        {
            return TryScale((long)(object)value, out scaled);
        }

        if (typeof(T) == typeof(int))
        {
            return TryScale((int)(object)value, out scaled);
        }

        throw new NotSupportedException($"Coordinates of type {typeof(T).Name} are not supported.");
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
    /// Scales a <see cref="double"/>: it is first converted to <see cref="decimal"/>, which
    /// keeps at most 15 significant digits (so <c>0.1</c> and <c>0.1 + 0.2 → 0.3</c> are exact).
    /// </summary>
    public ScaleResult TryScale(double value, out Int128 scaled)
    {
        scaled = Int128.Zero;
        if (!double.IsFinite(value))
        {
            return ScaleResult.NotFinite;
        }

        if (Math.Abs(value) >= (double)decimal.MaxValue)
        {
            return ScaleResult.OverLimit;
        }

        return TryScale((decimal)value, out scaled);
    }

    /// <summary>
    /// Scales a <see cref="float"/>: it is first converted to <see cref="decimal"/>, which
    /// keeps at most 7 significant digits (so <c>0.1f</c> becomes exactly <c>0.1</c>).
    /// </summary>
    public ScaleResult TryScale(float value, out Int128 scaled)
    {
        scaled = Int128.Zero;
        if (!float.IsFinite(value))
        {
            return ScaleResult.NotFinite;
        }

        if (Math.Abs(value) >= (float)decimal.MaxValue)
        {
            return ScaleResult.OverLimit;
        }

        return TryScale((decimal)value, out scaled);
    }

    /// <summary>Scales an <see cref="int"/>, through <see cref="TryScale(long, out Int128)"/>.</summary>
    public ScaleResult TryScale(int value, out Int128 scaled) => TryScale((long)value, out scaled);

    /// <summary>Scales a <see cref="long"/>.</summary>
    public ScaleResult TryScale(long value, out Int128 scaled)
    {
        scaled = Int128.Zero;
        Int128 magnitude = value;
        magnitude = Int128.Abs(magnitude);
        if (magnitude > Limit / Scale)
        {
            return ScaleResult.OverLimit;
        }

        scaled = (Int128)value * Scale;
        return ScaleResult.Ok;
    }

    /// <summary>
    /// The inverse of <c>TryScale</c>: a stored value back in original units,
    /// <c>scaled / 10^k</c>, exactly. Trailing zeros are dropped, so <c>0.10</c> comes back as
    /// <c>0.1</c>.
    /// </summary>
    /// <exception cref="OverflowException">
    /// The value does not fit a <see cref="decimal"/>. Values stored through <c>TryScale</c>
    /// always fit, because each came from a <see cref="decimal"/>.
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

        var bits = (UInt128)mantissa;
        return new decimal(
            (int)(uint)bits, (int)(uint)(bits >> 32), (int)(uint)(bits >> 64), negative && mantissa != Int128.Zero, (byte)scale);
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
