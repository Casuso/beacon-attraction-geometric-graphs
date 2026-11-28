using BeaconAttraction.Indexes;

namespace BeaconAttraction.Tests.Unit.Indexes;

/// <summary>The cone k-d tree (MODEL.md §7) on small 3D examples.</summary>
public class KDTreeIndexTests
{
    /// <summary>
    /// From 3D on, with the measured defaults (docs/CSHARP-API.md): a vertex with at most
    /// <c>d·(d + 1)</c> neighbors is scanned, and leaves hold 4 neighbors in 3D, 8 above.
    /// </summary>
    [Theory]
    [InlineData(3, 12, 4)]
    [InlineData(4, 20, 8)]
    [InlineData(5, 30, 8)]
    [InlineData(6, 42, 8)]
    public void ToFrozen_UsesTheConeKDTree_FromThreeDimensions(int dimension, int scanOutDegree, int leafSize)
    {
        var g = new GeometricGraph(dimension, decimals: 0);
        g.AddVertex(new decimal[dimension]);
        g.AddVertex([.. Enumerable.Range(1, dimension).Select(x => (decimal)x)]);
        g.AddEdge(0, 1);

        var index = Index(g.ToFrozen());

        Assert.Equal(scanOutDegree, index.ScanOutDegree);
        Assert.Equal(leafSize, index.LeafSize);
    }

    /// <summary>
    /// The research note's example: <c>u = (0, 0, 0)</c> with neighbors (2, 0, 0), (0, 3, 0),
    /// (0, 0, 1), (1, 1, 1), (−1, 0, 0), and <c>b = (4, 3, 2)</c>. (1, 1, 1) is the steepest,
    /// and P3 gives <c>n = 9 ≥ m = 3</c>, so the step reaches it. Searched with leaves of 1 and
    /// of 8 (a single leaf per face), and scanned with the defaults.
    /// </summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 8)]
    [InlineData(null, null)]
    public void Search_FindsTheSteepestNeighborOfTheExample(int? scanOutDegree, int? leafSize)
    {
        var g = new GeometricGraph(dimension: 3, decimals: 0);
        g.AddVertex(0, 0, 0);
        g.AddVertex(2, 0, 0);
        g.AddVertex(0, 3, 0);
        g.AddVertex(0, 0, 1);
        g.AddVertex(1, 1, 1);
        g.AddVertex(-1, 0, 0);
        g.AddVertex(4, 3, 2);
        for (var v = 1; v <= 5; v++)
        {
            g.AddEdge(0, v);
        }

        var search = Index(new FrozenGeometricGraph(new FrozenGraph(g.Engine, scanOutDegree, leafSize))).CreateSearch<Int128>(6);

        Assert.Equal(new Step(StepKind.Moves, 4), search.Steepest(0));
    }

    /// <summary>
    /// The six axis directions with <c>b = (2, 2, −1)</c>: (1, 0, 0) and (0, 1, 0) are both at
    /// cosine 2/3, on faces (x, +) and (y, +). The face of <c>ub</c> is (x, +) (x and y tie), so
    /// face (y, +) must not be ruled out: its bounding half-space <c>y − x ≥ 0</c> holds
    /// <c>ub</c> on its plane.
    /// </summary>
    [Fact]
    public void Search_FindsATieAcrossFaces()
    {
        var g = new GeometricGraph(dimension: 3, decimals: 0);
        g.AddVertex(0, 0, 0);
        g.AddVertex(1, 0, 0);
        g.AddVertex(0, 1, 0);
        g.AddVertex(0, 0, 1);
        g.AddVertex(-1, 0, 0);
        g.AddVertex(0, -1, 0);
        g.AddVertex(0, 0, -1);
        g.AddVertex(2, 2, -1);
        for (var v = 1; v <= 6; v++)
        {
            g.AddEdge(0, v);
        }

        var search = Index(new FrozenGeometricGraph(new FrozenGraph(g.Engine, scanOutDegree: 0, leafSize: 1))).CreateSearch<Int128>(7);

        Assert.Equal(Step.Of(StepKind.Tie), search.Steepest(0));
    }

    /// <summary>
    /// The 26 neighbors of a cube, (x, y, z) in {−1, 0, 1}³ except the origin. Ties go to the
    /// lowest axis, so face (x, +) gets the 9 with x = 1, face (y, +) the 3 with x = 0 and
    /// y = 1, face (z, +) only (0, 0, 1), and the same for the negative faces.
    /// </summary>
    [Fact]
    public void Build_GroupsTheNeighborsByFace()
    {
        var g = new GeometricGraph(dimension: 3, decimals: 0);
        g.AddVertex(0, 0, 0);
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    if (x != 0 || y != 0 || z != 0)
                    {
                        g.AddEdge(0, g.AddVertex(x, y, z));
                    }
                }
            }
        }

        var index = Index(g.ToFrozen());

        Assert.Equal([0, 9, 18, 21, 24, 25, 26], index.FaceStarts(0).ToArray());
    }

    /// <summary>A vertex with at most the scan out-degree (12 in 3D) has no tree: its neighbors keep the source's order.</summary>
    [Fact]
    public void Build_LeavesScannedVerticesAsTheyAre()
    {
        var g = new GeometricGraph(dimension: 3, decimals: 0);
        g.AddVertex(0, 0, 0);
        g.AddVertex(0, 0, -1);
        g.AddVertex(1, 0, 0);
        g.AddVertex(0, 1, 0);
        g.AddEdge(0, 2);
        g.AddEdge(0, 1);
        g.AddEdge(0, 3);

        var f = g.ToFrozen();

        Assert.Equal([2, 1, 3], f.Neighbors(0));
        Assert.Equal(new int[7], Index(f).FaceStarts(0).ToArray());
    }

    [Fact]
    public void Search_HandlesTheBeaconAndAVertexWithoutNeighbors()
    {
        var g = new GeometricGraph(dimension: 3, decimals: 0);
        g.AddVertex(0, 0, 0);
        g.AddVertex(5, 5, 5);
        var search = Index(new FrozenGeometricGraph(new FrozenGraph(g.Engine, scanOutDegree: 0, leafSize: 1))).CreateSearch<Int128>(1);

        Assert.Equal(Step.Of(StepKind.NoDescent), search.Steepest(0));
        Assert.Equal(Step.Of(StepKind.AtBeacon), search.Steepest(1));
    }

    private static KDTreeIndex Index(FrozenGeometricGraph f) => Assert.IsType<KDTreeIndex>(f.Engine.NeighborIndex);
}
