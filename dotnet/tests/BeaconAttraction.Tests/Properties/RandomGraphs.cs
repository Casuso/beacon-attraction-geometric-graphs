using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Random small graphs on a grid, where ties, right angles and dead points are frequent. They
/// are built with validation, so they are valid: what a graph rejects is skipped.
/// </summary>
internal static class RandomGraphs
{
    /// <summary>Up to 9 distinct grid points and random edges.</summary>
    public static Gen<GeometricGraph> Undirected(int dimension) =>
        Gen.Select(Points(dimension), Gen.Select(Gen.Int[0, 8], Gen.Int[0, 8]).Array[0, 20])
        .Select((points, edges) =>
        {
            var g = new GeometricGraph(dimension, decimals: 0);
            foreach (var p in points.DistinctBy(p => string.Join(",", p)))
            {
                Try(() => g.AddVertex([.. p.Select(x => (decimal)x)]));
            }

            foreach (var (u, v) in edges)
            {
                if (u < g.VertexCount && v < g.VertexCount)
                {
                    Try(() => g.AddEdge(u, v));
                }
            }

            return g;
        });

    /// <summary>
    /// Up to 9 distinct grid points and random arcs, a third of them with the opposite arc too
    /// (a two-way link).
    /// </summary>
    public static Gen<DirectedGeometricGraph> Directed(int dimension) =>
        Gen.Select(Points(dimension), Gen.Select(Gen.Int[0, 8], Gen.Int[0, 8], Gen.Int[0, 2]).Array[0, 24])
        .Select((points, arcs) =>
        {
            var g = new DirectedGeometricGraph(dimension, decimals: 0);
            foreach (var p in points.DistinctBy(p => string.Join(",", p)))
            {
                Try(() => g.AddVertex([.. p.Select(x => (decimal)x)]));
            }

            foreach (var (u, v, kind) in arcs)
            {
                if (u < g.VertexCount && v < g.VertexCount)
                {
                    Try(() => g.AddArc(u, v));
                    if (kind == 0)
                    {
                        Try(() => g.AddArc(v, u));
                    }
                }
            }

            return g;
        });

    /// <summary>
    /// 12 to 20 distinct points of a grid of side 9 and 30 to 90 random edges: big enough that
    /// a cover often needs the search after its reductions (about one graph in eight, in 2D),
    /// small enough for a brute-force cover.
    /// </summary>
    public static Gen<GeometricGraph> Medium(int dimension) =>
        Gen.Select(Gen.Int[-4, 4].Array[dimension].Array[12, 20], Gen.Select(Gen.Int[0, 19], Gen.Int[0, 19]).Array[30, 90])
        .Select((points, edges) =>
        {
            var g = new GeometricGraph(dimension, decimals: 0);
            foreach (var p in points.DistinctBy(p => string.Join(",", p)))
            {
                Try(() => g.AddVertex([.. p.Select(x => (decimal)x)]));
            }

            foreach (var (u, v) in edges)
            {
                if (u < g.VertexCount && v < g.VertexCount)
                {
                    Try(() => g.AddEdge(u, v));
                }
            }

            return g;
        });

    /// <summary>
    /// Removes each arc of <paramref name="graph"/> with probability <paramref name="chance"/>,
    /// so that some two-way links become one-way, and returns it.
    /// </summary>
    public static DirectedGeometricGraph WithoutSomeArcs(DirectedGeometricGraph graph, int seed, double chance)
    {
        var random = new Random(seed);
        foreach (var arc in graph.Arcs.ToList())
        {
            if (random.NextDouble() < chance)
            {
                graph.RemoveArc(arc.U, arc.V);
            }
        }

        return graph;
    }

    private static Gen<int[][]> Points(int dimension) => Gen.Int[-3, 3].Array[dimension].Array[1, 9];

    /// <summary>Runs an operation that the graph may reject.</summary>
    private static void Try(Action operation)
    {
        try
        {
            operation();
        }
        catch (GraphValidationException)
        {
        }
    }
}
