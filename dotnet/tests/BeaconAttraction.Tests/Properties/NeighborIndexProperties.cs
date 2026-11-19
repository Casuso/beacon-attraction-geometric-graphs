using System.Numerics;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Every index gives the same steps (MODEL.md §7). Random 2D graphs on a small grid, with
/// many edges per vertex (ties and right angles are frequent), at two scales: 1, where
/// queries run in Int128, and 2^40, where they run in BigInteger (scaling changes no
/// predicate result, MODEL.md §8.1).
/// </summary>
public class NeighborIndexProperties
{
    private const long Iterations = 300;

    /// <summary>
    /// The frozen copy's circular index against the mutable graph's linear scan (neighbors in
    /// insertion order), for every beacon and vertex.
    /// </summary>
    [Fact]
    public void CircularIndex_GivesTheSameStepsAsTheLinearScan()
    {
        GraphGen().Sample(g =>
        {
            IGraphView linear = g;
            IGraphView circular = g.ToFrozen();
            Assert.IsType<CircularIndex>(circular.NeighborIndex);
            for (var b = 0; b < g.VertexCount; b++)
            {
                var expected = linear.NeighborIndex.CreateSearch<BigInteger>(b);
                var actual = circular.NeighborIndex.CreateSearch<BigInteger>(b);
                var actualInt128 = circular.QueryArithmetic == ArithmeticPath.Int128
                    ? circular.NeighborIndex.CreateSearch<Int128>(b)
                    : null;
                for (var u = 0; u < g.VertexCount; u++)
                {
                    var step = expected.Steepest(u);
                    Assert.Equal(step, actual.Steepest(u));
                    if (actualInt128 is not null)
                    {
                        Assert.Equal(step, actualInt128.Steepest(u));
                    }
                }
            }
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
                    var (uvX, uvY) = Direction(f, u, neighbors[i - 1]);
                    var (uwX, uwY) = Direction(f, u, neighbors[i]);
                    Assert.True(Predicates.AngularOrder(uvX, uvY, uwX, uwY) < 0);
                }
            }
        }, iter: Iterations);
    }

    /// <summary>The direction <c>uv = v − u</c>.</summary>
    private static (BigInteger X, BigInteger Y) Direction(FrozenGeometricGraph f, int u, int v)
    {
        var pu = ((IGraphView)f).ScaledCoordinates(u);
        var pv = ((IGraphView)f).ScaledCoordinates(v);
        return ((BigInteger)(pv[0] - pu[0]), (BigInteger)(pv[1] - pu[1]));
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
