namespace BeaconAttraction.Tests.Unit;

/// <summary>The MODEL.md §6 example and the details of the result API.</summary>
public class AttractionTests
{
    private const string DeadEdge34 = "DeadEdgeNode({3,4}, [0, 4])";
    private const string Dead6 = "DeadVertexNode(6, NoDescent)";

    [Fact]
    public void Paths_AreReadFromTheRoot()
    {
        var g = ThreeEnds();

        Assert.Equal(["BeaconNode(0)"], Names(g.AttractionPath(0, 0).Nodes));
        Assert.Equal(["BeaconNode(0)", "VertexNode(1)", "VertexNode(2)"], Names(g.AttractionPath(0, 2).Nodes));
        Assert.Equal([DeadEdge34, "VertexNode(3)", "VertexNode(5)"], Names(g.AttractionPath(0, 5).Nodes));
        Assert.Equal([DeadEdge34, "VertexNode(4)"], Names(g.AttractionPath(0, 4).Nodes));
        Assert.Equal([Dead6], Names(g.AttractionPath(0, 6).Nodes));
        Assert.Equal([Dead6, "VertexNode(7)"], Names(g.AttractionPath(0, 7).Nodes));
        Assert.Equal(0, g.AttractionPath(0, 5).Beacon);
    }

    [Fact]
    public void Path_IsAChainOfLinkedNodes()
    {
        var p = ThreeEnds().AttractionPath(0, 5);
        var nodes = p.Nodes.ToList();

        Assert.Same(nodes[0], p.Root);
        Assert.Null(p.Root.Parent);
        for (var i = 1; i < nodes.Count; i++)
        {
            Assert.Same(nodes[i - 1], nodes[i].Parent);
            Assert.Equal([nodes[i]], nodes[i - 1].Children);
        }

        Assert.Empty(nodes[^1].Children);
    }

    [Fact]
    public void Forest_HasOneTreePerEnd_BeaconFirst()
    {
        var f = ThreeEnds().AttractionForest(0);

        Assert.Equal(0, f.Beacon);
        Assert.Equal("BeaconNode(0)", f.Trees[0].Root.ToString());   // the beacon's tree first
        Assert.Same(f.Trees[0], f.BeaconTree);
        Assert.Equal([0, 1, 2], Ids(f.Trees[0]));
        Assert.Equal(3, f.Trees.Count);

        var deadEdge = f.Trees.Single(t => t.Root is DeadEdgeNode);   // the others: no specified order
        var deadVertex = f.Trees.Single(t => t.Root is DeadVertexNode);
        Assert.Equal(DeadEdge34, deadEdge.Root.ToString());
        Assert.Equal([3, 4, 5], Ids(deadEdge));   // breadth-first: 3 and 4 slide in, 5 is behind 3
        Assert.Equal([DeadEdge34, "VertexNode(3)", "VertexNode(4)", "VertexNode(5)"], Names(deadEdge.Nodes));
        Assert.Equal(Dead6, deadVertex.Root.ToString());
        Assert.Equal([6, 7], Ids(deadVertex));
        Assert.Equal([3, 3, 2], new[] { f.Trees[0], deadEdge, deadVertex }.Select(t => t.VertexCount));
    }

    [Fact]
    public void Tree_IsNavigatedThroughItsNodes()
    {
        var t = ThreeEnds().AttractionForest(0).Trees.Single(t => t.Root is DeadEdgeNode);
        var root = Assert.IsType<DeadEdgeNode>(t.Root);
        var (v3, v4) = (root.Children[0], root.Children[1]);
        var v5 = Assert.Single(v3.Children);

        Assert.Equal(new Edge(3, 4), root.Edge);
        Assert.Equal([0m, 4m], root.Point);
        Assert.Equal([3, 4], root.Children.Select(c => c.Vertex));
        Assert.Equal(5, v5.Vertex);
        Assert.Empty(v4.Children);
        Assert.Same(v3, v5.Parent);
        Assert.Same(root, v3.Parent);
        Assert.Null(root.Parent);
    }

    [Fact]
    public void Tree_RootedAtAVertex()
    {
        var a = ThreeEnds().AttractionForest(0).Trees[0];
        var root = Assert.IsType<BeaconNode>(a.Root);

        Assert.Equal(0, root.Vertex);
        Assert.Equal([1], root.Children.Select(c => c.Vertex));
        Assert.Equal([2], root.Children[0].Children.Select(c => c.Vertex));
        Assert.Same(root, root.Children[0].Parent);
    }

    [Fact]
    public void AttractionBeaconTree_EqualsTheBeaconsTreeInTheForest()
    {
        var g = ThreeEnds();
        var tree = g.AttractionBeaconTree(0);
        var fromForest = g.AttractionForest(0).BeaconTree;

        Assert.Equal(fromForest.Root.ToString(), tree.Root.ToString());
        Assert.Equal(Ids(fromForest), Ids(tree));
        Assert.Equal(fromForest.VertexCount, tree.VertexCount);
    }

    [Fact]
    public void AttractionTree_IsTheTreeOfTheVertex_ForEachKindOfRoot()
    {
        var g = ThreeEnds();

        // A beacon root: the tree of 2 is the beacon's tree.
        Assert.Equal(["BeaconNode(0)", "VertexNode(1)", "VertexNode(2)"], Names(g.AttractionTree(0, 2).Nodes));
        Assert.Equal(Names(g.AttractionBeaconTree(0).Nodes), Names(g.AttractionTree(0, 0).Nodes));

        // A dead-edge root: from 5 (behind 3) and from 4 (sliding in directly), the same tree.
        var fromFive = g.AttractionTree(0, 5);
        Assert.Equal([DeadEdge34, "VertexNode(3)", "VertexNode(4)", "VertexNode(5)"], Names(fromFive.Nodes));
        Assert.Equal(Names(fromFive.Nodes), Names(g.AttractionTree(0, 4).Nodes));
        Assert.Equal(3, fromFive.VertexCount);

        // A dead-vertex root: from 7 and from 6 itself.
        Assert.Equal([Dead6, "VertexNode(7)"], Names(g.AttractionTree(0, 7).Nodes));
        Assert.Equal([Dead6, "VertexNode(7)"], Names(g.AttractionTree(0, 6).Nodes));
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

        Assert.Equal(["DeadVertexNode(0, Tie)"], Names(g.AttractionPath(1, 0).Nodes));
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

        Assert.Equal(["BeaconNode(2)", "VertexNode(1)", "VertexNode(0)"], Names(g.AttractionPath(2, 0).Nodes));
    }

    [Fact]
    public void ReferenceMode_GivesTheSameResults()
    {
        var g = ThreeEnds();
        var fast = g.AttractionForest(0);
        g.ReferenceMode = true;
        var reference = g.AttractionForest(0);

        Assert.Equal(Names(fast.Trees.Select(t => t.Root)), Names(reference.Trees.Select(t => t.Root)));
        Assert.Equal(fast.Trees.Select(Ids), reference.Trees.Select(Ids));
    }

    [Fact]
    public void UnknownVertex_Throws()
    {
        var g = ThreeEnds();

        Assert.Throws<ArgumentOutOfRangeException>(() => g.AttractionForest(8));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.AttractionPath(0, -1));
    }

    private static List<string> Names(IEnumerable<AttractionNode> nodes) => [.. nodes.Select(n => n.ToString()!)];

    private static List<int> Ids(AttractionTree tree) => [.. tree.Nodes.OfType<VertexNode>().Select(n => n.Vertex)];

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
