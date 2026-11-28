namespace BeaconAttraction.Tests.Unit.Attraction;

/// <summary>The MODEL.md §6 example and the details of the result API.</summary>
public class AttractionTests
{
    private static readonly BeaconEnd _beacon0 = new(0);
    private static readonly DeadPointEnd _deadPoint34 = new(new Segment(3, 4), [0m, 4m]);
    private static readonly DeadVertexEnd _dead6 = new(6, StuckReason.NoDescent);

    [Fact]
    public void Paths_AreInTravelOrder_ThenTheEnd()
    {
        var g = ThreeEnds();

        AssertPath(g.AttractionPath(0, 0), [0], _beacon0);
        AssertPath(g.AttractionPath(0, 2), [2, 1, 0], _beacon0);
        AssertPath(g.AttractionPath(0, 5), [5, 3], _deadPoint34);   // 3 slides into {3, 4}
        AssertPath(g.AttractionPath(0, 4), [4], _deadPoint34);
        AssertPath(g.AttractionPath(0, 6), [6], _dead6);
        AssertPath(g.AttractionPath(0, 7), [7, 6], _dead6);
        Assert.Equal(0, g.AttractionPath(0, 5).Beacon);
    }

    [Fact]
    public void DeadPointEnd_HasItsSegmentAndPoint()
    {
        var end = Assert.IsType<DeadPointEnd>(ThreeEnds().AttractionPath(0, 5).End);

        Assert.Equal(new Segment(3, 4), end.Segment);
        Assert.Equal([0m, 4m], end.Point);
    }

    /// <summary>Ends are records: equal by value (a dead point by its segment alone), and printed readably.</summary>
    [Fact]
    public void Ends_CompareByValue_AndPrintReadably()
    {
        Assert.Equal(new BeaconEnd(0), _beacon0);
        Assert.NotEqual<AttractionEnd>(new BeaconEnd(0), new DeadVertexEnd(0, StuckReason.Tie));
        Assert.Equal(new DeadPointEnd(new Segment(3, 4), [1m, 2m]), _deadPoint34);   // identified by its segment
        Assert.NotEqual(new DeadPointEnd(new Segment(3, 5), [0m, 4m]), _deadPoint34);
        Assert.Equal(_deadPoint34.GetHashCode(), new DeadPointEnd(new Segment(3, 4), []).GetHashCode());

        Assert.Equal("BeaconEnd { Vertex = 0 }", _beacon0.ToString());
        Assert.Equal("DeadVertexEnd { Vertex = 6, Reason = NoDescent }", _dead6.ToString());
        Assert.Equal("DeadPointEnd { Segment = {3, 4}, Point = [0, 4] }", _deadPoint34.ToString());
    }

    /// <summary>MODEL.md §6: the beacon's end first, then by their tree's smallest vertex (3, then 6).</summary>
    [Fact]
    public void Forest_HasEveryVertexsNextAndEnd_EndsInOrder()
    {
        var f = ThreeEnds().AttractionForest(0);

        Assert.Equal(0, f.Beacon);
        Assert.Equal<AttractionEnd>([_beacon0, _deadPoint34, _dead6], f.Ends);
        Assert.Equal([-1, 0, 1, -1, -1, 3, -1, 6], f.Nexts);
        Assert.Equal<AttractionEnd>(
            [_beacon0, _beacon0, _beacon0, _deadPoint34, _deadPoint34, _deadPoint34, _dead6, _dead6],
            Enumerable.Range(0, 8).Select(f.EndOf));
    }

    [Fact]
    public void Forest_BuildTree_GivesTheTreeOfTheVertex()
    {
        var g = ThreeEnds();
        var f = g.AttractionForest(0);

        AssertTree(f.BuildTree(5), _deadPoint34, [3, 4, 5], [-1, -1, 3]);
        AssertTree(f.BuildTree(0), _beacon0, [0, 1, 2], [-1, 0, 1]);
        AssertTree(f.BuildTree(7), _dead6, [6, 7], [-1, 6]);
        Assert.NotSame(f.BuildTree(5), f.BuildTree(5));   // built on each call, not stored
        Assert.Equal(Describe(g.AttractionTree(0, 5)), Describe(f.BuildTree(5)));
    }

    [Fact]
    public void Tree_FindsAVertexsNext_AndWhetherItContainsIt()
    {
        var t = ThreeEnds().AttractionTree(0, 5);

        Assert.Equal(3, t.Next(5));
        Assert.Equal(-1, t.Next(3));   // 3 slides into the dead point: its path ends there
        Assert.True(t.Contains(4));
        Assert.False(t.Contains(0));
        Assert.Throws<ArgumentException>(() => t.Next(0));
    }

    /// <summary>The top-down walk of docs/CSHARP-API.md: group the vertices by their next vertex.</summary>
    [Fact]
    public void Tree_WalksTopDown_WithALookupOfChildren()
    {
        var t = ThreeEnds().AttractionTree(0, 5);
        var children = t.Vertices.Zip(t.Nexts).ToLookup(p => p.Second, p => p.First);

        Assert.Equal([3, 4], children[-1]);   // directly under the dead point
        Assert.Equal([5], children[3]);
        Assert.Empty(children[5]);
    }

    [Fact]
    public void AttractionBeaconTree_EqualsTheBeaconsTreeInTheForest()
    {
        var g = ThreeEnds();

        Assert.Equal(Describe(g.AttractionForest(0).BuildTree(0)), Describe(g.AttractionBeaconTree(0)));
        AssertTree(g.AttractionBeaconTree(0), _beacon0, [0, 1, 2], [-1, 0, 1]);
    }

    [Fact]
    public void AttractionTree_IsTheTreeOfTheVertex_ForEachKindOfEnd()
    {
        var g = ThreeEnds();

        // A beacon end: the tree of 2 is the beacon's tree.
        AssertTree(g.AttractionTree(0, 2), _beacon0, [0, 1, 2], [-1, 0, 1]);
        Assert.Equal(Describe(g.AttractionBeaconTree(0)), Describe(g.AttractionTree(0, 0)));

        // A dead point: from 5 (behind 3) and from 4 (sliding in directly), the same tree.
        AssertTree(g.AttractionTree(0, 5), _deadPoint34, [3, 4, 5], [-1, -1, 3]);
        Assert.Equal(Describe(g.AttractionTree(0, 5)), Describe(g.AttractionTree(0, 4)));

        // A dead vertex: from 7 and from 6 itself.
        AssertTree(g.AttractionTree(0, 7), _dead6, [6, 7], [-1, 6]);
        AssertTree(g.AttractionTree(0, 6), _dead6, [6, 7], [-1, 6]);
    }

    [Fact]
    public void Tie_StopsTheVertex()
    {
        // Explainer example 2: from vertex 0, the edges to 2 and 3 are equally steep toward 1.
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(3, 1);
        g.AddVertex(3, -1);
        g.AddEdge(0, 2);
        g.AddEdge(0, 3);
        g.AddEdge(2, 1);
        g.AddEdge(3, 1);

        AssertPath(g.AttractionPath(1, 0), [0], new DeadVertexEnd(0, StuckReason.Tie));
    }

    [Fact]
    public void RightAngle_ReachesTheVertex()
    {
        // R9 with decimals: ∠(0,1,2) = 90° exactly, so vertex 0 reaches 1 and then the beacon 2.
        var g = new GeometricGraph(dimension: 2, decimals: 1);
        g.AddVertex(0m, 0m);
        g.AddVertex(0.1m, 0.2m);
        g.AddVertex(0.3m, 0.1m);
        g.AddEdge(0, 1);
        g.AddEdge(1, 2);

        AssertPath(g.AttractionPath(2, 0), [0, 1, 2], new BeaconEnd(2));
    }

    [Fact]
    public void ReferenceMode_GivesTheSameResults()
    {
        var g = ThreeEnds();
        var fast = g.AttractionForest(0);
        g.Engine.ReferenceMode = true;
        var reference = g.AttractionForest(0);

        Assert.Equal(fast.Ends, reference.Ends);
        Assert.Equal(fast.Nexts, reference.Nexts);
    }

    [Fact]
    public void UnknownVertex_Throws()
    {
        var g = ThreeEnds();
        var f = g.AttractionForest(0);

        Assert.Throws<ArgumentOutOfRangeException>(() => g.AttractionForest(8));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.AttractionPath(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.EndOf(8));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.BuildTree(-1));
    }

    private static void AssertPath(AttractionPath path, int[] vertices, AttractionEnd end)
    {
        Assert.Equal(vertices, path.Vertices);
        Assert.Equal(end, path.End);
    }

    private static void AssertTree(AttractionTree tree, AttractionEnd end, int[] vertices, int[] nexts)
    {
        Assert.Equal(end, tree.End);
        Assert.Equal(vertices, tree.Vertices);
        Assert.Equal(nexts, tree.Nexts);
    }

    private static string Describe(AttractionTree tree) => Properties.TreeText.Describe(tree);

    /// <summary>MODEL.md §6: beacon 0 attracts 1 and 2; 3 and 4 slide into (0,4); 7 ends at 6.</summary>
    private static GeometricGraph ThreeEnds()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        foreach (var (x, y) in new[] { (0, 0), (2, 0), (4, 1), (-2, 4), (2, 4), (-4, 6), (6, -4), (8, -2) })
        {
            g.AddVertex(x, y);
        }

        foreach (var (u, v) in new[] { (0, 1), (1, 2), (3, 4), (5, 3), (6, 7) })
        {
            g.AddEdge(u, v);
        }

        return g;
    }
}
