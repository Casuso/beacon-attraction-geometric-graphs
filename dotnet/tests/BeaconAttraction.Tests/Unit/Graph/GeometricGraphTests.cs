using System.Globalization;

namespace BeaconAttraction.Tests.Unit.Graph;

public class GeometricGraphTests
{
    [Fact]
    public void Vertices_GetContiguousIds_AndKeepTheirCoordinates()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 2);

        Assert.Equal(0, g.AddVertex(0.25m, 1.5m));
        Assert.Equal(1, g.AddVertex(3, -1));                      // int converts implicitly
        Assert.Equal(2, g.AddVertex(2, 0.5m));
        Assert.Equal(3, g.AddVertex((decimal)0.1f, (decimal)0.2f)); // float: the caller converts (7 digits)
        Assert.Equal(4, g.AddVertex(5_000_000_000L, -7L));        // long converts implicitly
        Assert.Equal(5, g.AddVertex((decimal)(0.1 + 0.2), 0));    // double: 0.30000000000000004 → 0.3 (15 digits)

        Assert.Equal([0.25m, 1.5m], g.Coordinates(0));
        Assert.Equal([3m, -1m], g.Coordinates(1));
        Assert.Equal([2m, 0.5m], g.Coordinates(2));
        Assert.Equal([0.1m, 0.2m], g.Coordinates(3));
        Assert.Equal([5_000_000_000m, -7m], g.Coordinates(4));
        Assert.Equal([0.3m, 0m], g.Coordinates(5));
        Assert.Equal("0.1", g.Coordinates(3)[0].ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Edges_AreUndirected_AndListedSmallerIdFirst()
    {
        var g = Triangle();

        Assert.True(g.HasEdge(2, 0));
        Assert.True(g.HasEdge(0, 2));
        Assert.Equal(3, g.EdgeCount);
        Assert.Equal([new Edge(0, 1), new Edge(0, 2), new Edge(1, 2)], g.Edges.OrderBy(e => e.U).ThenBy(e => e.V));
        Assert.All(g.Edges, e => Assert.True(e.U < e.V));
    }

    [Fact]
    public void RemoveEdge_ReturnsFalseWhenMissing()
    {
        var g = Triangle();

        Assert.True(g.RemoveEdge(2, 1));
        Assert.False(g.RemoveEdge(1, 2));
        Assert.False(g.HasEdge(1, 2));
        Assert.Equal(2, g.EdgeCount);
        Assert.Equal([2], g.Neighbors(0).Where(n => n != 1));
        Assert.Equal([0], g.Neighbors(1));
    }

    [Fact]
    public void AddEdge_ReturnsFalseWhenItAlreadyExists()
    {
        var g = Triangle();
        var version = g.Engine.Version;

        Assert.False(g.AddEdge(1, 0));
        Assert.False(g.AddEdge(0, 1));
        Assert.Equal(3, g.EdgeCount);
        Assert.Equal(version, g.Engine.Version);
        Assert.True(g.RemoveEdge(0, 1));
        Assert.True(g.AddEdge(1, 0));
    }

    /// <summary>A rejected edge named larger id first is reported by its segment, smaller id first.</summary>
    [Fact]
    public void AddEdge_LargerIdFirst_ReportsItsSegment()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(2, 0);
        g.AddVertex(4, 0);

        var e = Assert.Throws<GraphValidationException>(() => g.AddEdge(2, 0));

        var inside = Assert.IsType<VertexInsideSegment>(Assert.Single(e.Violations));
        Assert.Equal(1, inside.Vertex);
        Assert.Equal((0, 2), (inside.Segment.U, inside.Segment.V));
    }

    [Fact]
    public void UsageErrors_ThrowStandardExceptions()
    {
        var g = Triangle();

        Assert.Throws<ArgumentOutOfRangeException>(() => g.AddEdge(0, 7));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.Coordinates(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.MoveVertex(3, 1, 1));
        Assert.Throws<ArgumentException>(() => g.AddVertex(1, 2, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeometricGraph(0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeometricGraph(2, 29));
    }

    [Fact]
    public void CoordinateOutOfRange_IsAViolation()
    {
        var g = new GeometricGraph(dimension: 1, decimals: 28);

        var e = Assert.Throws<GraphValidationException>(() => g.AddVertex(10_000_000_000m));

        Assert.Equal([new CoordinateOutOfRange(0)], e.Violations);
        Assert.Equal(0, g.VertexCount);
    }

    [Fact]
    public void RejectedOperation_LeavesTheGraphUnchanged()
    {
        var g = Triangle();
        var version = g.Engine.Version;

        var e = Assert.Throws<GraphValidationException>(() => g.MoveVertex(2, 2, 0));   // onto edge 0–1

        Assert.Equal([new VertexInsideSegment(2, new Segment(0, 1))], e.Violations);
        Assert.Equal([2m, 3m], g.Coordinates(2));
        Assert.Equal(version, g.Engine.Version);
    }

    [Fact]
    public void AcceptedOperations_ChangeTheVersion()
    {
        var g = Triangle();
        var version = g.Engine.Version;

        g.MoveVertex(2, 2, 5);
        g.RemoveEdge(0, 1);
        g.AddEdge(0, 1);

        Assert.Equal(version + 3, g.Engine.Version);
    }

    [Fact]
    public void WithoutValidation_GeometricChecksAreSkipped_OthersRemain()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 1, validate: false);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddEdge(0, 1);

        g.AddVertex(2, 0);    // inside edge 0–1: not checked
        g.AddVertex(0, 0);    // coincides with vertex 0: not checked

        Assert.Equal(4, g.VertexCount);
        Assert.Equal([new PrecisionExceeded(4)], Assert.Throws<GraphValidationException>(() => g.AddVertex(0.25m, 0)).Violations);
        Assert.Equal([new SelfLoop(1)], Assert.Throws<GraphValidationException>(() => g.AddEdge(1, 1)).Violations);
        Assert.False(g.AddEdge(1, 0));    // existing edges are always detected
    }

    [Fact]
    public void MoveVertex_FreesItsOldPosition_AndTakesTheNewOne()
    {
        var g = Triangle();

        g.MoveVertex(2, 2, 5);

        Assert.Equal(3, g.AddVertex(2, 3));    // the old position is free
        var e = Assert.Throws<GraphValidationException>(() => g.AddVertex(2, 5));
        Assert.Equal([new CoincidentVertices(2, 4)], e.Violations);
    }

    [Fact]
    public void AddEdge_FindsAVertexThatMovedOffTheLattice()
    {
        // Every coordinate is even, until vertex 2 moves to (1,1): then (0,0)–(2,2) passes
        // through it (MODEL.md §2, "A coarser lattice").
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(2, 2);
        g.AddVertex(4, 0);

        g.MoveVertex(2, 1, 1);

        var e = Assert.Throws<GraphValidationException>(() => g.AddEdge(0, 1));
        Assert.Equal([new VertexInsideSegment(2, new Segment(0, 1))], e.Violations);
    }

    [Fact]
    public void RemoveEdge_TheEdgesLeftAreStillChecked()
    {
        // The corners of a square, with its bottom, top and left sides.
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(0, 4);
        g.AddVertex(4, 4);
        g.AddEdge(0, 1);
        g.AddEdge(2, 3);
        g.AddEdge(0, 2);

        g.RemoveEdge(0, 1);    // the bottom side: the left side takes its place in the validator's list

        Assert.Equal(4, g.AddVertex(2, 0));    // inside the removed side
        var left = Assert.Throws<GraphValidationException>(() => g.AddVertex(0, 2));
        Assert.Equal([new VertexInsideSegment(5, new Segment(0, 2))], left.Violations);

        g.RemoveEdge(2, 0);    // the left side, from its new place; the top side takes it

        Assert.Equal(5, g.AddVertex(0, 2));
        var top = Assert.Throws<GraphValidationException>(() => g.AddVertex(2, 4));
        Assert.Equal([new VertexInsideSegment(6, new Segment(2, 3))], top.Violations);
    }

    [Fact]
    public void MoveVertex_ToItsOwnPosition_IsAccepted()
    {
        var g = Triangle();

        g.MoveVertex(2, 2, 3);

        Assert.Equal([2m, 3m], g.Coordinates(2));
    }

    [Fact]
    public void ValidationMessage_ListsTheViolations()
    {
        var g = Triangle();

        var e = Assert.Throws<GraphValidationException>(() => g.AddVertex(0, 0));

        Assert.Contains("CoincidentVertices", e.Message, StringComparison.Ordinal);
    }

    private static GeometricGraph Triangle()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(2, 3);
        g.AddEdge(0, 1);
        g.AddEdge(1, 2);
        g.AddEdge(2, 0);
        return g;
    }
}
