using CsCheck;
using static BeaconAttraction.Tests.Properties.AttractionChecks;
using static BeaconAttraction.Tests.Properties.TreeText;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Directed graphs. An undirected graph and its directed copy, where each edge is its two
/// arcs, give the same result for every query, and the undirected copy of a directed graph
/// answers as that graph with every arc made two-way. Random small directed graphs, mostly
/// one-way, keep the thesis results of MODEL.md §6, take each step along the arcs that leave
/// its vertex only, and give the same results frozen.
/// </summary>
public class DirectedProperties
{
    private const long Iterations = 400;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void DirectedCopy_GivesTheSameResults(int dimension)
    {
        RandomGraphs.Undirected(dimension).Sample(g =>
        {
            var d = g.ToDirected();
            Assert.Equal(2 * g.EdgeCount, d.ArcCount);
            Assert.Equal(g.Edges.SelectMany(e => new[] { new Arc(e.U, e.V), new Arc(e.V, e.U) }).ToHashSet(), d.Arcs.ToHashSet());
            for (var v = 0; v < g.VertexCount; v++)
            {
                Assert.Equal(g.Coordinates(v), d.Coordinates(v));
                Assert.Equal(g.Neighbors(v).Order(), d.OutNeighbors(v).Order());
                Assert.Equal(g.Neighbors(v).Order(), d.InNeighbors(v).Order());
            }

            AssertSameResults(g, d);
            AssertSameResults(g.ToFrozen(), d.ToFrozen());
            AssertSameResults(g.ToFrozen(NeighborIndexKind.Precomputed), d.ToFrozen(NeighborIndexKind.Precomputed));
        }, iter: Iterations);
    }

    /// <summary>
    /// The undirected copy has an edge on each segment of the directed graph, and gives the
    /// same result for every query as the directed graph with every arc made two-way.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void UndirectedCopy_IsTheGraphWithEveryArcBothWays(int dimension)
    {
        RandomGraphs.Directed(dimension).Sample(d =>
        {
            var g = d.ToUndirected();
            var segments = d.Arcs.Select(a => a.Segment).ToHashSet();
            Assert.Equal(segments, g.Edges.Select(e => e.Segment).ToHashSet());
            Assert.Equal(segments.Count, g.EdgeCount);

            var bothWays = new DirectedGeometricGraph(d.Dimension, d.Decimals);
            for (var v = 0; v < d.VertexCount; v++)
            {
                Assert.Equal(d.Coordinates(v), g.Coordinates(v));
                bothWays.AddVertex([.. d.Coordinates(v)]);
            }

            foreach (var arc in d.Arcs)
            {
                bothWays.AddArc(arc.U, arc.V);
                bothWays.AddArc(arc.V, arc.U);
            }

            AssertSameResults(bothWays, g);
        }, iter: Iterations);
    }

    /// <summary>The undirected copy of a directed copy is the original graph, with its neighbor lists in their order.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void UndirectedCopy_OfADirectedCopy_IsTheGraph(int dimension)
    {
        RandomGraphs.Undirected(dimension).Sample(g =>
        {
            var back = g.ToDirected().ToUndirected();
            Assert.Equal(g.EdgeCount, back.EdgeCount);
            for (var v = 0; v < g.VertexCount; v++)
            {
                Assert.Equal(g.Coordinates(v), back.Coordinates(v));
                Assert.Equal(g.Neighbors(v), back.Neighbors(v));
            }
        }, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Results_AreConsistent_ForEveryBeacon(int dimension)
    {
        RandomGraphs.Directed(dimension).Sample(d =>
        {
            for (var b = 0; b < d.VertexCount; b++)
            {
                var forest = d.AttractionForest(b);
                ForestCoversEveryVertexOnce_EndsInOrder(d, forest);
                BeaconTreeMatchesTheForest(d, forest);
                TreeOfEachVertexMatchesTheForest(d, forest);
                PathsAreBranches(d, forest);
                MovesGetCloser(d, forest, d.HasArc);
                ReferenceModeAgrees(d.Engine, forest);
            }

            KernelsMatchTheirDefinition(d, v => Component(v, u => d.OutNeighbors(u).Concat(d.InNeighbors(u))));
        }, iter: Iterations);
    }

    /// <summary>
    /// The first step from each vertex is the one it takes in the undirected graph of the same
    /// vertices whose only edges are its arcs that leave: no other arc changes it.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void EachStep_FollowsOnlyTheArcsThatLeave(int dimension)
    {
        RandomGraphs.Directed(dimension).Sample(d =>
        {
            for (var v = 0; v < d.VertexCount; v++)
            {
                var star = Star(d, v);
                for (var b = 0; b < d.VertexCount; b++)
                {
                    Assert.Equal(FirstStep(star.AttractionPath(b, v)), FirstStep(d.AttractionPath(b, v)));
                }
            }
        }, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void FrozenCopy_GivesTheSameResults(int dimension)
    {
        RandomGraphs.Directed(dimension).Sample(d =>
        {
            var f = d.ToFrozen();
            Assert.Equal(d.VertexCount, f.VertexCount);
            Assert.Equal(d.ArcCount, f.ArcCount);
            Assert.Equal(d.Arcs.ToHashSet(), f.Arcs.ToHashSet());
            for (var u = 0; u < d.VertexCount; u++)
            {
                Assert.Equal(d.Coordinates(u), f.Coordinates(u));
                Assert.Equal(d.OutNeighbors(u).Order(), f.OutNeighbors(u).Order());
                Assert.Equal(d.InNeighbors(u).Order(), f.InNeighbors(u).Order());
                for (var v = 0; v < d.VertexCount; v++)
                {
                    Assert.Equal(d.HasArc(u, v), f.HasArc(u, v));
                }
            }

            AssertSameResults(d, f);
            AssertSameResults(d, d.ToFrozen(NeighborIndexKind.Precomputed));

            // Every vertex searched through its index (in 3D, a cone k-d tree with one neighbor per leaf).
            AssertSameResults(d, new FrozenDirectedGeometricGraph(new FrozenGraph(d.Engine, scanOutDegree: 0, leafSize: 1)));

            f.Engine.ReferenceMode = true;
            for (var b = 0; b < d.VertexCount; b++)
            {
                Assert.Equal(Describe(d.AttractionForest(b)), Describe(f.AttractionForest(b)));
            }
        }, iter: Iterations);
    }

    /// <summary>The vertices of <paramref name="d"/>, joined only by an edge for each arc that leaves <paramref name="center"/>.</summary>
    private static GeometricGraph Star(DirectedGeometricGraph d, int center)
    {
        var star = new GeometricGraph(d.Dimension, d.Decimals);
        for (var v = 0; v < d.VertexCount; v++)
        {
            star.AddVertex([.. d.Coordinates(v)]);
        }

        foreach (var w in d.OutNeighbors(center))
        {
            star.AddEdge(center, w);
        }

        return star;
    }

    /// <summary>Where a path's first step goes, or how the path ends when it does not move.</summary>
    private static string FirstStep(AttractionPath path) =>
        path.Vertices.Count > 1 ? $"moves to {path.Vertices[1]}" : $"stays: {path.End}";
}
