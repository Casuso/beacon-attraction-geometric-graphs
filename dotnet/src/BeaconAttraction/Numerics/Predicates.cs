using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>
/// The exact predicates P1–P3 (MODEL.md §5) and the 2D angular order (MODEL.md §7), written
/// once for any integer type. The <see cref="Int128"/> instantiation is only used when
/// <see cref="ArithmeticBounds"/> says it is safe; every operation is checked anyway, so an
/// overflow throws instead of wrapping. The arithmetic is in <see cref="VectorMath"/>.
/// </summary>
/// <remarks>
/// Directions are named by their two points, start first (MODEL.md, Notation): an object at
/// <c>p</c> moves along <c>pq</c> (or <c>pr</c>), and <c>pb</c> points to the beacon.
/// </remarks>
internal static class Predicates
{
    /// <summary>P1: moving along <paramref name="pq"/> decreases the distance to the beacon: <c>pq·pb &gt; 0</c>.</summary>
    public static bool P1<T>(ReadOnlySpan<T> pq, ReadOnlySpan<T> pb)
        where T : IBinaryInteger<T> =>
        P1(VectorMath.Dot(pq, pb));

    /// <summary>
    /// P1 from the direction's number <c>pq·pb</c>. Same answer as
    /// <see cref="P1{T}(ReadOnlySpan{T}, ReadOnlySpan{T})"/>.
    /// </summary>
    public static bool P1<T>(T dot)
        where T : IBinaryInteger<T> =>
        dot > T.Zero;

    /// <summary>
    /// P2, cosine form (any dimension). Like <see cref="IComparable{T}.CompareTo"/>: positive if
    /// <paramref name="pq"/> is strictly steeper toward the beacon, negative if
    /// <paramref name="pr"/> is, zero on a tie. Both directions must pass P1.
    /// </summary>
    public static int P2Cosine<T>(ReadOnlySpan<T> pq, ReadOnlySpan<T> pr, ReadOnlySpan<T> pb)
        where T : IBinaryInteger<T> =>
        P2Cosine(VectorMath.Dot(pq, pb), VectorMath.Dot(pq, pq), VectorMath.Dot(pr, pb), VectorMath.Dot(pr, pr));

    /// <summary>
    /// P2, cosine form, from each direction's two numbers: <c>pq·pb &gt; 0</c> and <c>|pq|²</c>,
    /// then the same for <c>pr</c>. Same sign as
    /// <see cref="P2Cosine{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, ReadOnlySpan{T})"/>.
    /// </summary>
    public static int P2Cosine<T>(T dotQ, T squaredLengthQ, T dotR, T squaredLengthR)
        where T : IBinaryInteger<T>
    {
        RequireP1(dotQ, dotR);

        // pq steeper ⇔ (pq·pb)²·|pr|² > (pr·pb)²·|pq|²
        var left = checked(checked(dotQ * dotQ) * squaredLengthR);
        var right = checked(checked(dotR * dotR) * squaredLengthQ);
        return left.CompareTo(right);
    }

    /// <summary>
    /// P2, tangent form (2D only), with the same sign as the cosine form. Both directions must
    /// pass P1.
    /// </summary>
    public static int P2Tangent<T>(T pqX, T pqY, T prX, T prY, T pbX, T pbY)
        where T : IBinaryInteger<T>
    {
        var dotQ = checked(checked(pqX * pbX) + checked(pqY * pbY));
        var dotR = checked(checked(prX * pbX) + checked(prY * pbY));
        var crossQ = T.Abs(VectorMath.Cross(pqX, pqY, pbX, pbY));
        var crossR = T.Abs(VectorMath.Cross(prX, prY, pbX, pbY));
        return P2Tangent(dotQ, crossQ, dotR, crossR);
    }

    /// <summary>
    /// P2, tangent form, from each direction's two numbers: <c>pq·pb &gt; 0</c> and
    /// <c>|pq × pb|</c>, then the same for <c>pr</c>. Same sign as
    /// <see cref="P2Tangent{T}(T, T, T, T, T, T)"/>.
    /// </summary>
    public static int P2Tangent<T>(T dotQ, T crossQ, T dotR, T crossR)
        where T : IBinaryInteger<T>
    {
        RequireP1(dotQ, dotR);

        // pq steeper ⇔ |pq × pb|·(pr·pb) < |pr × pb|·(pq·pb), so the comparison is reversed.
        var left = checked(crossQ * dotR);
        var right = checked(crossR * dotQ);
        return right.CompareTo(left);
    }

    /// <summary>
    /// P3 from its two integers, for the edge from <c>u</c> to <c>v</c>: <c>n = ub·uv</c> and
    /// <c>m = |uv|² &gt; 0</c>.
    /// </summary>
    public static P3Region P3<T>(T n, T m)
        where T : IBinaryInteger<T>
    {
        if (m <= T.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(m), "m = |uv|² must be positive.");
        }

        if (n <= T.Zero)
        {
            return P3Region.ReachU;
        }

        return n >= m ? P3Region.ReachV : P3Region.Interior;
    }

    /// <summary>
    /// The angular order of two nonzero 2D directions, counterclockwise from the positive x axis
    /// (MODEL.md §7). Like <see cref="IComparable{T}.CompareTo"/>: negative if <c>pq</c> comes
    /// first, positive if <c>pr</c> does, zero if they point the same way.
    /// </summary>
    public static int AngularOrder<T>(T pqX, T pqY, T prX, T prY)
        where T : IBinaryInteger<T>
    {
        var pqUpper = InUpperHalf(pqX, pqY);
        if (pqUpper != InUpperHalf(prX, prY))
        {
            return pqUpper ? -1 : 1;   // the upper half comes first
        }

        // Same half: pq comes first when pr is counterclockwise from it, pq × pr > 0.
        return -T.Sign(VectorMath.Cross(pqX, pqY, prX, prY));
    }

    /// <summary>Angles in [0°, 180°): <c>y &gt; 0</c>, or <c>y = 0</c> and <c>x &gt; 0</c>.</summary>
    private static bool InUpperHalf<T>(T x, T y)
        where T : IBinaryInteger<T> =>
        y > T.Zero || (y == T.Zero && x > T.Zero);

    private static void RequireP1<T>(T dotQ, T dotR)
        where T : IBinaryInteger<T>
    {
        if (!P1(dotQ) || !P1(dotR))
        {
            throw new ArgumentException("P2 is defined only for directions that pass P1 (pq·pb > 0).");
        }
    }
}
