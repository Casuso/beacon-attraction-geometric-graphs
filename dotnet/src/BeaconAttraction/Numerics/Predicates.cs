using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>
/// The exact predicates P1–P3 (MODEL.md §5), and the decisions of the neighbor indexes
/// (MODEL.md §7): the 2D angular order, and the cone k-d tree's faces, face coordinates and
/// half-space test. Written once for any integer type. The <see cref="Int128"/> instantiation is only used when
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

    /// <summary>
    /// The face of the cube that the nonzero direction <paramref name="pq"/> points through
    /// (MODEL.md §7, cone k-d tree): the axis of its largest component in absolute value (the
    /// lowest such axis on ties), and that component's sign.
    /// </summary>
    public static CubeFace Face<T>(ReadOnlySpan<T> pq)
        where T : IBinaryInteger<T>
    {
        var axis = 0;
        for (var i = 1; i < pq.Length; i++)
        {
            if (T.Abs(pq[i]) > T.Abs(pq[axis]))
            {
                axis = i;
            }
        }

        return new CubeFace(axis, pq[axis] > T.Zero ? 1 : -1);
    }

    /// <summary>
    /// The order of two directions of the same face by their face coordinate on
    /// <paramref name="axis"/> (MODEL.md §7, cone k-d tree): <c>pqⱼ / (s·pqᵢ)</c> against
    /// <c>prⱼ / (s·prᵢ)</c>. Like <see cref="IComparable{T}.CompareTo"/>: negative if
    /// <paramref name="pq"/>'s is smaller, positive if <paramref name="pr"/>'s is, zero if they
    /// are equal.
    /// </summary>
    public static int FaceCoordinateOrder<T>(ReadOnlySpan<T> pq, ReadOnlySpan<T> pr, CubeFace face, int axis)
        where T : IBinaryInteger<T>
    {
        // Both denominators are positive (s·pqᵢ = |pqᵢ| on the face), so cross-multiplying keeps
        // the order: pqⱼ·|prᵢ| against prⱼ·|pqᵢ|.
        var left = checked(pq[axis] * T.Abs(pr[face.Axis]));
        var right = checked(pr[axis] * T.Abs(pq[face.Axis]));
        return left.CompareTo(right);
    }

    /// <summary>
    /// The half-space test (MODEL.md §7, cone k-d tree): whether every direction <c>pr</c> with
    /// <c>normal·pr ≥ 0</c> is strictly less steep than <paramref name="pq"/>, which must pass P1.
    /// </summary>
    public static bool HalfSpaceLessSteep<T>(ReadOnlySpan<T> normal, ReadOnlySpan<T> pq, ReadOnlySpan<T> pb)
        where T : IBinaryInteger<T> =>
        HalfSpaceLessSteep(
            VectorMath.Dot(normal, pb), VectorMath.Dot(normal, normal), VectorMath.Dot(pq, pb), VectorMath.Dot(pq, pq), VectorMath.Dot(pb, pb));

    /// <summary>
    /// The half-space test from its numbers: <c>h·pb</c> and <c>|h|²</c> for the half-space's
    /// normal <c>h</c>, then <c>pq·pb &gt; 0</c> and <c>|pq|²</c>, then <c>|pb|²</c>. Same answer
    /// as <see cref="HalfSpaceLessSteep{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, ReadOnlySpan{T})"/>.
    /// </summary>
    public static bool HalfSpaceLessSteep<T>(T normalDot, T normalSquaredLength, T dot, T squaredLength, T beaconSquaredLength)
        where T : IBinaryInteger<T>
    {
        if (!P1(dot))
        {
            throw new ArgumentException("The half-space test compares with a direction that passes P1 (pq·pb > 0).", nameof(dot));
        }

        var sineTerm = checked(checked(squaredLength * beaconSquaredLength) - checked(dot * dot));
        return HalfSpaceLessSteep(normalDot, normalSquaredLength, squaredLength, sineTerm);
    }

    /// <summary>
    /// The half-space test with <c>pq</c>'s part computed once:
    /// <paramref name="sineTerm"/> is <c>|pq|²·|pb|² − (pq·pb)²</c>, for a <c>pq</c> that passes P1.
    /// A search keeps it while its steepest neighbor so far stays the same, since it depends
    /// only on that neighbor and the beacon. Same answer as the other forms.
    /// </summary>
    public static bool HalfSpaceLessSteep<T>(T normalDot, T normalSquaredLength, T squaredLength, T sineTerm)
        where T : IBinaryInteger<T>
    {
        if (normalDot >= T.Zero)
        {
            return false;   // pb is in the half-space, or on its plane
        }

        // sin² of the angle from pb to the half-space against sin² of the angle from pb to pq,
        // both multiplied by |h|²·|pq|²·|pb|²: (h·pb)²·|pq|² > |h|²·(|pq|²·|pb|² − (pq·pb)²).
        var left = checked(checked(normalDot * normalDot) * squaredLength);
        var right = checked(normalSquaredLength * sineTerm);
        return left > right;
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
