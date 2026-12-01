using System.Numerics;
using System.Runtime.InteropServices;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Validation;

/// <summary>
/// The geometric checks of a graph (MODEL.md §2, M2 and "Validation"): coincident positions
/// and vertices inside segments. One per graph, created with it; it checks each operation
/// against the graph's current state, and every decision is an exact integer test.
/// </summary>
/// <remarks>
/// <para>
/// It keeps structures of its own over the positions and the segments, so the graph tells it
/// when a vertex is added or moves, and when a segment is added or removed. A segment is
/// where an edge lies, or one arc or two opposite arcs: the graph adds it with its first
/// link and removes it with its last.
/// </para>
/// <para>
/// A hash set of the vertices by position finds a coincident vertex in expected
/// <c>O(1)</c>, and with the lattice of the positions, the few vertices that can lie inside a
/// segment: those at its lattice points. A vertex is checked against every segment, kept in
/// a list of their own so that the scan visits only the segments; a bounding-box test
/// (integer comparisons only) rejects most before the exact collinearity test.
/// </para>
/// </remarks>
internal sealed class GraphValidator
{
    private readonly MutableGraph _graph;

    // Vertex ids, hashed and compared by position, and the same set searched by a position.
    private readonly HashSet<int> _positions;
    private readonly HashSet<int>.AlternateLookup<ReadOnlySpan<Int128>> _vertexAt;

    private readonly PositionLattice _lattice;

    // Every segment, in no particular order, and the place of each one in that list, so that
    // a segment is removed in O(1): the last segment takes its place.
    private readonly List<Segment> _segments = [];
    private readonly Dictionary<Segment, int> _segmentPlaces = [];

    public GraphValidator(MutableGraph graph)
    {
        _graph = graph;
        _positions = new HashSet<int>(new PositionComparer(graph));
        _vertexAt = _positions.GetAlternateLookup<ReadOnlySpan<Int128>>();
        _lattice = new PositionLattice(graph.Dimension);
    }

    /// <summary>The graph has stored a new vertex, at its position.</summary>
    public void VertexAdded(int vertex)
    {
        _positions.Add(vertex);
        _lattice.Extend(_graph.ScaledCoordinates(vertex));
    }

    /// <summary>A vertex is about to move: the graph still holds its old position.</summary>
    public void VertexMoving(int vertex) => _positions.Remove(vertex);

    /// <summary>A vertex has moved: the graph holds its new position.</summary>
    public void VertexMoved(int vertex)
    {
        _positions.Add(vertex);
        _lattice.Extend(_graph.ScaledCoordinates(vertex));
    }

    /// <summary>
    /// The graph has removed <paramref name="vertex"/>, whose segments were removed before, and
    /// the vertices above it have the id one below their own. The positions and the segments are
    /// kept by id, so both are built again. The lattice stays: it still holds every vertex.
    /// </summary>
    public void VertexRemoved(int vertex)
    {
        _positions.Clear();
        for (var v = 0; v < _graph.VertexCount; v++)
        {
            _positions.Add(v);
        }

        _segmentPlaces.Clear();
        for (var place = 0; place < _segments.Count; place++)
        {
            var segment = _segments[place];
            var shifted = new Segment(Shift(segment.U, vertex), Shift(segment.V, vertex));
            _segments[place] = shifted;
            _segmentPlaces.Add(shifted, place);
        }
    }

    /// <summary>The graph has stored the first link on a new segment.</summary>
    public void SegmentAdded(Segment segment)
    {
        _segmentPlaces.Add(segment, _segments.Count);
        _segments.Add(segment);
    }

    /// <summary>The graph has removed the last link on a segment.</summary>
    public void SegmentRemoved(Segment segment)
    {
        var place = _segmentPlaces[segment];
        var last = _segments[^1];
        _segments[place] = last;
        _segmentPlaces[last] = place;
        _segments.RemoveAt(_segments.Count - 1);
        _segmentPlaces.Remove(segment);
    }

    /// <summary>The id of <paramref name="v"/> once <paramref name="removed"/> is gone.</summary>
    private static int Shift(int v, int removed) => v > removed ? v - 1 : v;

    /// <summary>Violations of adding a vertex at <paramref name="position"/>, with id <paramref name="newVertex"/>.</summary>
    public IReadOnlyList<Violation> CheckAddVertex(ReadOnlySpan<Int128> position, int newVertex)
    {
        var violations = new List<Violation>();
        var path = _graph.ValidationArithmetic(position);
        if (_vertexAt.TryGetValue(position, out var other))
        {
            violations.Add(new CoincidentVertices(other, newVertex));
        }

        foreach (var segment in CollectionsMarshal.AsSpan(_segments))
        {
            if (Inside(position, _graph.ScaledCoordinates(segment.U), _graph.ScaledCoordinates(segment.V), path))
            {
                violations.Add(new VertexInsideSegment(newVertex, segment));
            }
        }

        return violations;
    }

    /// <summary>Violations of adding the segment <c>u–v</c> (self-loops and existing links are handled by the graph).</summary>
    public IReadOnlyList<Violation> CheckAddSegment(int u, int v)
    {
        var violations = new List<Violation>();
        var path = _graph.ValidationArithmetic([]);
        var pu = _graph.ScaledCoordinates(u);
        var pv = _graph.ScaledCoordinates(v);
        foreach (var w in Candidates(pu, pv))
        {
            if (w != u && w != v && Inside(_graph.ScaledCoordinates(w), pu, pv, path))
            {
                violations.Add(new VertexInsideSegment(w, new Segment(u, v)));
            }
        }

        return violations;
    }

    /// <summary>Violations of moving <paramref name="vertex"/> to <paramref name="position"/>.</summary>
    public IReadOnlyList<Violation> CheckMoveVertex(int vertex, ReadOnlySpan<Int128> position)
    {
        var violations = new List<Violation>();
        var path = _graph.ValidationArithmetic(position);
        if (_vertexAt.TryGetValue(position, out var other) && other != vertex)
        {
            violations.Add(new CoincidentVertices(Math.Min(other, vertex), Math.Max(other, vertex)));
        }

        // The moved vertex against the segments it is not an endpoint of.
        foreach (var segment in CollectionsMarshal.AsSpan(_segments))
        {
            if (segment.U != vertex && segment.V != vertex
                && Inside(position, _graph.ScaledCoordinates(segment.U), _graph.ScaledCoordinates(segment.V), path))
            {
                violations.Add(new VertexInsideSegment(vertex, segment));
            }
        }

        // Its own segments, in their new place, against the other vertices. The candidates may
        // include the vertex itself, still at its old position.
        foreach (var u in _graph.SegmentNeighbors(vertex))
        {
            var pu = _graph.ScaledCoordinates(u);
            foreach (var w in Candidates(position, pu))
            {
                if (w != vertex && w != u && Inside(_graph.ScaledCoordinates(w), position, pu, path))
                {
                    violations.Add(new VertexInsideSegment(w, new Segment(vertex, u)));
                }
            }
        }

        return violations;
    }

    /// <summary>
    /// The vertices that can lie strictly inside the segment from <paramref name="p"/> to the
    /// vertex position <paramref name="q"/>, in ascending order: those at the segment's
    /// lattice points, or every vertex when the segment has at least as many lattice points
    /// as the graph has vertices (MODEL.md §2, "Validation").
    /// </summary>
    private IEnumerable<int> Candidates(ReadOnlySpan<Int128> p, ReadOnlySpan<Int128> q)
    {
        var d = p.Length;
        Span<Int128> step = d <= 16 ? stackalloc Int128[d] : new Int128[d];
        var points = _lattice.PointsInside(p, q, step);
        if (points >= _graph.VertexCount)
        {
            return Enumerable.Range(0, _graph.VertexCount);
        }

        var count = (int)points;
        var candidates = new List<int>();
        Span<Int128> point = d <= 16 ? stackalloc Int128[d] : new Int128[d];
        p.CopyTo(point);
        for (var t = 1; t <= count; t++)
        {
            for (var i = 0; i < d; i++)
            {
                point[i] += step[i];
            }

            if (_vertexAt.TryGetValue(point, out var w))
            {
                candidates.Add(w);
            }
        }

        candidates.Sort();
        return candidates;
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
