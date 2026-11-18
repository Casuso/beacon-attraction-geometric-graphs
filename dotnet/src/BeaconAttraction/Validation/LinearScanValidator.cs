using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Validation;

/// <summary>
/// v1 validator: scans every vertex or every edge. A bounding-box test (integer comparisons
/// only) skips most candidates before the exact collinearity test.
/// </summary>
internal sealed class LinearScanValidator : IGraphValidator
{
    public static readonly LinearScanValidator Instance = new();

    public IReadOnlyList<Violation> CheckAddVertex(GeometricGraph graph, ReadOnlySpan<Int128> position, int newVertex)
    {
        var violations = new List<Violation>();
        var path = graph.ValidationArithmetic(position);
        for (var i = 0; i < graph.VertexCount; i++)
        {
            if (graph.ScaledCoordinates(i).SequenceEqual(position))
            {
                violations.Add(new CoincidentVertices(i, newVertex));
            }
        }

        foreach (var edge in graph.Edges)
        {
            if (Inside(position, graph.ScaledCoordinates(edge.U), graph.ScaledCoordinates(edge.V), path))
            {
                violations.Add(new VertexInsideEdge(newVertex, edge));
            }
        }

        return violations;
    }

    public IReadOnlyList<Violation> CheckAddEdge(GeometricGraph graph, int u, int v)
    {
        var violations = new List<Violation>();
        var path = graph.ValidationArithmetic([]);
        var pu = graph.ScaledCoordinates(u);
        var pv = graph.ScaledCoordinates(v);
        for (var w = 0; w < graph.VertexCount; w++)
        {
            if (w != u && w != v && Inside(graph.ScaledCoordinates(w), pu, pv, path))
            {
                violations.Add(new VertexInsideEdge(w, new Edge(u, v)));
            }
        }

        return violations;
    }

    public IReadOnlyList<Violation> CheckMoveVertex(GeometricGraph graph, int vertex, ReadOnlySpan<Int128> position)
    {
        var violations = new List<Violation>();
        var path = graph.ValidationArithmetic(position);
        for (var i = 0; i < graph.VertexCount; i++)
        {
            if (i != vertex && graph.ScaledCoordinates(i).SequenceEqual(position))
            {
                violations.Add(new CoincidentVertices(Math.Min(i, vertex), Math.Max(i, vertex)));
            }
        }

        // The moved vertex against the edges it is not an endpoint of.
        foreach (var edge in graph.Edges)
        {
            if (edge.U != vertex && edge.V != vertex
                && Inside(position, graph.ScaledCoordinates(edge.U), graph.ScaledCoordinates(edge.V), path))
            {
                violations.Add(new VertexInsideEdge(vertex, edge));
            }
        }

        // Its own edges, in their new place, against the other vertices.
        foreach (var x in graph.Neighbors(vertex))
        {
            var px = graph.ScaledCoordinates(x);
            for (var y = 0; y < graph.VertexCount; y++)
            {
                if (y != vertex && y != x && Inside(graph.ScaledCoordinates(y), position, px, path))
                {
                    violations.Add(new VertexInsideEdge(y, new Edge(vertex, x).Normalized()));
                }
            }
        }

        return violations;
    }

    /// <summary>
    /// Whether <paramref name="w"/> lies strictly inside the segment from <paramref name="u"/>
    /// to <paramref name="v"/>: collinear (every 2×2 minor of <c>r = v − u</c> and
    /// <c>s = w − u</c> is zero) and <c>0 &lt; s·r &lt; r·r</c>.
    /// </summary>
    internal static bool Inside(ReadOnlySpan<Int128> w, ReadOnlySpan<Int128> u, ReadOnlySpan<Int128> v, ArithmeticPath path)
    {
        // Bounding box: integer comparisons only.
        for (var i = 0; i < w.Length; i++)
        {
            var (lo, hi) = u[i] <= v[i] ? (u[i], v[i]) : (v[i], u[i]);
            if (w[i] < lo || w[i] > hi)
            {
                return false;
            }
        }

        // Differences of stored coordinates always fit: |X| ≤ 2^126 − 1.
        var d = w.Length;
        Span<Int128> r = d <= 16 ? stackalloc Int128[d] : new Int128[d];
        Span<Int128> s = d <= 16 ? stackalloc Int128[d] : new Int128[d];
        for (var i = 0; i < d; i++)
        {
            r[i] = v[i] - u[i];
            s[i] = w[i] - u[i];
        }

        return path == ArithmeticPath.Int128 ? StrictlyBetween<Int128>(r, s) : StrictlyBetween(Widen(r), Widen(s));
    }

    private static bool StrictlyBetween<T>(ReadOnlySpan<T> r, ReadOnlySpan<T> s)
        where T : IBinaryInteger<T>
    {
        for (var i = 0; i < r.Length; i++)
        {
            for (var j = i + 1; j < r.Length; j++)
            {
                if (checked(r[i] * s[j]) != checked(r[j] * s[i]))
                {
                    return false;
                }
            }
        }

        var sr = Predicates.Dot(s, r);
        return sr > T.Zero && sr < Predicates.Dot(r, r);
    }

    private static BigInteger[] Widen(ReadOnlySpan<Int128> values)
    {
        var result = new BigInteger[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            result[i] = values[i];
        }

        return result;
    }
}
