using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>
/// Arithmetic on vectors, written once for any integer type: numbers and vectors with no
/// geometric meaning of their own. The decisions of the spec are in <see cref="Predicates"/>.
/// Every operation is checked, so an overflow throws instead of wrapping.
/// </summary>
internal static class VectorMath
{
    /// <summary>The dot product of two vectors.</summary>
    public static T Dot<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right)
        where T : IBinaryInteger<T>
    {
        var sum = T.Zero;
        for (var i = 0; i < left.Length; i++)
        {
            sum = checked(sum + checked(left[i] * right[i]));
        }

        return sum;
    }

    /// <summary>The 2D cross product <c>left × right</c>: positive when <c>right</c> is counterclockwise from <c>left</c>.</summary>
    public static T Cross<T>(T leftX, T leftY, T rightX, T rightY)
        where T : IBinaryInteger<T> =>
        checked(checked(leftX * rightY) - checked(leftY * rightX));

    /// <summary>
    /// Writes the direction from <paramref name="start"/> to <paramref name="end"/>,
    /// <c>end − start</c> (MODEL.md, Notation: <c>uv = v − u</c>), into <paramref name="into"/>.
    /// </summary>
    public static void Direction<T>(ReadOnlySpan<Int128> start, ReadOnlySpan<Int128> end, Span<T> into)
        where T : IBinaryInteger<T>
    {
        for (var i = 0; i < start.Length; i++)
        {
            // Stored coordinates are at most 2^126 − 1 in absolute value, so Int128 holds the
            // difference (MODEL.md §8.2); it is converted once.
            into[i] = T.CreateTruncating(checked(end[i] - start[i]));
        }
    }
}
