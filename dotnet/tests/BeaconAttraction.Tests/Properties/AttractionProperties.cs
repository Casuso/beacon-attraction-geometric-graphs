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
                BeaconTreeMatchesTheForest(g, forest);
                TreeOfEachVertexMatchesTheForest(g, forest);
                PathsAreBranches(g, forest);
                MovesGetCloser(g, forest);
                ReferenceModeAgrees(g, forest);
            }

            KernelsMatchTheirDefinition(g);
        }, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void FrozenCopy_GivesTheSameResults(int dimension)
    {
        GraphGen(dimension).Sample(g =>
        {
            var f = g.ToFrozen();
            Assert.Equal(g.VertexCount, f.VertexCount);
            Assert.Equal(g.EdgeCount, f.EdgeCount);
            Assert.Equal(g.Edges.ToHashSet(), f.Edges.ToHashSet());
            for (var v = 0; v < g.VertexCount; v++)
            {
                Assert.Equal(g.Coordinates(v), f.Coordinates(v));
                Assert.Equal(g.Neighbors(v).Order(), f.Neighbors(v).Order());
            }

            for (var b = 0; b < g.VertexCount; b++)
            {
                var forest = g.AttractionForest(b);
                Assert.Equal(forest.Trees.Select(Describe), f.AttractionForest(b).Trees.Select(Describe));
                Assert.Equal(Describe(g.AttractionBeaconTree(b)), Describe(f.AttractionBeaconTree(b)));
                for (var v = 0; v < g.VertexCount; v++)
                {
                    Assert.Equal(Describe(g.AttractionTree(b, v)), Describe(f.AttractionTree(b, v)));
                    Assert.Equal(
                        g.AttractionPath(b, v).Nodes.Select(n => n.ToString()),
                        f.AttractionPath(b, v).Nodes.Select(n => n.ToString()));
                }

                f.ReferenceMode = true;
                Assert.Equal(forest.Trees.Select(Describe), f.AttractionForest(b).Trees.Select(Describe));
                f.ReferenceMode = false;

                Assert.Equal(g.IsInKernel(b), f.IsInKernel(b));
                Assert.Equal(g.ComponentKernel(b), f.ComponentKernel(b));
                Assert.Equal(g.IsInComponentKernel(b), f.IsInComponentKernel(b));
            }

            Assert.Equal(g.Kernel(), f.Kernel());
        }, iter: Iterations);
    }

    /// <summary>
    /// The vertex kernel is every b whose tree has every vertex; the vertex kernel of a component C
    /// is every b in C whose tree has all of C. The single-candidate tests agree with the lists.
    /// </summary>
    private static void KernelsMatchTheirDefinition(GeometricGraph g)
    {
        var all = Enumerable.Range(0, g.VertexCount).ToList();
        var kernel = all.Where(b => g.AttractionBeaconTree(b).VertexCount == g.VertexCount).ToList();
        Assert.Equal(kernel, g.Kernel());
        Assert.All(all, b => Assert.Equal(kernel.Contains(b), g.IsInKernel(b)));

        foreach (var v in all)
        {
            var component = Component(g, v);
            var expected = component.Where(b => g.AttractionBeaconTree(b).VertexCount == component.Count).ToList();
            Assert.Equal(expected, g.ComponentKernel(v));
            Assert.Equal(expected.Contains(v), g.IsInComponentKernel(v));
        }
    }

    private static List<int> Component(GeometricGraph g, int start)
    {
        var seen = new SortedSet<int> { start };
        var stack = new Stack<int>([start]);
        while (stack.TryPop(out var u))
        {
            foreach (var w in g.Neighbors(u))
            {
                if (seen.Add(w))
                {
                    stack.Push(w);
                }
            }
        }

        return [.. seen];
    }

    private static void CoversEveryVertexOnce(GeometricGraph g, AttractionForest forest)
    {
        var all = forest.Trees.SelectMany(t => t.Nodes.OfType<VertexNode>()).Select(n => n.Vertex).ToList();
        Assert.Equal(g.VertexCount, all.Count);
        Assert.Equal(Enumerable.Range(0, g.VertexCount), all.Order());
        Assert.Equal(forest.Trees.Sum(t => t.VertexCount), all.Count);
        Assert.IsType<BeaconNode>(forest.Trees[0].Root);
        Assert.All(forest.Trees.Skip(1), t => Assert.IsNotType<BeaconNode>(t.Root));
    }

    private static void BeaconTreeMatchesTheForest(GeometricGraph g, AttractionForest forest)
    {
        var tree = g.AttractionBeaconTree(forest.Beacon);
        Assert.Equal(Describe(forest.BeaconTree), Describe(tree));
        Assert.Equal(forest.BeaconTree.VertexCount, tree.VertexCount);
    }

    private static void TreeOfEachVertexMatchesTheForest(GeometricGraph g, AttractionForest forest)
    {
        foreach (var tree in forest.Trees)
        {
            foreach (var node in tree.Nodes.OfType<VertexNode>())
            {
                var own = g.AttractionTree(forest.Beacon, node.Vertex);
                Assert.Equal(Describe(tree), Describe(own));
                Assert.Equal(tree.VertexCount, own.VertexCount);
            }
        }
    }

    private static void PathsAreBranches(GeometricGraph g, AttractionForest forest)
    {
        foreach (var node in forest.Trees.SelectMany(t => t.Nodes).OfType<VertexNode>())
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
        foreach (var node in forest.Trees.SelectMany(t => t.Nodes).OfType<VertexNode>())
        {
            if (node.Parent is VertexNode parent)
            {
                Assert.True(g.HasEdge(node.Vertex, parent.Vertex));
                Assert.True(Distance2(g, parent.Vertex, forest.Beacon) < Distance2(g, node.Vertex, forest.Beacon));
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
