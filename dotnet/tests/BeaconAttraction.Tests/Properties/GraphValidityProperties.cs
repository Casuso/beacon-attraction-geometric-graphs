using System.Numerics;
using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Random sequences of operations on small grids, where collinear triples and coincidences
/// are frequent. A brute-force check of MODEL.md §2 M2, written independently with
/// BigInteger and the |r|²|s|² = (r·s)² form, decides what the graph should accept.
/// </summary>
public class GraphValidityProperties
{
    private const long Iterations = 2_000;

    private abstract record Op;

    private sealed record AddVertexOp(long X, long Y, long Z) : Op;

    private sealed record AddEdgeOp(int U, int V) : Op;

    private sealed record MoveOp(int Vertex, long X, long Y, long Z) : Op;

    private sealed record RemoveOp(int U, int V) : Op;

    private static Gen<Op> OpGen(int range) => Gen.Frequency(
        (4, Gen.Select(Gen.Long[-range, range], Gen.Long[-range, range], Gen.Long[-range, range])
            .Select(t => (Op)new AddVertexOp(t.Item1, t.Item2, t.Item3))),
        (5, Gen.Select(Gen.Int[0, 9], Gen.Int[0, 9]).Select(t => (Op)new AddEdgeOp(t.Item1, t.Item2))),
        (2, Gen.Select(Gen.Int[0, 9], Gen.Long[-range, range], Gen.Long[-range, range], Gen.Long[-range, range])
            .Select(t => (Op)new MoveOp(t.Item1, t.Item2, t.Item3, t.Item4))),
        (1, Gen.Select(Gen.Int[0, 9], Gen.Int[0, 9]).Select(t => (Op)new RemoveOp(t.Item1, t.Item2))));

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryOperation_IsAcceptedExactlyWhenTheResultIsValid(int dimension)
    {
        OpGen(3).Array[1, 30].Sample(ops =>
        {
            var g = new GeometricGraph(dimension, decimals: 0);
            var pts = new List<long[]>();
            var edges = new HashSet<(int, int)>();
            foreach (var op in ops)
            {
                switch (op)
                {
                    case AddVertexOp a:
                        {
                            var p = Point(a.X, a.Y, a.Z, dimension);
                            var valid = Valid([.. pts, p], edges);
                            var accepted = Try(() => g.AddVertex(AsDecimal(p)));
                            if (accepted != valid)
                            {
                                return false;
                            }

                            if (accepted)
                            {
                                pts.Add(p);
                            }

                            break;
                        }

                    case AddEdgeOp e when e.U < pts.Count && e.V < pts.Count:
                        {
                            var key = (Math.Min(e.U, e.V), Math.Max(e.U, e.V));
                            var exists = edges.Contains(key);
                            var valid = e.U != e.V && (exists || Valid(pts, [.. edges, key]));
                            var added = false;
                            var accepted = Try(() => added = g.AddEdge(e.U, e.V));
                            if (accepted != valid || (accepted && added == exists))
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
                            var valid = Valid(moved, edges);
                            var accepted = Try(() => g.MoveVertex(m.Vertex, AsDecimal(p)));
                            if (accepted != valid)
                            {
                                return false;
                            }

                            if (accepted)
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
                }
            }

            return g.VertexCount == pts.Count && g.EdgeCount == edges.Count
                && g.Edges.Select(e => (e.U, e.V)).ToHashSet().SetEquals(edges);
        }, iter: Iterations);
    }

    private static long[] Point(long x, long y, long z, int dimension) => dimension == 2 ? [x, y] : [x, y, z];

    private static decimal[] AsDecimal(long[] p) => [.. p.Select(x => (decimal)x)];

    private static bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (GraphValidationException)
        {
            return false;
        }
    }

    /// <summary>MODEL.md §2 M2 by brute force.</summary>
    private static bool Valid(List<long[]> pts, ICollection<(int, int)> edges)
    {
        for (var i = 0; i < pts.Count; i++)
        {
            for (var j = i + 1; j < pts.Count; j++)
            {
                if (pts[i].SequenceEqual(pts[j]))
                {
                    return false;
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
                    return false;
                }
            }
        }

        return true;
    }

    private static BigInteger[] Diff(long[] p, long[] q) => [.. p.Zip(q, (x, y) => (BigInteger)x - y)];

    private static BigInteger Dot(BigInteger[] a, BigInteger[] b) => a.Zip(b, (x, y) => x * y).Aggregate(BigInteger.Zero, (s, x) => s + x);
}
