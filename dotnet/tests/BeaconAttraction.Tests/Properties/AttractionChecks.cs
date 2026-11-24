using System.Numerics;
using static BeaconAttraction.Tests.Properties.TreeText;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// The thesis results of MODEL.md §6, and agreement between graphs, checked on any graph:
/// undirected or directed, mutable or frozen.
/// </summary>
internal static class AttractionChecks
{
    /// <summary>
    /// Every vertex is in exactly one tree: the trees built from the forest split the vertices.
    /// The beacon's end comes first, the others follow by their tree's smallest vertex, and every
    /// end appears once.
    /// </summary>
    public static void ForestCoversEveryVertexOnce_EndsInOrder(IAttractionGraph g, AttractionForest forest)
    {
        Assert.Equal(g.VertexCount, forest.Nexts.Count);
        var groups = Enumerable.Range(0, g.VertexCount).GroupBy(forest.EndOf).ToList();
        Assert.Equal(forest.Ends, groups.OrderBy(group => group.Key is BeaconEnd ? -1 : group.Min()).Select(group => group.Key));
        Assert.Equal(forest.Ends.Count, forest.Ends.Distinct().Count());
        Assert.Equal(new BeaconEnd(forest.Beacon), forest.Ends[0]);
        Assert.All(forest.Ends.Skip(1), end => Assert.IsNotType<BeaconEnd>(end));
        foreach (var group in groups)
        {
            Assert.Equal(group.Order(), forest.BuildTree(group.First()).Vertices);
        }
    }

    public static void BeaconTreeMatchesTheForest(IAttractionGraph g, AttractionForest forest)
    {
        Assert.Equal(Describe(forest.BuildTree(forest.Beacon)), Describe(g.AttractionBeaconTree(forest.Beacon)));
    }

    public static void TreeOfEachVertexMatchesTheForest(IAttractionGraph g, AttractionForest forest)
    {
        for (var v = 0; v < g.VertexCount; v++)
        {
            Assert.Equal(Describe(forest.BuildTree(v)), Describe(g.AttractionTree(forest.Beacon, v)));
        }
    }

    /// <summary>Each path is the branch of its tree: the next vertices from the vertex up to its end.</summary>
    public static void PathsAreBranches(IAttractionGraph g, AttractionForest forest)
    {
        for (var v = 0; v < g.VertexCount; v++)
        {
            var branch = new List<int> { v };
            while (forest.Nexts[branch[^1]] >= 0)
            {
                branch.Add(forest.Nexts[branch[^1]]);
            }

            var path = g.AttractionPath(forest.Beacon, v);
            Assert.Equal(branch, path.Vertices);
            Assert.Equal(forest.EndOf(v), path.End);
        }
    }

    /// <summary>Each move follows a link that <paramref name="canMove"/> allows (an edge, or an arc that leaves), and gets closer.</summary>
    public static void MovesGetCloser(IAttractionGraph g, AttractionForest forest, Func<int, int, bool> canMove)
    {
        for (var v = 0; v < g.VertexCount; v++)
        {
            var next = forest.Nexts[v];
            if (next >= 0)
            {
                Assert.True(canMove(v, next));
                Assert.True(Distance2(g, next, forest.Beacon) < Distance2(g, v, forest.Beacon));
            }
        }
    }

    /// <summary>The same forest in reference mode, every number a <see cref="BigInteger"/>.</summary>
    public static void ReferenceModeAgrees(MutableGraph view, AttractionForest forest)
    {
        view.ReferenceMode = true;
        try
        {
            Assert.Equal(Describe(forest), Describe(view.AttractionForest(forest.Beacon, parallel: null)));
        }
        finally
        {
            view.ReferenceMode = false;
        }
    }

    /// <summary>
    /// The vertex kernel is every b whose tree has every vertex; the vertex kernel of a component C
    /// is every b in C whose tree has all of C. The single-candidate tests agree with the lists.
    /// </summary>
    /// <param name="g">The graph.</param>
    /// <param name="component">The component of a vertex, ascending, found independently of the library.</param>
    public static void KernelsMatchTheirDefinition(IAttractionGraph g, Func<int, List<int>> component)
    {
        var all = Enumerable.Range(0, g.VertexCount).ToList();
        var kernel = all.Where(b => g.AttractionBeaconTree(b).Vertices.Count == g.VertexCount).ToList();
        Assert.Equal(kernel, g.Kernel());
        Assert.All(all, b => Assert.Equal(kernel.Contains(b), g.IsInKernel(b)));

        foreach (var v in all)
        {
            var members = component(v);
            var expected = members.Where(b => g.AttractionBeaconTree(b).Vertices.Count == members.Count).ToList();
            Assert.Equal(expected, g.ComponentKernel(v));
            Assert.Equal(expected.Contains(v), g.IsInComponentKernel(v));
        }
    }

    /// <summary>The component of <paramref name="start"/>, ascending, through the links that <paramref name="linked"/> lists.</summary>
    public static List<int> Component(int start, Func<int, IEnumerable<int>> linked)
    {
        var seen = new SortedSet<int> { start };
        var stack = new Stack<int>([start]);
        while (stack.TryPop(out var u))
        {
            foreach (var w in linked(u))
            {
                if (seen.Add(w))
                {
                    stack.Push(w);
                }
            }
        }

        return [.. seen];
    }

    /// <summary>Every query gives the same result on both graphs, for every beacon and vertex.</summary>
    public static void AssertSameResults(IAttractionGraph expected, IAttractionGraph actual)
    {
        Assert.Equal(expected.VertexCount, actual.VertexCount);
        for (var b = 0; b < expected.VertexCount; b++)
        {
            Assert.Equal(Describe(expected.AttractionForest(b)), Describe(actual.AttractionForest(b)));
            Assert.Equal(Describe(expected.AttractionBeaconTree(b)), Describe(actual.AttractionBeaconTree(b)));
            for (var v = 0; v < expected.VertexCount; v++)
            {
                Assert.Equal(Describe(expected.AttractionTree(b, v)), Describe(actual.AttractionTree(b, v)));
                Assert.Equal(Describe(expected.AttractionPath(b, v)), Describe(actual.AttractionPath(b, v)));
            }

            Assert.Equal(expected.IsInKernel(b), actual.IsInKernel(b));
            Assert.Equal(expected.ComponentKernel(b), actual.ComponentKernel(b));
            Assert.Equal(expected.IsInComponentKernel(b), actual.IsInComponentKernel(b));
        }

        Assert.Equal(expected.Kernel(), actual.Kernel());
    }

    private static BigInteger Distance2(IAttractionGraph g, int u, int v) =>
        g.Coordinates(u).Zip(g.Coordinates(v), (a, b) => (BigInteger)((a - b) * 1000) * (BigInteger)((a - b) * 1000))
            .Aggregate(BigInteger.Zero, (s, x) => s + x);
}
