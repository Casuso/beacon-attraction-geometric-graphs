using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>Where the interior points of an edge from <c>u</c> to <c>v</c> go (P3).</summary>
internal enum P3Region
{
    /// <summary><c>n ≤ 0</c>: they reach <c>u</c>.</summary>
    ReachU,

    /// <summary><c>0 &lt; n &lt; m</c>: they stop at the dead point inside the edge.</summary>
    Interior,

    /// <summary><c>n ≥ m</c>: they reach <c>v</c>.</summary>
    ReachV,
}

/// <summary>
/// The exact predicates P1–P3 (MODEL.md §5), written once for any integer type. The
/// <see cref="Int128"/> instantiation is only used when <see cref="ArithmeticBounds"/> says
/// it is safe; every operation is checked anyway, so an overflow throws instead of wrapping.
/// </summary>
internal static class Predicates
{
    /// <summary>The dot product <c>a·b</c>.</summary>
    public static T Dot<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b)
        where T : IBinaryInteger<T>
    {
        var sum = T.Zero;
        for (var i = 0; i < a.Length; i++)
        {
            sum = checked(sum + checked(a[i] * b[i]));
        }

        return sum;
    }

    /// <summary>P1: moving along <paramref name="r"/> decreases the distance to the beacon: <c>r·g &gt; 0</c>.</summary>
    public static bool P1<T>(ReadOnlySpan<T> r, ReadOnlySpan<T> g)
        where T : IBinaryInteger<T> =>
        Dot(r, g) > T.Zero;

    /// <summary>
    /// P2, cosine form (any dimension): <c>+1</c> if <paramref name="r1"/> is strictly steeper
    /// toward <paramref name="g"/>, <c>−1</c> if <paramref name="r2"/> is, <c>0</c> on a tie.
    /// Both directions must pass P1.
    /// </summary>
    public static int P2Cosine<T>(ReadOnlySpan<T> r1, ReadOnlySpan<T> r2, ReadOnlySpan<T> g)
        where T : IBinaryInteger<T>
    {
        var d1 = Dot(r1, g);
        var d2 = Dot(r2, g);
        RequireP1(d1, d2);

        // r1 steeper ⇔ (r1·g)²·|r2|² > (r2·g)²·|r1|²
        var left = checked(checked(d1 * d1) * Dot(r2, r2));
        var right = checked(checked(d2 * d2) * Dot(r1, r1));
        return left.CompareTo(right) switch
        {
            > 0 => 1,
            < 0 => -1,
            _ => 0,
        };
    }

    /// <summary>
    /// P2, tangent form (2D only), same result as <see cref="P2Cosine{T}"/>. Both directions
    /// must pass P1.
    /// </summary>
    public static int P2Tangent<T>(T r1x, T r1y, T r2x, T r2y, T gx, T gy)
        where T : IBinaryInteger<T>
    {
        var d1 = checked(checked(r1x * gx) + checked(r1y * gy));
        var d2 = checked(checked(r2x * gx) + checked(r2y * gy));
        RequireP1(d1, d2);

        var c1 = T.Abs(checked(checked(r1x * gy) - checked(r1y * gx)));
        var c2 = T.Abs(checked(checked(r2x * gy) - checked(r2y * gx)));

        // r1 steeper ⇔ |r1 × g|·(r2·g) < |r2 × g|·(r1·g)
        var left = checked(c1 * d2);
        var right = checked(c2 * d1);
        return left.CompareTo(right) switch
        {
            < 0 => 1,
            > 0 => -1,
            _ => 0,
        };
    }

    /// <summary>
    /// P3 from its two integers: <c>n = (b − u)·(v − u)</c> and <c>m = |v − u|² &gt; 0</c>.
    /// </summary>
    public static P3Region P3<T>(T n, T m)
        where T : IBinaryInteger<T>
    {
        if (m <= T.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(m), "m = |v − u|² must be positive.");
        }

        if (n <= T.Zero)
        {
            return P3Region.ReachU;
        }

        return n >= m ? P3Region.ReachV : P3Region.Interior;
    }

    private static void RequireP1<T>(T d1, T d2)
        where T : IBinaryInteger<T>
    {
        if (d1 <= T.Zero || d2 <= T.Zero)
        {
            throw new ArgumentException("P2 is defined only for directions that pass P1 (r·g > 0).");
        }
    }
}
