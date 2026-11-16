namespace BeaconAttraction.Tests.Unit;

/// <summary>The MODEL.md §6 example and the details of the result API.</summary>
public class AttractionTests
{
    private static readonly DeadEdgeNode _deadEdge34 = new(new Edge(3, 4), [0m, 4m]);
    private static readonly DeadVertexNode _dead6 = new(6, StuckReason.NoDescent);

    [Fact]
    public void Paths_AreReadFromTheRoot()
    {
        var g = ThreeEnds();

        Assert.Equal([new BeaconNode(0)], g.AttractionPath(0, 0).Nodes);
        Assert.Equal([new BeaconNode(0), new VertexNode(1), new VertexNode(2)], g.AttractionPath(0, 2).Nodes);
        Assert.Equal([_deadEdge34, new VertexNode(3), new VertexNode(5)], g.AttractionPath(0, 5).Nodes);
        Assert.Equal([_deadEdge34, new VertexNode(4)], g.AttractionPath(0, 4).Nodes);
        Assert.Equal([_dead6], g.AttractionPath(0, 6).Nodes);
        Assert.Equal([_dead6, new VertexNode(7)], g.AttractionPath(0, 7).Nodes);
        Assert.Equal(_deadEdge34, g.AttractionPath(0, 5).Root);
        Assert.Equal(0, g.AttractionPath(0, 5).Beacon);
    }

    [Fact]
    public void Forest_HasOneTreePerEnd_BeaconFirst()
    {
        var f = ThreeEnds().AttractionForest(0);

        Assert.Equal(0, f.Beacon);
        Assert.Equal([new BeaconNode(0), _deadEdge34, _dead6], f.Trees.Select(t => t.Root));
        Assert.Same(f.Trees[0], f.AttractedTree);
        Assert.Equal([3, 3, 2], f.Trees.Select(t => t.Count));
        Assert.Equal([0, 1, 2], f.Trees[0].Vertices);
        Assert.Equal([3, 4, 5], f.Trees[1].Vertices);   // breadth-first: 3 and 4 slide in, 5 is behind 3
        Assert.Equal([6, 7], f.Trees[2].Vertices);
    }

    [Fact]
    public void Tree_AnswersChildrenAndParent()
    {
        var t = ThreeEnds().AttractionForest(0).Trees[1];

        Assert.Equal([new VertexNode(3), new VertexNode(4)], t.Children(t.Root));
        Assert.Equal([new VertexNode(5)], t.Children(new VertexNode(3)));
        Assert.Empty(t.Children(new VertexNode(4)));
        Assert.Equal(new VertexNode(3), t.Parent(new VertexNode(5)));
        Assert.Equal(_deadEdge34, t.Parent(new VertexNode(3)));
    }

    [Fact]
    public void Tree_RootedAtAVertex()
    {
        var a = ThreeEnds().AttractionForest(0).Trees[0];

        Assert.Equal([new VertexNode(1)], a.Children(a.Root));
        Assert.Equal([new VertexNode(1)], a.Children(new VertexNode(0)));   // any VertexNode with the root's id
        Assert.Null(a.Parent(new BeaconNode(0)));
        Assert.Equal(new BeaconNode(0), a.Parent(new VertexNode(1)));       // the root, with its own type
        Assert.Equal(new VertexNode(1), a.Parent(new VertexNode(2)));
    }

    [Fact]
    public void Tree_RejectsNodesOfOtherTrees()
    {
        var f = ThreeEnds().AttractionForest(0);

        Assert.Throws<ArgumentException>(() => f.Trees[0].Children(new VertexNode(5)));
        Assert.Throws<ArgumentException>(() => f.Trees[0].Children(_deadEdge34));
        Assert.Throws<ArgumentException>(() => f.Trees[0].Parent(new VertexNode(7)));
    }

    [Fact]
    public void AttractedTree_EqualsTheBeaconsTreeInTheForest()
    {
        var g = ThreeEnds();
        var tree = g.AttractedTree(0);
        var fromForest = g.AttractionForest(0).AttractedTree;

        Assert.Equal(fromForest.Root, tree.Root);
        Assert.Equal(fromForest.Vertices, tree.Vertices);
        Assert.Equal(fromForest.Count, tree.Count);
        Assert.Equal(new VertexNode(1), tree.Parent(new VertexNode(2)));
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

        Assert.Equal([new DeadVertexNode(0, StuckReason.Tie)], g.AttractionPath(1, 0).Nodes);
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

        Assert.Equal([new BeaconNode(2), new VertexNode(1), new VertexNode(0)], g.AttractionPath(2, 0).Nodes);
    }

    [Fact]
    public void DeadEdgeNode_ComparesItsPointByValue_AndPrintsIt()
    {
        var a = new DeadEdgeNode(new Edge(3, 4), [0m, 4m]);
        var b = new DeadEdgeNode(new Edge(3, 4), new List<decimal> { 0m, 4.0m });

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, new DeadEdgeNode(new Edge(3, 4), [0m, 5m]));
        Assert.Contains("Point = [0, 4]", a.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReferenceMode_GivesTheSameResults()
    {
        var g = ThreeEnds();
        var fast = g.AttractionForest(0);
        g.ReferenceMode = true;
        var reference = g.AttractionForest(0);

        Assert.Equal(fast.Trees.Select(t => t.Root), reference.Trees.Select(t => t.Root));
        Assert.Equal(fast.Trees.Select(t => t.Vertices.ToList()), reference.Trees.Select(t => t.Vertices.ToList()));
    }

    [Fact]
    public void UnknownVertex_Throws()
    {
        var g = ThreeEnds();

        Assert.Throws<ArgumentOutOfRangeException>(() => g.AttractionForest(8));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.AttractionPath(0, -1));
    }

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
