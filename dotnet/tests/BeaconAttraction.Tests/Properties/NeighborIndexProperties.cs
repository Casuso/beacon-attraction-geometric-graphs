using System.Numerics;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Every index gives the same steps (MODEL.md §7). Random graphs on a small grid, from 2D to
/// 6D, with many edges per vertex (ties and right angles are frequent), at two scales: 1,
/// where queries run in Int128, and 2^40, where they run in BigInteger (scaling changes no
/// predicate result, MODEL.md §8.1). The cone k-d tree is checked in every dimension it
/// serves up to 6D, the highest its thresholds were measured in.
/// </summary>
public class NeighborIndexProperties
{
    private const long Iterations = 300;

    /// <summary>
    /// The frozen copy's circular index against the mutable graph's linear scan (neighbors in
    /// insertion order), for every beacon and vertex. Small scan out-degrees, so most vertices are
    /// searched and some are scanned.
    /// </summary>
    [Fact]
    public void CircularIndex_GivesTheSameStepsAsTheLinearScan()
    {
        Gen.Select(GraphGen(), Gen.Int[0, 3]).Sample((g, scanOutDegree) =>
        {
            var f = new FrozenGeometricGraph(new FrozenGraph(g.Engine, scanOutDegree));
            Assert.IsType<CircularIndex>(f.Engine.NeighborIndex);
            AssertSameSteps(g, f, vertices: Enumerable.Range(0, g.VertexCount));
        }, iter: Iterations);
    }

    /// <summary>
    /// The precomputed index against the linear scan, for every beacon and vertex, in 2D and
    /// 3D: its rows hold the steps of the index it was built from. At scale 2^40 the rows are
    /// built in BigInteger.
    /// </summary>
    [Fact]
    public void PrecomputedIndex_GivesTheSameStepsAsTheLinearScan()
    {
        Gen.Select(Gen.Bool, GraphGen(), GridGraphGen(3)).Sample((planar, g2, g3) =>
        {
            var g = planar ? g2 : g3;
            var f = new FrozenGeometricGraph(new FrozenGraph(g.Engine, index: NeighborIndexKind.Precomputed));
            Assert.IsType<PrecomputedIndex>(f.Engine.NeighborIndex);
            AssertSameSteps(g, f, vertices: Enumerable.Range(0, g.VertexCount));
        }, iter: Iterations);
    }

    /// <summary>In the 2D frozen copy, every vertex's neighbors are in strictly increasing angular order.</summary>
    [Fact]
    public void FrozenNeighbors_AreInAngularOrder()
    {
        GraphGen().Sample(g =>
        {
            var f = g.ToFrozen();
            for (var u = 0; u < f.VertexCount; u++)
            {
                var neighbors = f.Neighbors(u);
                for (var i = 1; i < neighbors.Count; i++)
                {
                    var (uvX, uvY) = Direction2D(f, u, neighbors[i - 1]);
                    var (uwX, uwY) = Direction2D(f, u, neighbors[i]);
                    Assert.True(Predicates.AngularOrder(uvX, uvY, uwX, uwY) < 0);
                }
            }
        }, iter: Iterations);
    }

    /// <summary>
    /// The frozen copy's cone k-d tree against the mutable graph's linear scan, for every beacon
    /// and vertex, with small scan out-degrees and small leaves so the trees are deep. Graphs on
    /// a small grid: many neighbors share a face coordinate or lie on a face's boundary, and
    /// ties are frequent.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void KDTree_GivesTheSameStepsAsTheLinearScan(int dimension)
    {
        Gen.Select(GridGraphGen(dimension), Gen.Int[0, 3], Gen.Int[1, 4]).Sample((g, scanOutDegree, leafSize) =>
        {
            AssertSameSteps(g, new FrozenGeometricGraph(new FrozenGraph(g.Engine, scanOutDegree, leafSize)), vertices: Enumerable.Range(0, g.VertexCount));
        }, iter: Iterations);
    }

    /// <summary>
    /// The same at one vertex with many neighbors in random directions (deep trees, few ties),
    /// toward beacons in random directions.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void KDTree_GivesTheSameStepsAsTheLinearScan_AtAHub(int dimension)
    {
        Gen.Select(HubGen(dimension), Gen.Int[1, 8]).Sample((g, leafSize) =>
        {
            AssertSameSteps(g, new FrozenGeometricGraph(new FrozenGraph(g.Engine, scanOutDegree: 0, leafSize)), vertices: [0]);
        }, iter: Iterations);
    }

    /// <summary>
    /// In a frozen copy from 3D on, the run of every vertex with more than the scan out-degree
    /// is grouped by face, and every cut splits its part as MODEL.md §7 says: the neighbors
    /// before the middle one have face coordinates at most its own, and those after it at
    /// least. The other runs keep the source's order.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void FrozenNeighbors_AreArrangedAsTheConeKDTree(int dimension)
    {
        Gen.Select(GridGraphGen(dimension), Gen.Int[0, 3], Gen.Int[1, 4]).Sample((g, scanOutDegree, leafSize) =>
        {
            var f = new FrozenGeometricGraph(new FrozenGraph(g.Engine, scanOutDegree, leafSize));
            var index = Assert.IsType<KDTreeIndex>(f.Engine.NeighborIndex);
            for (var u = 0; u < f.VertexCount; u++)
            {
                var neighbors = f.Neighbors(u).ToArray();
                if (neighbors.Length <= scanOutDegree)
                {
                    Assert.Equal(g.Neighbors(u), neighbors);
                    continue;
                }

                var starts = index.FaceStarts(u);
                for (var face = 0; face < index.FaceCount; face++)
                {
                    var part = neighbors[starts[face]..starts[face + 1]];
                    Assert.All(part, v => Assert.Equal(face, Predicates.Face<BigInteger>(Direction(f, u, v)).Index));
                    AssertCuts(f, u, part, CubeFace.FromIndex(face), depth: 0, leafSize);
                }
            }
        }, iter: Iterations);
    }

    /// <summary>The steps of a frozen copy against the linear scan of its source, in both arithmetics.</summary>
    private static void AssertSameSteps(GeometricGraph g, FrozenGeometricGraph f, IEnumerable<int> vertices)
    {
        var linear = g.Engine;
        var frozen = f.Engine;
        for (var b = 0; b < g.VertexCount; b++)
        {
            var expected = linear.NeighborIndex.CreateSearch<BigInteger>(b);
            var actual = frozen.NeighborIndex.CreateSearch<BigInteger>(b);
            var actualInt128 = frozen.QueryArithmetic == ArithmeticPath.Int128
                ? frozen.NeighborIndex.CreateSearch<Int128>(b)
                : null;
            foreach (var u in vertices)
            {
                var step = expected.Steepest(u);
                Assert.Equal(step, actual.Steepest(u));
                if (actualInt128 is not null)
                {
                    Assert.Equal(step, actualInt128.Steepest(u));
                }
            }
        }
    }

    private static void AssertCuts(FrozenGeometricGraph f, int u, int[] part, CubeFace face, int depth, int leafSize)
    {
        if (part.Length <= leafSize)
        {
            return;
        }

        var axis = KDTreeIndex.CutAxis(face, depth, f.Dimension);
        var middle = part.Length / 2;
        var uw = Direction(f, u, part[middle]);
        Assert.All(part[..middle], v => Assert.True(Predicates.FaceCoordinateOrder<BigInteger>(Direction(f, u, v), uw, face, axis) <= 0));
        Assert.All(part[(middle + 1)..], v => Assert.True(Predicates.FaceCoordinateOrder<BigInteger>(Direction(f, u, v), uw, face, axis) >= 0));
        AssertCuts(f, u, part[..middle], face, depth + 1, leafSize);
        AssertCuts(f, u, part[(middle + 1)..], face, depth + 1, leafSize);
    }

    /// <summary>The direction <c>uv = v − u</c> in 2D.</summary>
    private static (BigInteger X, BigInteger Y) Direction2D(FrozenGeometricGraph f, int u, int v)
    {
        var uv = Direction(f, u, v);
        return (uv[0], uv[1]);
    }

    /// <summary>The direction <c>uv = v − u</c>.</summary>
    private static BigInteger[] Direction(FrozenGeometricGraph f, int u, int v)
    {
        var uv = new BigInteger[f.Dimension];
        VectorMath.Direction(f.Engine.ScaledCoordinates(u), f.Engine.ScaledCoordinates(v), uv.AsSpan());
        return uv;
    }

    /// <summary>
    /// Up to 40 distinct points of a grid of side 7 in <paramref name="dimension"/> dimensions,
    /// scaled by 1 or 2^40, and up to 300 random edges; edges the graph rejects are skipped.
    /// </summary>
    private static Gen<GeometricGraph> GridGraphGen(int dimension) =>
        Gen.Select(
            Gen.Int[-3, 3].Array[dimension].Array[1, 40],
            Gen.Select(Gen.Int[0, 39], Gen.Int[0, 39]).Array[0, 300],
            Gen.OneOf(Gen.Const(1L), Gen.Const(1L << 40)))
        .Select((points, edges, scale) =>
        {
            var g = new GeometricGraph(dimension, decimals: 0);
            foreach (var p in points.DistinctBy(p => string.Join(",", p)))
            {
                g.AddVertex([.. p.Select(x => x * (decimal)scale)]);
            }

            foreach (var (u, v) in edges)
            {
                if (u < g.VertexCount && v < g.VertexCount)
                {
                    TryAddEdge(g, u, v);
                }
            }

            return g;
        });

    /// <summary>
    /// Vertex 0 at the origin with 20 to 80 neighbors at random points of [−1000, 1000]^d, and
    /// up to 20 more vertices as beacons. Points and edges the graph rejects are skipped.
    /// </summary>
    private static Gen<GeometricGraph> HubGen(int dimension) =>
        Gen.Select(Gen.Int[-1000, 1000].Array[dimension].Array[20, 80], Gen.Int[-1000, 1000].Array[dimension].Array[1, 20])
        .Select((neighbors, beacons) =>
        {
            var g = new GeometricGraph(dimension, decimals: 0);
            g.AddVertex(new decimal[dimension]);
            foreach (var p in neighbors.Concat(beacons))
            {
                try
                {
                    g.AddVertex([.. p.Select(x => (decimal)x)]);
                }
                catch (GraphValidationException)
                {
                }
            }

            for (var v = 1; v < g.VertexCount; v++)
            {
                if (v <= neighbors.Length)
                {
                    TryAddEdge(g, 0, v);
                }
            }

            return g;
        });

    private static void TryAddEdge(GeometricGraph g, int u, int v)
    {
        try
        {
            g.AddEdge(u, v);
        }
        catch (GraphValidationException)
        {
        }
    }

    /// <summary>Up to 20 distinct points of a 9×9 grid, scaled by 1 or 2^40, and up to 80 random edges; edges the graph rejects are skipped.</summary>
    private static Gen<GeometricGraph> GraphGen() =>
        Gen.Select(
            Gen.Int[-4, 4].Array[2].Array[1, 20],
            Gen.Select(Gen.Int[0, 19], Gen.Int[0, 19]).Array[0, 80],
            Gen.OneOf(Gen.Const(1L), Gen.Const(1L << 40)))
        .Select((points, edges, scale) =>
        {
            var g = new GeometricGraph(dimension: 2, decimals: 0);
            foreach (var p in points.DistinctBy(p => (p[0], p[1])))
            {
                g.AddVertex(p[0] * (decimal)scale, p[1] * (decimal)scale);
            }

            foreach (var (u, v) in edges)
            {
                if (u < g.VertexCount && v < g.VertexCount)
                {
                    try
                    {
                        g.AddEdge(u, v);
                    }
                    catch (GraphValidationException)
                    {
                    }
                }
            }

            return g;
        });
}
