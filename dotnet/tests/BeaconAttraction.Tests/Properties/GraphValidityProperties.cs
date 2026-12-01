using System.Numerics;
using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Random sequences of operations on small grids, where collinear triples and coincidences
/// are frequent. A brute-force check of MODEL.md §2 M2, written independently with
/// BigInteger and the |r|²|s|² = (r·s)² form, decides which violations each operation must
/// report: those of the graph it would make (the graph before it is valid). None means the
/// operation is accepted. Removing a vertex is never rejected; the operations after it are
/// checked against the graph it leaves, renumbered, which tests that the validator follows.
/// </summary>
public class GraphValidityProperties
{
    private const long Iterations = 2_000;

    private abstract record Op;

    private sealed record AddVertexOp(long X, long Y, long Z) : Op;

    private sealed record AddEdgeOp(int U, int V) : Op;

    private sealed record MoveOp(int Vertex, long X, long Y, long Z) : Op;

    private sealed record RemoveOp(int U, int V) : Op;

    private sealed record AddArcsOp(int U, int V, bool BothWays) : Op;

    private sealed record RemoveVertexOp(int Vertex) : Op;

    // Scaled coordinates: mostly on a grid of the given spacing, sometimes anywhere between,
    // which makes the graph's lattice finer (MODEL.md §2, "A coarser lattice").
    private static Gen<long> CoordinateGen(long spacing) => Gen.Frequency(
        (6, Gen.Long[-3, 3].Select(n => n * spacing)),
        (1, Gen.Long[-3 * spacing, 3 * spacing]));

    private static Gen<Op> OpGen(long spacing)
    {
        var c = CoordinateGen(spacing);
        return Gen.Frequency(
            (4, Gen.Select(c, c, c).Select(t => (Op)new AddVertexOp(t.Item1, t.Item2, t.Item3))),
            (5, Gen.Select(Gen.Int[0, 9], Gen.Int[0, 9]).Select(t => (Op)new AddEdgeOp(t.Item1, t.Item2))),
            (2, Gen.Select(Gen.Int[0, 9], c, c, c).Select(t => (Op)new MoveOp(t.Item1, t.Item2, t.Item3, t.Item4))),
            (1, Gen.Select(Gen.Int[0, 9], Gen.Int[0, 9]).Select(t => (Op)new RemoveOp(t.Item1, t.Item2))),
            (1, Gen.Int[0, 9].Select(v => (Op)new RemoveVertexOp(v))));
    }

    // For arcs: an arc, often with its opposite arc too, among the first four vertices, and
    // frequent removals, so that segments with two arcs, and with one of them removed, are common.
    private static Gen<Op> ArcOpGen(long spacing)
    {
        var c = CoordinateGen(spacing);
        return Gen.Frequency(
            (4, Gen.Select(c, c, c).Select(t => (Op)new AddVertexOp(t.Item1, t.Item2, t.Item3))),
            (5, Gen.Select(Gen.Int[0, 3], Gen.Int[0, 3], Gen.Bool).Select(t => (Op)new AddArcsOp(t.Item1, t.Item2, t.Item3))),
            (2, Gen.Select(Gen.Int[0, 9], c, c, c).Select(t => (Op)new MoveOp(t.Item1, t.Item2, t.Item3, t.Item4))),
            (4, Gen.Select(Gen.Int[0, 3], Gen.Int[0, 3]).Select(t => (Op)new RemoveOp(t.Item1, t.Item2))),
            (1, Gen.Int[0, 9].Select(v => (Op)new RemoveVertexOp(v))));
    }

    /// <param name="dimension">2 or 3.</param>
    /// <param name="decimals">The graph's decimals; coordinates are given scaled.</param>
    /// <param name="spacing">The grid the coordinates are mostly on. 10⁶ with six decimals is round data.</param>
    [Theory]
    [InlineData(2, 0, 1)]
    [InlineData(3, 0, 1)]
    [InlineData(2, 0, 6)]
    [InlineData(3, 0, 6)]
    [InlineData(2, 6, 1_000_000)]
    [InlineData(3, 6, 1_000_000)]
    public void EveryOperation_ReportsExactlyTheViolationsOfTheGraphItWouldMake(int dimension, int decimals, long spacing)
    {
        OpGen(spacing).Array[1, 30].Sample(ops =>
        {
            var g = new GeometricGraph(dimension, decimals);
            var pts = new List<long[]>();
            var edges = new HashSet<(int, int)>();
            foreach (var op in ops)
            {
                switch (op)
                {
                    case AddVertexOp a:
                        {
                            var p = Point(a.X, a.Y, a.Z, dimension);
                            var expected = Violations([.. pts, p], edges);
                            if (!Reports(() => g.AddVertex(AsDecimal(p, decimals)), expected))
                            {
                                return false;
                            }

                            if (expected.Count == 0)
                            {
                                pts.Add(p);
                            }

                            break;
                        }

                    case AddEdgeOp e when e.U < pts.Count && e.V < pts.Count:
                        {
                            var key = (Math.Min(e.U, e.V), Math.Max(e.U, e.V));
                            var exists = edges.Contains(key);
                            HashSet<string> expected = [];
                            if (e.U == e.V)
                            {
                                expected = [$"self-loop {e.U}"];
                            }
                            else if (!exists)
                            {
                                expected = Violations(pts, [.. edges, key]);
                            }

                            var added = false;
                            if (!Reports(() => added = g.AddEdge(e.U, e.V), expected))
                            {
                                return false;
                            }

                            if (added != (expected.Count == 0 && !exists))
                            {
                                return false;
                            }

                            if (added)
                            {
                                edges.Add(key);
                            }

                            break;
                        }

                    case MoveOp m when m.Vertex < pts.Count:
                        {
                            var p = Point(m.X, m.Y, m.Z, dimension);
                            var moved = pts.ToList();
                            moved[m.Vertex] = p;
                            var expected = Violations(moved, edges);
                            if (!Reports(() => g.MoveVertex(m.Vertex, AsDecimal(p, decimals)), expected))
                            {
                                return false;
                            }

                            if (expected.Count == 0)
                            {
                                pts = moved;
                            }

                            break;
                        }

                    case RemoveOp r when r.U < pts.Count && r.V < pts.Count:
                        {
                            var key = (Math.Min(r.U, r.V), Math.Max(r.U, r.V));
                            if (g.RemoveEdge(r.U, r.V) != edges.Remove(key))
                            {
                                return false;
                            }

                            break;
                        }

                    case RemoveVertexOp r when r.Vertex < pts.Count:
                        {
                            g.RemoveVertex(r.Vertex);
                            pts.RemoveAt(r.Vertex);
                            edges = Without(edges, r.Vertex);
                            break;
                        }
                }
            }

            return g.VertexCount == pts.Count && g.EdgeCount == edges.Count
                && g.Edges.Select(e => (e.U, e.V)).ToHashSet().SetEquals(edges)
                && HasPositions(g, pts, decimals);
        }, iter: Iterations);
    }

    /// <summary>
    /// The same operations on a directed graph, with arcs in the place of edges. Validity is that
    /// of the segments the arcs lie on: an arc whose opposite arc exists adds no segment, so it
    /// cannot be rejected, and a segment stays until its last arc is removed.
    /// </summary>
    [Theory]
    [InlineData(2, 0, 1)]
    [InlineData(3, 0, 1)]
    [InlineData(2, 6, 1_000_000)]
    public void EveryArcOperation_ReportsExactlyTheViolationsOfTheGraphItWouldMake(int dimension, int decimals, long spacing)
    {
        ArcOpGen(spacing).Array[1, 30].Sample(ops =>
        {
            var g = new DirectedGeometricGraph(dimension, decimals);
            var pts = new List<long[]>();
            var arcs = new HashSet<(int, int)>();
            foreach (var op in ops)
            {
                switch (op)
                {
                    case AddVertexOp a:
                        {
                            var p = Point(a.X, a.Y, a.Z, dimension);
                            var expected = Violations([.. pts, p], Segments(arcs));
                            if (!Reports(() => g.AddVertex(AsDecimal(p, decimals)), expected))
                            {
                                return false;
                            }

                            if (expected.Count == 0)
                            {
                                pts.Add(p);
                            }

                            break;
                        }

                    case AddArcsOp e when e.U < pts.Count && e.V < pts.Count:
                        {
                            if (!AddsArc(g, pts, arcs, e.U, e.V) || (e.BothWays && !AddsArc(g, pts, arcs, e.V, e.U)))
                            {
                                return false;
                            }

                            break;
                        }

                    case MoveOp m when m.Vertex < pts.Count:
                        {
                            var p = Point(m.X, m.Y, m.Z, dimension);
                            var moved = pts.ToList();
                            moved[m.Vertex] = p;
                            var expected = Violations(moved, Segments(arcs));
                            if (!Reports(() => g.MoveVertex(m.Vertex, AsDecimal(p, decimals)), expected))
                            {
                                return false;
                            }

                            if (expected.Count == 0)
                            {
                                pts = moved;
                            }

                            break;
                        }

                    case RemoveOp r when r.U < pts.Count && r.V < pts.Count:
                        {
                            if (g.RemoveArc(r.U, r.V) != arcs.Remove((r.U, r.V)))
                            {
                                return false;
                            }

                            break;
                        }

                    case RemoveVertexOp r when r.Vertex < pts.Count:
                        {
                            g.RemoveVertex(r.Vertex);
                            pts.RemoveAt(r.Vertex);
                            arcs = Without(arcs, r.Vertex);
                            break;
                        }
                }
            }

            return g.VertexCount == pts.Count && g.ArcCount == arcs.Count
                && g.Arcs.Select(a => (a.U, a.V)).ToHashSet().SetEquals(arcs)
                && HasPositions(g, pts, decimals);
        }, iter: Iterations);
    }

    /// <summary>
    /// Adds the arc <c>u→v</c>: whether it reports exactly the violations of the graph it would
    /// make, and is added exactly when it is new and accepted. Updates <paramref name="arcs"/>.
    /// </summary>
    private static bool AddsArc(DirectedGeometricGraph g, List<long[]> pts, HashSet<(int, int)> arcs, int u, int v)
    {
        var exists = arcs.Contains((u, v));
        HashSet<string> expected = [];
        if (u == v)
        {
            expected = [$"self-loop {u}"];
        }
        else if (!exists)
        {
            expected = Violations(pts, Segments([.. arcs, (u, v)]));
        }

        var added = false;
        if (!Reports(() => added = g.AddArc(u, v), expected) || added != (expected.Count == 0 && !exists))
        {
            return false;
        }

        if (added)
        {
            arcs.Add((u, v));
        }

        return true;
    }

    /// <summary>The segments the arcs lie on, each once, smaller id first.</summary>
    private static HashSet<(int, int)> Segments(IEnumerable<(int U, int V)> arcs) =>
        [.. arcs.Select(arc => (Math.Min(arc.U, arc.V), Math.Max(arc.U, arc.V)))];

    /// <summary>
    /// The links once <paramref name="removed"/> is gone (MODEL.md §2, "Removing a vertex"): its
    /// own go, and every id above it takes the id one below its own.
    /// </summary>
    private static HashSet<(int, int)> Without(HashSet<(int, int)> links, int removed)
    {
        var shifted = new HashSet<(int, int)>();
        foreach (var (u, v) in links)
        {
            if (u != removed && v != removed)
            {
                shifted.Add((u > removed ? u - 1 : u, v > removed ? v - 1 : v));
            }
        }

        return shifted;
    }

    /// <summary>Whether every vertex of <paramref name="g"/> is at its position in <paramref name="pts"/>, in order.</summary>
    private static bool HasPositions(IAttractionGraph g, List<long[]> pts, int decimals) =>
        Enumerable.Range(0, pts.Count).All(v => g.Coordinates(v).SequenceEqual(AsDecimal(pts[v], decimals)));

    private static long[] Point(long x, long y, long z, int dimension) => dimension == 2 ? [x, y] : [x, y, z];

    // A scaled point in the graph's units: x / 10^decimals, exactly.
    private static decimal[] AsDecimal(long[] p, int decimals)
    {
        var unit = 1m;
        for (var i = 0; i < decimals; i++)
        {
            unit *= 10;
        }

        return [.. p.Select(x => x / unit)];
    }

    /// <summary>
    /// Runs the operation: whether it reports exactly <paramref name="expected"/>, each
    /// violation once (and is accepted when nothing is expected).
    /// </summary>
    private static bool Reports(Action operation, HashSet<string> expected)
    {
        IReadOnlyList<Violation> reported = [];
        try
        {
            operation();
        }
        catch (GraphValidationException e)
        {
            reported = e.Violations;
        }

        var texts = reported.Select(Text).ToHashSet();
        return texts.Count == reported.Count && texts.SetEquals(expected);
    }

    // Coincident vertices and the ends of a segment are reported in ascending order.
    private static string Text(Violation violation) => violation switch
    {
        CoincidentVertices c => $"coincident {c.First} {c.Second}",
        VertexInsideSegment i => $"inside {i.Vertex} {i.Segment.U} {i.Segment.V}",
        SelfLoop s => $"self-loop {s.Vertex}",
        _ => violation.ToString(),
    };

    /// <summary>MODEL.md §2 M2 by brute force: every violation of the graph, as text.</summary>
    private static HashSet<string> Violations(List<long[]> pts, ICollection<(int, int)> edges)
    {
        var violations = new HashSet<string>();
        for (var i = 0; i < pts.Count; i++)
        {
            for (var j = i + 1; j < pts.Count; j++)
            {
                if (pts[i].SequenceEqual(pts[j]))
                {
                    violations.Add($"coincident {i} {j}");
                }
            }
        }

        foreach (var (a, b) in edges)
        {
            var r = Diff(pts[b], pts[a]);
            for (var w = 0; w < pts.Count; w++)
            {
                if (w == a || w == b)
                {
                    continue;
                }

                var s = Diff(pts[w], pts[a]);
                var rr = Dot(r, r);
                var rs = Dot(r, s);
                if (rr * Dot(s, s) == rs * rs && rs > 0 && rs < rr)
                {
                    violations.Add($"inside {w} {a} {b}");
                }
            }
        }

        return violations;
    }

    private static BigInteger[] Diff(long[] p, long[] q) => [.. p.Zip(q, (x, y) => (BigInteger)x - y)];

    private static BigInteger Dot(BigInteger[] a, BigInteger[] b) => a.Zip(b, (x, y) => x * y).Aggregate(BigInteger.Zero, (s, x) => s + x);
}
