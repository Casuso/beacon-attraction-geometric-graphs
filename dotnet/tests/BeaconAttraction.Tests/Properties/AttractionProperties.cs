using System.Numerics;
using System.Text;
using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Random small graphs on a grid (ties, right angles and dead points are frequent), checked
/// for every beacon against the thesis results of MODEL.md §6 and against each other.
/// </summary>
public class AttractionProperties
{
    private const long Iterations = 400;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Results_AreConsistent_ForEveryBeacon(int dimension)
    {
        GraphGen(dimension).Sample(g =>
        {
            for (var b = 0; b < g.VertexCount; b++)
            {
                var forest = g.AttractionForest(b);
                CoversEveryVertexOnce(g, forest);
                AttractedTreeMatchesTheForest(g, forest);
                PathsAreBranches(g, forest);
                MovesGetCloser(g, forest);
                ReferenceModeAgrees(g, forest);
            }
        }, iter: Iterations);
    }

    private static void CoversEveryVertexOnce(GeometricGraph g, AttractionForest forest)
    {
        var all = forest.Trees.SelectMany(t => t.Vertices).ToList();
        Assert.Equal(g.VertexCount, all.Count);
        Assert.Equal(Enumerable.Range(0, g.VertexCount), all.Order());
        Assert.Equal(forest.Trees.Sum(t => t.Count), all.Count);
        Assert.IsType<BeaconNode>(forest.Trees[0].Root);
        Assert.All(forest.Trees.Skip(1), t => Assert.IsNotType<BeaconNode>(t.Root));
    }

    private static void AttractedTreeMatchesTheForest(GeometricGraph g, AttractionForest forest)
    {
        var tree = g.AttractedTree(forest.Beacon);
        Assert.Equal(Describe(forest.AttractedTree), Describe(tree));
        Assert.Equal(forest.AttractedTree.Count, tree.Count);
    }

    private static void PathsAreBranches(GeometricGraph g, AttractionForest forest)
    {
        foreach (var node in forest.Trees.SelectMany(t => AllNodes(t.Root)).OfType<VertexNode>())
        {
            // Climb from the node to the root, then read the branch from the root.
            var branch = new List<string>();
            for (AttractionNode? n = node; n is not null; n = n.Parent)
            {
                branch.Add(n.ToString()!);
            }

            branch.Reverse();
            Assert.Equal(branch, g.AttractionPath(forest.Beacon, node.Vertex).Nodes.Select(n => n.ToString()));
        }
    }

    private static void MovesGetCloser(GeometricGraph g, AttractionForest forest)
    {
        foreach (var node in forest.Trees.SelectMany(t => AllNodes(t.Root)).OfType<VertexNode>())
        {
            if (node.Parent is VertexNode parent)
            {
                Assert.True(g.HasEdge(node.Vertex, parent.Vertex));
                Assert.True(Distance2(g, parent.Vertex, forest.Beacon) < Distance2(g, node.Vertex, forest.Beacon));
            }
        }
    }

    private static IEnumerable<AttractionNode> AllNodes(AttractionNode root)
    {
        yield return root;
        foreach (var child in root.Children)
        {
            foreach (var node in AllNodes(child))
            {
                yield return node;
            }
        }
    }

    private static void ReferenceModeAgrees(GeometricGraph g, AttractionForest forest)
    {
        g.ReferenceMode = true;
        try
        {
            var reference = g.AttractionForest(forest.Beacon);
            Assert.Equal(forest.Trees.Select(Describe), reference.Trees.Select(Describe));
        }
        finally
        {
            g.ReferenceMode = false;
        }
    }

    /// <summary>The tree as text: its root, then each child with its subtree.</summary>
    private static string Describe(AttractionTree tree)
    {
        var text = new StringBuilder(tree.Root.ToString());
        void Walk(AttractionNode node)
        {
            foreach (var child in node.Children)
            {
                text.Append(" (").Append(child.Vertex);
                Walk(child);
                text.Append(')');
            }
        }

        Walk(tree.Root);
        return text.ToString();
    }

    private static BigInteger Distance2(GeometricGraph g, int u, int v) =>
        g.Coordinates(u).Zip(g.Coordinates(v), (a, b) => (BigInteger)((a - b) * 1000) * (BigInteger)((a - b) * 1000))
            .Aggregate(BigInteger.Zero, (s, x) => s + x);

    /// <summary>Up to 9 distinct grid points and random edges; edges the graph rejects are skipped.</summary>
    private static Gen<GeometricGraph> GraphGen(int dimension) =>
        Gen.Select(
            Gen.Int[-3, 3].Array[dimension].Array[1, 9],
            Gen.Select(Gen.Int[0, 8], Gen.Int[0, 8]).Array[0, 20])
        .Select((points, edges) =>
        {
            var g = new GeometricGraph(dimension, decimals: 0);
            foreach (var p in points.DistinctBy(p => string.Join(",", p)))
            {
                try
                {
                    g.AddVertex(p.Select(x => (decimal)x).ToArray());
                }
                catch (GraphValidationException)
                {
                }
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
