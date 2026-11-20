using BeaconAttraction.Indexes;

namespace BeaconAttraction.Tests.Unit;

public class NeighborIndexTests
{
    /// <summary>
    /// MODEL.md §7 example: <c>u = (0, 0)</c> with neighbors (3, 0), (2, 2), (0, 2), (−2, 1).
    /// With <c>b = (4, 3)</c>, <c>ub</c> falls between (3, 0) and (2, 2), and (2, 2) is steeper.
    /// With <c>b = (4, −1)</c>, <c>ub</c> is after every neighbor, so the order wraps around:
    /// (−2, 1) and (3, 0), and only (3, 0) descends.
    /// </summary>
    [Theory]
    [InlineData(4, 3, 2)]
    [InlineData(4, -1, 1)]
    public void CircularSearch_FindsTheSteepestNeighborOfTheExample(int bx, int by, int steepest)
    {
        var f = new FrozenGeometricGraph(Example(bx, by), scanDegree: 0);   // searched, not scanned
        var search = ((IGraphView)f).NeighborIndex.CreateSearch<Int128>(5);

        Assert.Equal(new Step(StepKind.Moves, steepest), search.Steepest(0));
    }

    [Fact]
    public void ToFrozen_SortsTheNeighborsInAngularOrder()
    {
        var g = Example(4, 3);
        var f = g.ToFrozen();

        Assert.Equal([3, 1, 4, 2], g.Neighbors(0));   // insertion order
        Assert.Equal([1, 2, 3, 4], f.Neighbors(0));   // (3, 0), (2, 2), (0, 2), (−2, 1)
        Assert.IsType<CircularIndex>(((IGraphView)f).NeighborIndex);
    }

    /// <summary>The measured scan degree (docs/API.md): up to 4 neighbors, the scan is faster.</summary>
    [Fact]
    public void ToFrozen_ScansUpToFourNeighbors_In2D()
    {
        var index = Assert.IsType<CircularIndex>(((IGraphView)Example(4, 3).ToFrozen()).NeighborIndex);

        Assert.Equal(4, index.ScanDegree);
    }

    [Fact]
    public void ToFrozen_UsesTheLinearScan_In1D()
    {
        var g = new GeometricGraph(dimension: 1, decimals: 0);
        g.AddVertex(0);
        g.AddVertex(2);
        g.AddEdge(0, 1);

        Assert.IsType<LinearIndex>(((IGraphView)g.ToFrozen()).NeighborIndex);
    }

    /// <summary>
    /// With one neighbor the two candidates are the same vertex: it is considered twice and
    /// must not tie with itself. Without neighbors there is no descent.
    /// </summary>
    [Fact]
    public void CircularSearch_HandlesOneNeighborAndNone()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(1, 0);
        g.AddVertex(5, 5);
        g.AddEdge(0, 1);
        var search = ((IGraphView)new FrozenGeometricGraph(g, scanDegree: 0)).NeighborIndex.CreateSearch<Int128>(1);

        Assert.Equal(new Step(StepKind.Moves, 1), search.Steepest(0));
        Assert.Equal(Step.Of(StepKind.NoDescent), search.Steepest(2));
        Assert.Equal(Step.Of(StepKind.AtBeacon), search.Steepest(1));
    }

    /// <summary>The example's vertex 0 and its neighbors 1–4, added in scrambled order, and the beacon as vertex 5.</summary>
    private static GeometricGraph Example(int bx, int by)
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(3, 0);
        g.AddVertex(2, 2);
        g.AddVertex(0, 2);
        g.AddVertex(-2, 1);
        g.AddVertex(bx, by);
        g.AddEdge(0, 3);
        g.AddEdge(0, 1);
        g.AddEdge(0, 4);
        g.AddEdge(0, 2);
        return g;
    }
}
