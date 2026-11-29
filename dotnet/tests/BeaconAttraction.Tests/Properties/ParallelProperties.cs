using BeaconAttraction.Indexes;
using CsCheck;
using static BeaconAttraction.Tests.Properties.TreeText;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Parallel runs give exactly the sequential results (docs/CSHARP-API.md, "Parallel execution").
/// The graphs have 1,100 to 1,500 vertices, above the size where the loops go parallel, with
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
            var parallel = g.ToFrozen(parallel: _parallel);
            for (var u = 0; u < g.VertexCount; u++)
            {
                Assert.Equal(sequential.Neighbors(u), parallel.Neighbors(u));
            }

            if (sequential.Engine.NeighborIndex is KDTreeIndex index)
            {
                var parallelIndex = Assert.IsType<KDTreeIndex>(parallel.Engine.NeighborIndex);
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
            foreach (IGeometricGraph graph in new IGeometricGraph[] { g, g.ToFrozen(parallel: _parallel) })
            {
                foreach (var b in beacons)
                {
                    Assert.Equal(Describe(graph.AttractionForest(b)), Describe(graph.AttractionForest(b, _parallel)));
                }
            }
        }, iter: Iterations);
    }

    /// <summary>
    /// A frozen copy queried from many threads at once gives every query the result it gives
    /// alone (docs/CSHARP-API.md: any number of threads can query a frozen copy). Each query here
    /// is sequential; the threads are the callers', 8 of them sharing one copy, with every beacon
    /// asked three times. The directed copy too: its in-arrays are read by the reverse search.
    /// Fewer graphs than the other tests: what varies here is the threads, not the graph.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void FrozenCopy_QueriedFromManyThreads_GivesTheSameResults(int dimension)
    {
        Gen.Select(GraphGen(dimension), Gen.Int[0, 1_099].Array[8]).Sample((g, beacons) =>
        {
            foreach (IAttractionGraph frozen in new IAttractionGraph[] { g.ToFrozen(), g.ToDirected().ToFrozen() })
            {
                var alone = beacons.Select(b => Answers(frozen, b)).ToArray();
                var together = new string[3 * beacons.Length];
                Parallel.For(0, together.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
                    together[i] = Answers(frozen, beacons[i % beacons.Length]));
                for (var i = 0; i < together.Length; i++)
                {
                    Assert.Equal(alone[i % beacons.Length], together[i]);
                }
            }
        }, iter: 8);
    }

    /// <summary>
    /// Vertices on a line, joined in order: every vertex is in the kernel, so every candidate
    /// tests every witness, and <c>IsInKernel</c> goes parallel after its first witnesses. The
    /// line is connected, so the component kernels are the same computation (the random graphs
    /// test them). Its directed copy, two arcs per edge, is the same on the directed path.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Kernels_InParallel_AreTheSame_OnALine(int dimension)
    {
        Gen.Select(LineGen(dimension), Gen.Int[0, 199].Array[2]).Sample((g, beacons) =>
        {
            var d = g.ToDirected();
            foreach (IAttractionGraph graph in new IAttractionGraph[] { g, g.ToFrozen(), d, d.ToFrozen() })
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
    /// The lines again, with a vertex <c>s</c> just above the middle, joined to the line's two
    /// ends, and a vertex <c>t</c> above <c>s</c>, joined to <c>s</c> alone. Toward any other
    /// vertex of the line, the steepest edge of <c>s</c> passes that vertex by and stops at a
    /// dead point, so <c>s</c> keeps every such vertex out of the kernel. Every vertex of the line
    /// still steps along it, and <c>t</c> steps to <c>s</c>. With three neighbors, more than any
    /// other vertex, <c>s</c> is the last witness, so <c>IsInKernel</c> finds it in its parallel
    /// part, after the first witnesses have passed. The other kernel properties never get
    /// there: on the plain lines every witness passes, and on the random graphs a failing
    /// candidate fails at its first witnesses.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void IsInKernel_InParallel_FindsALateFailingWitness(int dimension)
    {
        Gen.Select(LineGen(dimension), Gen.Int[1, 198].Array[2]).Sample((g, beacons) =>
        {
            var last = g.VertexCount - 1;
            var middle = Math.Floor((g.Coordinates(0)[0] + g.Coordinates(last)[0]) / 2);
            var s = g.AddVertex(Above(dimension, middle, 1000));
            var t = g.AddVertex(Above(dimension, middle, 2000));
            g.AddEdge(0, s);
            g.AddEdge(last, s);
            g.AddEdge(s, t);

            var d = g.ToDirected();
            foreach (IAttractionGraph graph in new IAttractionGraph[] { g, g.ToFrozen(), d, d.ToFrozen() })
            {
                Assert.Equal(graph.Kernel(), graph.Kernel(_parallel));
                foreach (var b in beacons)   // inner vertices of the line
                {
                    Assert.False(graph.IsInKernel(b));   // s keeps them out, as intended
                    Assert.False(graph.IsInKernel(b, _parallel));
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

            AssertSameKernels([g, g.ToFrozen()], beacons);
        }, iter: Iterations);
    }

    /// <summary>
    /// The same graphs as directed graphs, with up to a third of their arcs removed. With none
    /// removed, the component of the path has every vertex as a candidate; with some removed,
    /// the candidates are those every vertex reaches, often none.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Kernels_InParallel_AreTheSame_OnRandomDirectedGraphs(int dimension)
    {
        Gen.Select(GraphGen(dimension), Gen.UInt, Gen.Int[0, 3], Gen.Int[0, 1_099].Array[2]).Sample((g, seed, removed, beacons) =>
        {
            for (var v = 1; v < 1_100; v++)
            {
                g.AddEdge(v - 1, v);
            }

            var d = RandomGraphs.WithoutSomeArcs(g.ToDirected(), (int)seed, removed / 10.0);
            AssertSameKernels([d, d.ToFrozen()], beacons);
        }, iter: Iterations);
    }

    /// <summary>
    /// Minimum covers of random geometric graphs of 100 to 250 vertices at average degree 2 to
    /// 6, and of their directed copies with up to a third of their arcs removed. At low degree a
    /// graph has many components, covered in parallel; at higher degree its largest components
    /// usually have more than 64 vertices and no kernel vertex, so their attracted sets are
    /// computed in parallel too, nested in the loop over components. With a thread limit, which
    /// the nested loops share, and without one. Fewer graphs than the other tests: each cover
    /// computes a beacon tree per vertex.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void MinimumCover_InParallel_IsTheSame(int dimension)
    {
        Gen.Select(Gen.Int[100, 250], Gen.Int[2, 6], Gen.UInt, Gen.Int[0, 3]).Sample((n, degree, seed, removed) =>
        {
            var g = RandomGraphs.RandomGeometric(dimension, n, degree, (int)seed);
            var d = RandomGraphs.WithoutSomeArcs(g.ToDirected(), (int)seed, removed / 10.0);
            foreach (IAttractionGraph graph in new IAttractionGraph[] { g, g.ToFrozen(), d, d.ToFrozen() })
            {
                var cover = graph.MinimumCover().Beacons;
                Assert.Equal(cover, graph.MinimumCover(parallel: _parallel).Beacons);
                Assert.Equal(cover, graph.MinimumCover(parallel: new ParallelOptions()).Beacons);
            }
        }, iter: 5);
    }

    /// <summary>
    /// Greedy covers of random geometric graphs of 300 to 1,500 vertices at average degree 3 to
    /// 10, and of their directed copies with up to a third of their arcs removed. At low degree
    /// a graph has many components, covered in parallel; at higher degree a few large ones take
    /// many rounds, each computing its trees in parallel, nested in the loop over components.
    /// With a thread limit, which the nested loops share, and without one.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void GreedyCover_InParallel_IsTheSame(int dimension)
    {
        Gen.Select(Gen.Int[300, 1_500], Gen.Int[3, 10], Gen.UInt, Gen.Int[0, 3]).Sample((n, degree, seed, removed) =>
        {
            var g = RandomGraphs.RandomGeometric(dimension, n, degree, (int)seed);
            var d = RandomGraphs.WithoutSomeArcs(g.ToDirected(), (int)seed, removed / 10.0);
            foreach (IAttractionGraph graph in new IAttractionGraph[] { g, g.ToFrozen(), d, d.ToFrozen() })
            {
                var cover = graph.GreedyCover().Beacons;
                Assert.Equal(cover, graph.GreedyCover(parallel: _parallel).Beacons);
                Assert.Equal(cover, graph.GreedyCover(parallel: new ParallelOptions()).Beacons);
            }
        }, iter: 10);
    }

    /// <summary>
    /// Attracted trees on grids, where trees are large and their levels wide. In an exact 2D
    /// king's grid there are no ties, and the center beacon attracts the whole grid, with levels
    /// past 256 vertices, so the parallel phase runs. Jittered grids add dead points and uneven
    /// trees. Each graph is compared with itself: sequential against parallel.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void AttractionTrees_InParallel_AreTheSame(int dimension)
    {
        Gen.Select(Gen.Bool, Gen.UInt, Gen.Int[0, 1_000_000].Array[2]).Sample((jitter, seed, picks) =>
        {
            var (g, center) = Grid(dimension, jitter, seed);
            var beacon = picks[0] % g.VertexCount;
            var vertex = picks[1] % g.VertexCount;
            if (dimension == 2 && !jitter)
            {
                var centerTree = g.AttractionBeaconTree(center);
                Assert.Equal(g.VertexCount, centerTree.Vertices.Count);
                Assert.True(WidestLevel(centerTree) >= 256);   // the parallel phase runs, as intended
            }

            foreach (IGeometricGraph graph in new IGeometricGraph[] { g, g.ToFrozen() })
            {
                Assert.Equal(Describe(graph.AttractionBeaconTree(center)), Describe(graph.AttractionBeaconTree(center, _parallel)));
                Assert.Equal(Describe(graph.AttractionBeaconTree(beacon)), Describe(graph.AttractionBeaconTree(beacon, _parallel)));
                Assert.Equal(Describe(graph.AttractionTree(beacon, vertex)), Describe(graph.AttractionTree(beacon, vertex, _parallel)));
            }
        }, iter: Iterations);
    }

    /// <summary>
    /// The same grids as directed graphs, with up to a third of their arcs removed. With none
    /// removed, the exact 2D grid's center tree is the undirected one, levels past 256
    /// included, so the parallel phase runs over the in-neighbors, kept apart from the
    /// out-neighbors. Each graph is compared with itself.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void AttractionTrees_InParallel_AreTheSame_Directed(int dimension)
    {
        Gen.Select(Gen.Bool, Gen.UInt, Gen.Int[0, 3], Gen.Int[0, 1_000_000].Array[2]).Sample((jitter, seed, removed, picks) =>
        {
            var (g, center) = Grid(dimension, jitter, seed);
            var d = RandomGraphs.WithoutSomeArcs(g.ToDirected(), (int)seed, removed / 10.0);
            var beacon = picks[0] % d.VertexCount;
            var vertex = picks[1] % d.VertexCount;
            if (dimension == 2 && !jitter && removed == 0)
            {
                Assert.True(WidestLevel(d.AttractionBeaconTree(center)) >= 256);   // the parallel phase runs, as intended
            }

            foreach (IDirectedGeometricGraph graph in new IDirectedGeometricGraph[] { d, d.ToFrozen() })
            {
                Assert.Equal(Describe(graph.AttractionBeaconTree(center)), Describe(graph.AttractionBeaconTree(center, _parallel)));
                Assert.Equal(Describe(graph.AttractionBeaconTree(beacon)), Describe(graph.AttractionBeaconTree(beacon, _parallel)));
                Assert.Equal(Describe(graph.AttractionTree(beacon, vertex)), Describe(graph.AttractionTree(beacon, vertex, _parallel)));
            }
        }, iter: Iterations);
    }

    /// <summary>The most vertices at one depth of the tree, counting from the vertices directly under its end.</summary>
    private static int WidestLevel(AttractionTree tree)
    {
        var children = tree.Vertices.Zip(tree.Nexts).ToLookup(p => p.Second, p => p.First);
        var widest = 0;
        var level = children[-1].ToList();
        while (level.Count > 0)
        {
            widest = Math.Max(widest, level.Count);
            level = [.. level.SelectMany(v => children[v])];
        }

        return widest;
    }

    /// <summary>
    /// A grid with every point joined to all its neighbors (8 in 2D, 26 in 3D): 70 to 80 points
    /// a side in 2D, 10 to 12 in 3D, spaced 10 apart, each moved by up to 3 per axis when
    /// <paramref name="jitter"/>. Jitter can put a point exactly inside an edge, which a valid
    /// graph forbids (MODEL.md §2, M2), so such edges are left out. Returns the graph and its
    /// center vertex.
    /// </summary>
    private static (GeometricGraph Graph, int Center) Grid(int dimension, bool jitter, uint seed)
    {
        var random = new Random((int)seed);
        var side = dimension == 2 ? random.Next(70, 81) : random.Next(10, 13);
        var count = (int)Math.Pow(side, dimension);
        var g = new GeometricGraph(dimension, decimals: 0, validate: false);
        var points = new long[count][];
        for (var id = 0; id < count; id++)
        {
            points[id] = [.. Cell(id, side, dimension).Select(i => (i * 10L) + (jitter ? random.Next(-3, 4) : 0))];
            g.AddVertex([.. points[id].Select(x => (decimal)x)]);
        }

        // Each neighbor offset in {−1, 0, 1}^d except 0; an edge is added from its smaller end.
        var offsets = Enumerable.Range(0, (int)Math.Pow(3, dimension))
            .Select(code => Cell(code, 3, dimension).Select(x => x - 1).ToArray())
            .Where(offset => offset.Any(x => x != 0))
            .ToList();
        for (var id = 0; id < count; id++)
        {
            var cell = Cell(id, side, dimension);
            foreach (var offset in offsets)
            {
                var neighbor = cell.Zip(offset, (x, d) => x + d).ToArray();
                if (neighbor.All(x => x >= 0 && x < side))
                {
                    var other = Enumerable.Range(0, dimension).Sum(i => neighbor[i] * (int)Math.Pow(side, i));
                    if (other > id && !NearbyPointInside(points, id, other, cell, offsets, side))
                    {
                        g.AddEdge(id, other);
                    }
                }
            }
        }

        var middle = side / 2;
        return (g, Enumerable.Range(0, dimension).Sum(i => middle * (int)Math.Pow(side, i)));
    }

    /// <summary>
    /// Whether a point of a cell next to <paramref name="cell"/> lies inside the edge from
    /// <paramref name="u"/> to <paramref name="v"/>; points farther away cannot.
    /// </summary>
    private static bool NearbyPointInside(long[][] points, int u, int v, int[] cell, List<int[]> offsets, int side)
    {
        foreach (var offset in offsets)
        {
            var near = cell.Zip(offset, (x, d) => x + d).ToArray();
            if (near.Any(x => x < 0 || x >= side))
            {
                continue;
            }

            var w = Enumerable.Range(0, cell.Length).Sum(i => near[i] * (int)Math.Pow(side, i));
            if (w == v)
            {
                continue;
            }

            // Inside: uw is a multiple of uv strictly between 0 and 1 (MODEL.md §2, M2).
            long[] uv = [.. points[v].Zip(points[u], (a, b) => a - b)];
            long[] uw = [.. points[w].Zip(points[u], (a, b) => a - b)];
            var dot = uv.Zip(uw, (a, b) => a * b).Sum();
            var squared = uv.Sum(a => a * a);
            if (squared * uw.Sum(a => a * a) == dot * dot && dot > 0 && dot < squared)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The grid cell of vertex <paramref name="id"/>: its index on each axis.</summary>
    private static int[] Cell(int id, int side, int dimension)
    {
        var cell = new int[dimension];
        for (var i = 0; i < dimension; i++)
        {
            cell[i] = id % side;
            id /= side;
        }

        return cell;
    }

    /// <summary>The answers of one beacon's queries, as text: its forest, its tree, a path toward it and the kernel test.</summary>
    private static string Answers(IAttractionGraph g, int beacon) =>
        string.Join(
            " | ",
            Describe(g.AttractionForest(beacon)),
            Describe(g.AttractionBeaconTree(beacon)),
            Describe(g.AttractionPath(beacon, (beacon + 1) % g.VertexCount)),
            g.IsInKernel(beacon));

    /// <summary>Every kernel method, sequential against parallel, on each graph (a graph and its frozen copy).</summary>
    private static void AssertSameKernels(IAttractionGraph[] graphs, int[] beacons)
    {
        foreach (var graph in graphs)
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

    /// <summary>The point at <paramref name="x"/> on the x axis and <paramref name="height"/> on the y axis, 0 on the others.</summary>
    private static decimal[] Above(int dimension, decimal x, decimal height)
    {
        var point = new decimal[dimension];
        point[0] = x;
        point[1] = height;
        return point;
    }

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
