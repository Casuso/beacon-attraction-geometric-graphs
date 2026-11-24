namespace BeaconAttraction.Tests.Unit.Attraction;

/// <summary>Attraction and kernels on small directed graphs, checked by hand.</summary>
public class DirectedAttractionTests
{
    [Fact]
    public void BeaconsTheArcsLeadTo_AttractEverything()
    {
        var g = OneWayStreet();

        Assert.Equal([0, 1, 2], g.AttractionBeaconTree(1).Vertices);
        Assert.Equal([0, 1, 2], g.AttractionBeaconTree(2).Vertices);
        Assert.Equal([0, 1, 2], g.AttractionPath(2, 0).Vertices);
    }

    /// <summary>
    /// Vertex 1 is joined to beacon 0, but only by an arc into 1, and its own arc points away
    /// from 0: it does not move. Only the vertices with an arc into the beacon are sure to be
    /// attracted (R8, for arcs).
    /// </summary>
    [Fact]
    public void ArcIntoAVertex_DoesNotMoveIt()
    {
        var g = OneWayStreet();

        Assert.Equal([0], g.AttractionBeaconTree(0).Vertices);
        var stuck = new DeadVertexEnd(1, StuckReason.NoDescent);
        Assert.Equal([1], g.AttractionPath(0, 1).Vertices);
        Assert.Equal(stuck, g.AttractionPath(0, 1).End);
        Assert.Equal([2, 1], g.AttractionPath(0, 2).Vertices);
        Assert.Equal(stuck, g.AttractionPath(0, 2).End);
        Assert.Equal([1, 2], g.AttractionTree(0, 2).Vertices);
    }

    [Fact]
    public void Kernel_IsInThePartNoArcLeaves()
    {
        var g = OneWayStreet();

        Assert.Equal([1, 2], g.Kernel());
        Assert.Equal([false, true, true], Enumerable.Range(0, 3).Select(b => g.IsInKernel(b)));
        Assert.Equal([1, 2], g.ComponentKernel(0));
        Assert.True(g.IsInComponentKernel(2));
        Assert.False(g.IsInComponentKernel(0));
    }

    [Fact]
    public void SingleArc_ItsHeadIsTheKernel()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(3, 1);
        g.AddArc(0, 1);

        Assert.Equal([1], g.Kernel());
        Assert.Equal([0, 1], g.AttractionBeaconTree(1).Vertices);
        Assert.Equal([0], g.AttractionBeaconTree(0).Vertices);
    }

    /// <summary>
    /// Vertices 0 (0,0) and 1 (4,1) and beacon 2 (1,0): along the segment 0–1, each endpoint
    /// stops at the dead point (16/17, 4/17). With both arcs they share it; with only 0→1,
    /// vertex 1 has no arc and stays.
    /// </summary>
    [Fact]
    public void DeadPoint_IsSharedByOppositeArcs()
    {
        var both = DeadPointGraph(twoWay: true).AttractionForest(2);
        var dead = Assert.IsType<DeadPointEnd>(both.EndOf(0));
        Assert.Equal(new Segment(0, 1), dead.Segment);
        Assert.Equal(dead, both.EndOf(1));
        Assert.Equal([0, 1], both.BuildTree(0).Vertices);
        Assert.Equal([-1, -1], both.BuildTree(0).Nexts);

        var oneWay = DeadPointGraph(twoWay: false).AttractionForest(2);
        var stuck = new DeadVertexEnd(1, StuckReason.NoDescent);
        Assert.Equal([new BeaconEnd(2), dead, stuck], oneWay.Ends);
        Assert.Equal([0], oneWay.BuildTree(0).Vertices);
    }

    /// <summary>
    /// Vertex 1 (2,1) sends an arc to each of 0 (0,0) and 2 (4,0), which send none: two parts
    /// that no arc leaves, so no vertex is reached from every vertex.
    /// </summary>
    [Fact]
    public void Kernel_IsEmpty_WhenTwoPartsHaveNoArcLeaving()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(2, 1);
        g.AddVertex(4, 0);
        g.AddArc(1, 0);
        g.AddArc(1, 2);

        Assert.Empty(g.Kernel());
        Assert.Empty(g.ComponentKernel(1));
        Assert.All(Enumerable.Range(0, 3), b => Assert.False(g.IsInKernel(b)));
        Assert.All(Enumerable.Range(0, 3), b => Assert.False(g.IsInComponentKernel(b)));
    }

    /// <summary>
    /// Two weakly connected components: the arc 0→1, and an acute triangle with both arcs on
    /// each side, whose every vertex attracts it.
    /// </summary>
    [Fact]
    public void ComponentKernels_AreOfWeaklyConnectedComponents()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(3, 1);
        g.AddVertex(10, 0);
        g.AddVertex(14, 0);
        g.AddVertex(12, 3);
        g.AddArc(0, 1);
        foreach (var (u, v) in new[] { (2, 3), (3, 4), (4, 2) })
        {
            g.AddArc(u, v);
            g.AddArc(v, u);
        }

        Assert.Empty(g.Kernel());
        Assert.Equal([1], g.ComponentKernel(0));
        Assert.Equal([1], g.ComponentKernel(1));
        Assert.False(g.IsInComponentKernel(0));
        Assert.True(g.IsInComponentKernel(1));
        Assert.Equal([2, 3, 4], g.ComponentKernel(3));
    }

    [Fact]
    public void EmptyAndSingleVertex()
    {
        Assert.Empty(new DirectedGeometricGraph(2, 0).Kernel());

        var one = new DirectedGeometricGraph(2, 0);
        one.AddVertex(3, 3);
        Assert.Equal([0], one.Kernel());
        Assert.True(one.IsInKernel(0));
        Assert.Equal([0], one.ComponentKernel(0));
        Assert.True(one.IsInComponentKernel(0));
    }

    /// <summary>The explainer's playground graph, as two arcs per edge, keeps its kernel {5, 8}.</summary>
    [Fact]
    public void TwoWayArcs_KeepThePlaygroundKernel()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        foreach (var (x, y) in new[] { (0, 0), (5, 1), (10, 0), (2, 5), (7, 4), (12, 5), (4, 9), (10, 9), (0, 10) })
        {
            g.AddVertex(x, y);
        }

        foreach (var (u, v) in new[] { (1, 2), (0, 3), (1, 4), (2, 5), (4, 5), (3, 4), (6, 7), (5, 7), (3, 8), (8, 6), (2, 4), (6, 5) })
        {
            g.AddEdge(u, v);
        }

        Assert.Equal([5, 8], g.Kernel());
        Assert.Equal([5, 8], g.ToDirected().Kernel());
        Assert.Equal([5, 8], g.ToDirected().ToFrozen().Kernel());
    }

    /// <summary>
    /// Three vertices on a line, 0 (0,0), 1 (4,0) and 2 (8,0), with the arcs 0→1, 1→2 and
    /// 2→1: a one-way link from 0, and a two-way link between 1 and 2.
    /// </summary>
    private static DirectedGeometricGraph OneWayStreet()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(8, 0);
        g.AddArc(0, 1);
        g.AddArc(1, 2);
        g.AddArc(2, 1);
        return g;
    }

    private static DirectedGeometricGraph DeadPointGraph(bool twoWay)
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 1);
        g.AddVertex(1, 0);
        g.AddArc(0, 1);
        if (twoWay)
        {
            g.AddArc(1, 0);
        }

        return g;
    }
}
