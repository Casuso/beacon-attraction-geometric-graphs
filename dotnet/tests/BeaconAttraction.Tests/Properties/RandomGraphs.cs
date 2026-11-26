using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Random small graphs on a grid, where ties, right angles and dead points are frequent. They
/// are built with validation, so they are valid: what a graph rejects is skipped. Larger random
/// geometric graphs come from <see cref="RandomGeometric"/>.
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

    /// <summary>
    /// <paramref name="n"/> distinct random points of [0, 10⁴]^d, each joined to every point
    /// within the radius of average degree <paramref name="degree"/>: hundreds or thousands of
    /// vertices, far more than the recipes above. Without validation (the default), an edge may
    /// pass through a vertex (MODEL.md §2, M2), which only the tests that compare two runs of a
    /// graph can accept. With it, such edges are left out, so the graph is valid.
    /// </summary>
    public static GeometricGraph RandomGeometric(int dimension, int n, int degree, int seed, bool validate = false)
    {
        const double Extent = 10_000;
        var random = new Random(seed);
        var g = new GeometricGraph(dimension, decimals: 0, validate);
        var points = new List<int[]>();
        var seen = new HashSet<string>();
        while (points.Count < n)
        {
            var p = Enumerable.Range(0, dimension).Select(_ => random.Next(0, (int)Extent + 1)).ToArray();
            if (seen.Add(string.Join(",", p)))
            {
                points.Add(p);
                g.AddVertex([.. p.Select(x => (decimal)x)]);
            }
        }

        // The ball of radius r holds `degree` points on average: n · ball(r) / Extent^d = degree.
        var unitBall = dimension == 2 ? Math.PI : 4 * Math.PI / 3;
        var radius = Extent * Math.Pow(degree / (n * unitBall), 1.0 / dimension);
        for (var u = 0; u < n; u++)
        {
            for (var v = u + 1; v < n; v++)
            {
                var squaredDistance = points[u].Zip(points[v]).Sum(p => Math.Pow(p.First - p.Second, 2));
                if (squaredDistance <= radius * radius)
                {
                    Try(() => g.AddEdge(u, v));   // only a validated graph rejects one
                }
            }
        }

        return g;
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
