using System.Numerics;
using CsCheck;
using static BeaconAttraction.Tests.Properties.TreeText;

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
                ForestCoversEveryVertexOnce_EndsInOrder(g, forest);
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
                Assert.Equal(Describe(forest), Describe(f.AttractionForest(b)));
                Assert.Equal(Describe(g.AttractionBeaconTree(b)), Describe(f.AttractionBeaconTree(b)));
                for (var v = 0; v < g.VertexCount; v++)
                {
                    Assert.Equal(Describe(g.AttractionTree(b, v)), Describe(f.AttractionTree(b, v)));
                    Assert.Equal(Describe(g.AttractionPath(b, v)), Describe(f.AttractionPath(b, v)));
                }

                f.ReferenceMode = true;
                Assert.Equal(Describe(forest), Describe(f.AttractionForest(b)));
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
        var kernel = all.Where(b => g.AttractionBeaconTree(b).Vertices.Count == g.VertexCount).ToList();
        Assert.Equal(kernel, g.Kernel());
        Assert.All(all, b => Assert.Equal(kernel.Contains(b), g.IsInKernel(b)));

        foreach (var v in all)
        {
            var component = Component(g, v);
            var expected = component.Where(b => g.AttractionBeaconTree(b).Vertices.Count == component.Count).ToList();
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

    /// <summary>
    /// Every vertex is in exactly one tree: the trees built from the forest split the vertices.
    /// The beacon's end comes first, the others follow by their tree's smallest vertex, and every
    /// end appears once.
    /// </summary>
    private static void ForestCoversEveryVertexOnce_EndsInOrder(GeometricGraph g, AttractionForest forest)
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

    private static void BeaconTreeMatchesTheForest(GeometricGraph g, AttractionForest forest)
    {
        Assert.Equal(Describe(forest.BuildTree(forest.Beacon)), Describe(g.AttractionBeaconTree(forest.Beacon)));
    }

    private static void TreeOfEachVertexMatchesTheForest(GeometricGraph g, AttractionForest forest)
    {
        for (var v = 0; v < g.VertexCount; v++)
        {
            Assert.Equal(Describe(forest.BuildTree(v)), Describe(g.AttractionTree(forest.Beacon, v)));
        }
    }

    /// <summary>Each path is the branch of its tree: the next vertices from the vertex up to its end.</summary>
    private static void PathsAreBranches(GeometricGraph g, AttractionForest forest)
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

    private static void MovesGetCloser(GeometricGraph g, AttractionForest forest)
    {
        for (var v = 0; v < g.VertexCount; v++)
        {
            var next = forest.Nexts[v];
            if (next >= 0)
            {
                Assert.True(g.HasEdge(v, next));
                Assert.True(Distance2(g, next, forest.Beacon) < Distance2(g, v, forest.Beacon));
            }
        }
    }

    private static void ReferenceModeAgrees(GeometricGraph g, AttractionForest forest)
    {
        g.ReferenceMode = true;
        try
        {
            Assert.Equal(Describe(forest), Describe(g.AttractionForest(forest.Beacon)));
        }
        finally
        {
            g.ReferenceMode = false;
        }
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
