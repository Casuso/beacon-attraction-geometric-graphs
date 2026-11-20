using BeaconAttraction.Indexes;
using CsCheck;
using static BeaconAttraction.Tests.Properties.TreeText;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Parallel runs give exactly the sequential results (docs/API.md, "Parallel execution"). The
/// graphs have 1,100 to 1,500 vertices, above the size where the loops go parallel, with
/// random edges and a hub of 60 neighbors, so the indexes build real trees. They are built
/// without validation, to keep generation fast; the comparison does not need a valid graph.
/// </summary>
public class ParallelProperties
{
    private const long Iterations = 20;

    private static readonly ParallelOptions _parallel = new() { MaxDegreeOfParallelism = 4 };

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ToFrozen_InParallel_MakesTheSameCopy(int dimension)
    {
        GraphGen(dimension).Sample(g =>
        {
            var sequential = g.ToFrozen();
            var parallel = g.ToFrozen(_parallel);
            for (var u = 0; u < g.VertexCount; u++)
            {
                Assert.Equal(sequential.Neighbors(u), parallel.Neighbors(u));
            }

            if (((IGraphView)sequential).NeighborIndex is KDTreeIndex index)
            {
                var parallelIndex = Assert.IsType<KDTreeIndex>(((IGraphView)parallel).NeighborIndex);
                for (var u = 0; u < g.VertexCount; u++)
                {
                    Assert.Equal(index.FaceStarts(u).ToArray(), parallelIndex.FaceStarts(u).ToArray());
                }
            }
        }, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void AttractionForest_InParallel_IsTheSameForest(int dimension)
    {
        Gen.Select(GraphGen(dimension), Gen.Int[0, 1_099].Array[3]).Sample((g, beacons) =>
        {
            var f = g.ToFrozen(_parallel);
            foreach (var b in beacons)
            {
                var expected = g.AttractionForest(b).Trees.Select(Describe).ToList();
                Assert.Equal(expected, g.AttractionForest(b, _parallel).Trees.Select(Describe));
                Assert.Equal(expected, f.AttractionForest(b, _parallel).Trees.Select(Describe));
            }
        }, iter: Iterations);
    }

    /// <summary>
    /// Vertices on a line, joined in order: every vertex is in the kernel, so every candidate
    /// tests every witness, and <c>IsInKernel</c> goes parallel after its first witnesses. The
    /// line is connected, so the component kernels are the same computation (the random graphs
    /// test them).
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Kernels_InParallel_AreTheSame_OnALine(int dimension)
    {
        Gen.Select(LineGen(dimension), Gen.Int[0, 199].Array[2]).Sample((g, beacons) =>
        {
            foreach (IGeometricGraph graph in new IGeometricGraph[] { g, g.ToFrozen() })
            {
                var kernel = graph.Kernel();
                Assert.Equal(g.VertexCount, kernel.Count);   // the worst case, as intended
                Assert.Equal(kernel, graph.Kernel(_parallel));
                foreach (var b in beacons)
                {
                    Assert.True(graph.IsInKernel(b, _parallel));
                }
            }
        }, iter: Iterations);
    }

    /// <summary>
    /// The random graphs with a path through their first 1,100 vertices: that component's
    /// candidates usually fail early. The rest of the graph is usually disconnected from it.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Kernels_InParallel_AreTheSame_OnRandomGraphs(int dimension)
    {
        Gen.Select(GraphGen(dimension), Gen.Int[0, 1_099].Array[2]).Sample((g, beacons) =>
        {
            for (var v = 1; v < 1_100; v++)
            {
                g.AddEdge(v - 1, v);
            }

            AssertSameKernels(g, beacons);
        }, iter: Iterations);
    }

    /// <summary>Every kernel method, sequential against parallel, on the graph and its frozen copy.</summary>
    private static void AssertSameKernels(GeometricGraph g, int[] beacons)
    {
        foreach (IGeometricGraph graph in new IGeometricGraph[] { g, g.ToFrozen() })
        {
            Assert.Equal(graph.Kernel(), graph.Kernel(_parallel));
            Assert.Equal(graph.ComponentKernel(0), graph.ComponentKernel(0, _parallel));
            foreach (var b in beacons)
            {
                Assert.Equal(graph.IsInKernel(b), graph.IsInKernel(b, _parallel));
                Assert.Equal(graph.IsInComponentKernel(b), graph.IsInComponentKernel(b, _parallel));
            }
        }
    }

    /// <summary>
    /// 200 to 400 vertices at distinct random points of the x axis, joined in order along it:
    /// enough for <c>IsInKernel</c> to go parallel after its first 128 witnesses.
    /// </summary>
    private static Gen<GeometricGraph> LineGen(int dimension) =>
        Gen.Select(Gen.Int[200, 400], Gen.UInt).Select((n, seed) =>
        {
            var random = new Random((int)seed);
            var xs = new SortedSet<int>();
            while (xs.Count < n)
            {
                xs.Add(random.Next(-1_000_000, 1_000_001));
            }

            var g = new GeometricGraph(dimension, decimals: 0, validate: false);
            foreach (var x in xs)
            {
                var p = new decimal[dimension];
                p[0] = x;
                g.AddVertex(p);
            }

            for (var v = 1; v < n; v++)
            {
                g.AddEdge(v - 1, v);
            }

            return g;
        });

    /// <summary>
    /// 1,100 to 1,500 distinct random points in [−10⁴, 10⁴]^d, scaled by 1 (Int128 queries) or
    /// 2^40 (BigInteger queries); each vertex joined to 1 to 6 random vertices, and vertex 0 to
    /// 60 more.
    /// </summary>
    private static Gen<GeometricGraph> GraphGen(int dimension) =>
        Gen.Select(Gen.Int[1_100, 1_500], Gen.UInt, Gen.OneOf(Gen.Const(1L), Gen.Const(1L << 40)))
        .Select((n, seed, scale) =>
        {
            var random = new Random((int)seed);
            var g = new GeometricGraph(dimension, decimals: 0, validate: false);
            var points = new HashSet<string>();
            while (g.VertexCount < n)
            {
                var p = Enumerable.Range(0, dimension).Select(_ => random.Next(-10_000, 10_001)).ToArray();
                if (points.Add(string.Join(",", p)))
                {
                    g.AddVertex([.. p.Select(x => x * (decimal)scale)]);
                }
            }

            for (var u = 0; u < n; u++)
            {
                var edges = u == 0 ? 60 : random.Next(1, 7);
                for (var k = 0; k < edges; k++)
                {
                    var v = random.Next(n);
                    if (v != u)
                    {
                        g.AddEdge(u, v);
                    }
                }
            }

            return g;
        });
}
