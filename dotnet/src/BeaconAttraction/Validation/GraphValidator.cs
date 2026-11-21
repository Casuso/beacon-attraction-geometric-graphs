using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Validation;

/// <summary>
/// The validator of a graph (MODEL.md §2, "Validation"). A hash set of the vertices by
/// position finds a coincident vertex in expected <c>O(1)</c>. The other checks scan every
/// vertex or every edge, where a bounding-box test (integer comparisons only) skips most
/// candidates before the exact collinearity test.
/// </summary>
internal sealed class GraphValidator : IGraphValidator
{
    private readonly GeometricGraph _graph;

    // Vertex ids, hashed and compared by position, and the same set searched by a position.
    private readonly HashSet<int> _positions;
    private readonly HashSet<int>.AlternateLookup<ReadOnlySpan<Int128>> _vertexAt;

    public GraphValidator(GeometricGraph graph)
    {
        _graph = graph;
        _positions = new HashSet<int>(new PositionComparer(graph));
        _vertexAt = _positions.GetAlternateLookup<ReadOnlySpan<Int128>>();
    }

    public void VertexAdded(int vertex) => _positions.Add(vertex);

    public void VertexMoving(int vertex) => _positions.Remove(vertex);

    public void VertexMoved(int vertex) => _positions.Add(vertex);

    public IReadOnlyList<Violation> CheckAddVertex(ReadOnlySpan<Int128> position, int newVertex)
    {
        var violations = new List<Violation>();
        var path = _graph.ValidationArithmetic(position);
        if (_vertexAt.TryGetValue(position, out var other))
        {
            violations.Add(new CoincidentVertices(other, newVertex));
        }

        foreach (var edge in _graph.Edges)
        {
            if (Inside(position, _graph.ScaledCoordinates(edge.U), _graph.ScaledCoordinates(edge.V), path))
            {
                violations.Add(new VertexInsideEdge(newVertex, edge));
            }
        }

        return violations;
    }

    public IReadOnlyList<Violation> CheckAddEdge(int u, int v)
    {
        var violations = new List<Violation>();
        var path = _graph.ValidationArithmetic([]);
        var pu = _graph.ScaledCoordinates(u);
        var pv = _graph.ScaledCoordinates(v);
        for (var w = 0; w < _graph.VertexCount; w++)
        {
            if (w != u && w != v && Inside(_graph.ScaledCoordinates(w), pu, pv, path))
            {
                violations.Add(new VertexInsideEdge(w, new Edge(u, v)));
            }
        }

        return violations;
    }

    public IReadOnlyList<Violation> CheckMoveVertex(int vertex, ReadOnlySpan<Int128> position)
    {
        var violations = new List<Violation>();
        var path = _graph.ValidationArithmetic(position);
        if (_vertexAt.TryGetValue(position, out var other) && other != vertex)
        {
            violations.Add(new CoincidentVertices(Math.Min(other, vertex), Math.Max(other, vertex)));
        }

        // The moved vertex against the edges it is not an endpoint of.
        foreach (var edge in _graph.Edges)
        {
            if (edge.U != vertex && edge.V != vertex
                && Inside(position, _graph.ScaledCoordinates(edge.U), _graph.ScaledCoordinates(edge.V), path))
            {
                violations.Add(new VertexInsideEdge(vertex, edge));
            }
        }

        // Its own edges, in their new place, against the other vertices.
        foreach (var u in _graph.Neighbors(vertex))
        {
            var pu = _graph.ScaledCoordinates(u);
            for (var w = 0; w < _graph.VertexCount; w++)
            {
                if (w != vertex && w != u && Inside(_graph.ScaledCoordinates(w), position, pu, path))
                {
                    violations.Add(new VertexInsideEdge(w, new Edge(vertex, u).Normalized()));
                }
            }
        }

        return violations;
    }

    /// <summary>
    /// Whether <paramref name="w"/> lies strictly inside the segment from <paramref name="u"/>
    /// to <paramref name="v"/> (MODEL.md M2): collinear (every 2×2 minor of <c>uv</c> and
    /// <c>uw</c> is zero) and <c>0 &lt; uw·uv &lt; uv·uv</c>.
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

        var d = w.Length;
        Span<Int128> uv = d <= 16 ? stackalloc Int128[d] : new Int128[d];
        Span<Int128> uw = d <= 16 ? stackalloc Int128[d] : new Int128[d];
        VectorMath.Direction(u, v, uv);
        VectorMath.Direction(u, w, uw);

        return path == ArithmeticPath.Int128 ? StrictlyBetween<Int128>(uv, uw) : StrictlyBetween(Widen(uv), Widen(uw));
    }

    private static bool StrictlyBetween<T>(ReadOnlySpan<T> uv, ReadOnlySpan<T> uw)
        where T : IBinaryInteger<T>
    {
        for (var i = 0; i < uv.Length; i++)
        {
            for (var j = i + 1; j < uv.Length; j++)
            {
                if (checked(uv[i] * uw[j]) != checked(uv[j] * uw[i]))
                {
                    return false;
                }
            }
        }

        var dot = VectorMath.Dot(uw, uv);
        return dot > T.Zero && dot < VectorMath.Dot(uv, uv);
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
