namespace BeaconAttraction.Tests.Unit.Graph;

public class DirectedGeometricGraphTests
{
    [Fact]
    public void Arcs_AreOneWay()
    {
        var g = OneWayTriangle();

        Assert.True(g.HasArc(0, 1));
        Assert.False(g.HasArc(1, 0));
        Assert.Equal(3, g.ArcCount);
        Assert.Equal([new Arc(0, 1), new Arc(1, 2), new Arc(2, 0)], g.Arcs.OrderBy(a => a.U));
        Assert.Equal([1], g.OutNeighbors(0));
        Assert.Equal([2], g.InNeighbors(0));
    }

    [Fact]
    public void TwoWayLink_IsTwoArcs()
    {
        var g = OneWayTriangle();

        Assert.True(g.AddArc(1, 0));    // the opposite arc is another arc

        Assert.Equal(4, g.ArcCount);
        Assert.True(g.HasArc(0, 1));
        Assert.True(g.HasArc(1, 0));
        Assert.Equal([1, 2], g.InNeighbors(0).Order());
        Assert.Equal([0, 2], g.OutNeighbors(1).Order());
    }

    [Fact]
    public void AddArc_ReturnsFalseWhenItAlreadyExists()
    {
        var g = OneWayTriangle();
        var version = g.Engine.Version;

        Assert.False(g.AddArc(0, 1));
        Assert.Equal(3, g.ArcCount);
        Assert.Equal(version, g.Engine.Version);
    }

    [Fact]
    public void RemoveArc_ReturnsFalseWhenMissing_AndKeepsTheOppositeArc()
    {
        var g = OneWayTriangle();
        g.AddArc(1, 0);

        Assert.True(g.RemoveArc(0, 1));
        Assert.False(g.RemoveArc(0, 1));
        Assert.False(g.HasArc(0, 1));
        Assert.True(g.HasArc(1, 0));
        Assert.Equal(3, g.ArcCount);
        Assert.Empty(g.InNeighbors(1));
        Assert.Equal([0, 2], g.OutNeighbors(1).Order());
    }

    [Fact]
    public void UsageErrors_ThrowStandardExceptions()
    {
        var g = OneWayTriangle();

        Assert.Throws<ArgumentOutOfRangeException>(() => g.AddArc(0, 7));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.RemoveArc(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.HasArc(0, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.OutNeighbors(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.InNeighbors(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.MoveVertex(3, 1, 1));
        Assert.Throws<ArgumentException>(() => g.AddVertex(1, 2, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DirectedGeometricGraph(0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DirectedGeometricGraph(2, 29));
        Assert.Equal([new SelfLoop(1)], Assert.Throws<GraphValidationException>(() => g.AddArc(1, 1)).Violations);
    }

    /// <summary>
    /// The arcs <c>0→1</c> and <c>1→0</c> lie on one segment: it is checked when its first arc
    /// comes, and it stays until its last arc goes.
    /// </summary>
    [Fact]
    public void OppositeArcs_ShareTheirSegment()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddArc(0, 1);
        g.AddArc(1, 0);

        var inside = Assert.Throws<GraphValidationException>(() => g.AddVertex(2, 0));
        Assert.Equal([new VertexInsideSegment(2, new Segment(0, 1))], inside.Violations);   // the segment, once

        g.RemoveArc(0, 1);    // 1→0 still lies on it
        Assert.Throws<GraphValidationException>(() => g.AddVertex(2, 0));

        g.RemoveArc(1, 0);    // the segment goes with its last arc
        Assert.Equal(2, g.AddVertex(2, 0));
        var through = Assert.Throws<GraphValidationException>(() => g.AddArc(1, 0));
        Assert.Equal([new VertexInsideSegment(2, new Segment(0, 1))], through.Violations);   // smaller id first
    }

    /// <summary>
    /// Moving a vertex checks the segments of its arcs both ways: here, the arc into vertex 0
    /// from 2 (0,4) would pass through vertex 3 (1,3) once 0 is at (2,2). With the opposite arc
    /// too, the segment is reported once.
    /// </summary>
    [Fact]
    public void MoveVertex_ChecksTheSegmentOfAnArcIntoIt()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(0, 4);
        g.AddVertex(1, 3);
        g.AddArc(0, 1);
        g.AddArc(2, 0);

        var e = Assert.Throws<GraphValidationException>(() => g.MoveVertex(0, 2, 2));
        Assert.Equal([new VertexInsideSegment(3, new Segment(0, 2))], e.Violations);

        g.AddArc(0, 2);
        var twoWay = Assert.Throws<GraphValidationException>(() => g.MoveVertex(0, 2, 2));
        Assert.Equal([new VertexInsideSegment(3, new Segment(0, 2))], twoWay.Violations);
        Assert.Equal([0m, 0m], g.Coordinates(0));
    }

    [Fact]
    public void WithoutValidation_GeometricChecksAreSkipped_OthersRemain()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 1, validate: false);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddArc(0, 1);

        g.AddVertex(2, 0);    // inside the arc 0→1: not checked

        Assert.Equal(3, g.VertexCount);
        Assert.Equal([new PrecisionExceeded(3)], Assert.Throws<GraphValidationException>(() => g.AddVertex(0.25m, 0)).Violations);
        Assert.Equal([new SelfLoop(1)], Assert.Throws<GraphValidationException>(() => g.AddArc(1, 1)).Violations);
        Assert.False(g.AddArc(0, 1));    // existing arcs are always detected
        Assert.True(g.AddArc(1, 0));
    }

    [Fact]
    public void AcceptedOperations_ChangeTheVersion()
    {
        var g = OneWayTriangle();
        var version = g.Engine.Version;

        g.MoveVertex(2, 2, 5);
        g.RemoveArc(0, 1);
        g.AddArc(1, 0);

        Assert.Equal(version + 3, g.Engine.Version);
    }

    [Fact]
    public void RemoveVertex_RemovesItsArcsBothWays_AndShiftsTheIdsAboveIt()
    {
        var d = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        d.AddVertex(0, 0);
        d.AddVertex(4, 0);
        d.AddVertex(2, 3);
        d.AddVertex(6, 4);
        d.AddArc(0, 1);
        d.AddArc(1, 0);
        d.AddArc(2, 1);
        d.AddArc(1, 3);
        d.AddArc(3, 2);
        d.AddArc(2, 0);

        d.RemoveVertex(1);

        Assert.Equal(3, d.VertexCount);
        Assert.Equal(2, d.ArcCount);
        Assert.Equal([new Arc(1, 0), new Arc(2, 1)], d.Arcs.OrderBy(a => a.U));   // were 2→0 and 3→2
        Assert.Equal([0], d.OutNeighbors(1));
        Assert.Equal([1], d.InNeighbors(0));
        Assert.True(d.AddArc(0, 1));    // the opposite of the arc 1→0: its segment exists
    }

    [Fact]
    public void ToDirected_MakesTwoArcsOfEachEdge()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 1);
        g.AddVertex(0, 0);
        g.AddVertex(0.5m, 0);
        g.AddVertex(1, 1);
        g.AddEdge(0, 1);
        g.AddEdge(1, 2);

        var d = g.ToDirected();

        Assert.Equal(2, d.Dimension);
        Assert.Equal(1, d.Decimals);
        Assert.Equal(3, d.VertexCount);
        Assert.Equal(4, d.ArcCount);
        Assert.Equal(
            [new Arc(0, 1), new Arc(1, 0), new Arc(1, 2), new Arc(2, 1)],
            d.Arcs.OrderBy(a => a.U).ThenBy(a => a.V));
        Assert.Equal([0.5m, 0m], d.Coordinates(1));
    }

    /// <summary>
    /// The copy does not follow its source, and it knows the source's positions and segments,
    /// so it keeps rejecting what the source would.
    /// </summary>
    [Fact]
    public void ToDirected_IsIndependent_AndKeepsValidating()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(2, 3);
        g.AddEdge(0, 1);
        g.AddEdge(1, 2);

        var d = g.ToDirected();
        g.RemoveEdge(0, 1);
        g.AddVertex(2, 0);

        Assert.Equal(3, d.VertexCount);
        Assert.True(d.HasArc(0, 1));
        Assert.Equal([new CoincidentVertices(0, 3)], Assert.Throws<GraphValidationException>(() => d.AddVertex(0, 0)).Violations);
        Assert.Equal([new VertexInsideSegment(3, new Segment(0, 1))], Assert.Throws<GraphValidationException>(() => d.AddVertex(2, 0)).Violations);

        d.RemoveArc(0, 1);    // 1→0 still lies on the segment
        Assert.Throws<GraphValidationException>(() => d.AddVertex(2, 0));
    }

    [Fact]
    public void ToDirected_OfAGraphWithoutValidation_HasNone()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0, validate: false);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddEdge(0, 1);

        var d = g.ToDirected();
        d.AddVertex(2, 0);    // inside the segment: not checked

        Assert.Equal(3, d.VertexCount);
    }

    /// <summary>The street: the arcs 0→1, 1→2 and 2→1 lie on two segments, which become its edges.</summary>
    [Fact]
    public void ToUndirected_MakesOneEdgeOfEachSegment()
    {
        var d = new DirectedGeometricGraph(dimension: 2, decimals: 1);
        d.AddVertex(0, 0);
        d.AddVertex(4, 0);
        d.AddVertex(8, 0);
        d.AddArc(0, 1);
        d.AddArc(1, 2);
        d.AddArc(2, 1);

        var g = d.ToUndirected();

        Assert.Equal(2, g.Dimension);
        Assert.Equal(1, g.Decimals);
        Assert.Equal(3, g.VertexCount);
        Assert.Equal(2, g.EdgeCount);
        Assert.Equal([new Edge(0, 1), new Edge(1, 2)], g.Edges.OrderBy(e => e.U));
        Assert.Equal([2, 0], g.Neighbors(1));    // its out-neighbor, then the in-neighbor with no arc back
        Assert.Equal([4m, 0m], g.Coordinates(1));
        Assert.Equal([1, 2], d.Kernel());
        Assert.Equal([0, 1, 2], g.Kernel());
    }

    /// <summary>
    /// The copy does not follow its source, and it knows the source's positions and segments,
    /// so it keeps rejecting what the source would.
    /// </summary>
    [Fact]
    public void ToUndirected_IsIndependent_AndKeepsValidating()
    {
        var d = OneWayTriangle();

        var g = d.ToUndirected();
        d.RemoveArc(0, 1);
        d.AddVertex(2, 0);

        Assert.Equal(3, g.VertexCount);
        Assert.True(g.HasEdge(0, 1));
        Assert.Equal([new CoincidentVertices(0, 3)], Assert.Throws<GraphValidationException>(() => g.AddVertex(0, 0)).Violations);
        Assert.Equal([new VertexInsideSegment(3, new Segment(0, 1))], Assert.Throws<GraphValidationException>(() => g.AddVertex(2, 0)).Violations);

        g.RemoveEdge(0, 1);    // the segment goes with its edge
        Assert.Equal(3, g.AddVertex(2, 0));
    }

    [Fact]
    public void ToUndirected_OfAGraphWithoutValidation_HasNone()
    {
        var d = new DirectedGeometricGraph(dimension: 2, decimals: 0, validate: false);
        d.AddVertex(0, 0);
        d.AddVertex(4, 0);
        d.AddArc(0, 1);

        var g = d.ToUndirected();
        g.AddVertex(2, 0);    // inside the segment: not checked

        Assert.Equal(3, g.VertexCount);
    }

    /// <summary>The triangle 0 (0,0), 1 (4,0), 2 (2,3), with the arcs 0→1, 1→2 and 2→0.</summary>
    private static DirectedGeometricGraph OneWayTriangle()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(2, 3);
        g.AddArc(0, 1);
        g.AddArc(1, 2);
        g.AddArc(2, 0);
        return g;
    }
}
