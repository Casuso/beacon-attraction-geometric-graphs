using BeaconAttraction.Numerics;

namespace BeaconAttraction.Validation;

/// <summary>
/// The lattice, axis by axis, that holds every position a graph's vertices have had
/// (MODEL.md §2, "A coarser lattice"). On axis <c>i</c>, each such coordinate is the first
/// vertex's plus a multiple of <c>gᵢ</c>, the gcd of their differences. A vertex strictly
/// inside a segment sits on one of the segment's lattice points, so only those need to be
/// looked up.
/// </summary>
internal sealed class PositionLattice(int dimension)
{
    private readonly Int128[] _origin = new Int128[dimension];

    // gᵢ per axis; 0 where every position so far has the origin's coordinate.
    private readonly Int128[] _spacing = new Int128[dimension];
    private bool _empty = true;

    /// <summary>Makes the lattice hold <paramref name="position"/> too. It only gets finer.</summary>
    public void Extend(ReadOnlySpan<Int128> position)
    {
        if (_empty)
        {
            position.CopyTo(_origin);
            _empty = false;
            return;
        }

        for (var i = 0; i < position.Length; i++)
        {
            _spacing[i] = Gcd(_spacing[i], checked(position[i] - _origin[i]));
        }
    }

    /// <summary>
    /// The number of lattice points strictly inside the segment from <paramref name="p"/> to
    /// <paramref name="q"/>: they are <c>p + t·step</c> for <c>t = 1, 2, …</c>, with the step
    /// written into <paramref name="step"/>. One end must be on the lattice; the other may
    /// be off it (a moving vertex's new position), and then the points are those of a finer
    /// lattice through both ends, which still holds every vertex.
    /// </summary>
    public Int128 PointsInside(ReadOnlySpan<Int128> p, ReadOnlySpan<Int128> q, Span<Int128> step)
    {
        // On each axis, pq in units of h = gcd(g, |pq|), the spacing of the finer lattice. The
        // segment crosses m lattice cells, where m is the gcd of those units.
        VectorMath.Direction(p, q, step);
        Int128 m = 0;
        for (var i = 0; i < step.Length; i++)
        {
            var h = Gcd(_spacing[i], step[i]);
            if (h != 0)
            {
                m = Gcd(m, step[i] / h);
            }
        }

        if (m == 0)
        {
            return 0;   // p = q
        }

        for (var i = 0; i < step.Length; i++)
        {
            step[i] /= m;
        }

        return m - 1;
    }

    /// <summary>The greatest common divisor of |a| and |b|, with gcd(a, 0) = |a|.</summary>
    private static Int128 Gcd(Int128 a, Int128 b)
    {
        a = Int128.Abs(a);
        b = Int128.Abs(b);
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }
}
