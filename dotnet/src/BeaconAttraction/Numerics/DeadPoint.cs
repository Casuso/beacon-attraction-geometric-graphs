using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>Where an object stops inside an edge (MODEL.md §5, P3).</summary>
internal static class DeadPoint
{
    /// <summary>
    /// The dead point on the edge from <paramref name="u"/> to <paramref name="v"/> (scaled
    /// coordinates), from P3's integers <c>n = (b − u)·(v − u)</c> and <c>m = |v − u|²</c>:
    /// <c>f = (m·u + n·(v − u)) / m</c>, as <see cref="decimal"/> coordinates in original units.
    /// </summary>
    public static decimal[] Coordinates(
        ReadOnlySpan<Int128> u, ReadOnlySpan<Int128> v, BigInteger n, BigInteger m, Precision precision)
    {
        if (u.Length != v.Length)
        {
            throw new ArgumentException("u and v must have the same dimension.");
        }

        var result = new decimal[u.Length];
        for (var i = 0; i < result.Length; i++)
        {
            BigInteger ui = u[i];
            BigInteger vi = v[i];
            result[i] = precision.ToDecimal((m * ui) + (n * (vi - ui)), m);
        }

        return result;
    }
}
