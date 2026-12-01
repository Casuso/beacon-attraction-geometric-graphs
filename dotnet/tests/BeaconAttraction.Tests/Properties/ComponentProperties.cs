using CsCheck;
using static BeaconAttraction.Tests.Properties.AttractionChecks;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// The components (MODEL.md §6), from the mutable graph and from its frozen copy, which keeps
/// them (§9, "Components"), match their definition on random graphs, and the mutable graph's
/// search of one vertex's component finds the same one. A vertex's component is every vertex
/// joined to it, the arcs taken either way; the vertices reached by all of a component are
/// those of it that every vertex of it reaches along the arcs.
/// </summary>
public class ComponentProperties
{
    private const long Iterations = 400;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Undirected_Components_MatchTheirDefinition(int dimension)
    {
        RandomGraphs.Undirected(dimension).Sample(g =>
        {
            var frozen = g.ToFrozen();
            MatchTheirDefinition(g.Components(), g.VertexCount, g.Neighbors, g.Neighbors);
            MatchTheirDefinition(frozen.Components(), g.VertexCount, g.Neighbors, g.Neighbors);
            AssertSameComponents(frozen.Engine, g.Engine);
        }, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Directed_Components_MatchTheirDefinition(int dimension)
    {
        RandomGraphs.Directed(dimension).Sample(d =>
        {
            var frozen = d.ToFrozen();
            MatchTheirDefinition(d.Components(), d.VertexCount, d.OutNeighbors, d.InNeighbors);
            MatchTheirDefinition(frozen.Components(), d.VertexCount, d.OutNeighbors, d.InNeighbors);
            AssertSameComponents(frozen.Engine, d.Engine);
        }, iter: Iterations);
    }

    /// <summary>The table's components, and the vertices reached by all of each, are those of the definition, found by brute force.</summary>
    private static void MatchTheirDefinition(
        ComponentTable table,
        int vertexCount,
        Func<int, IEnumerable<int>> outNeighbors,
        Func<int, IEnumerable<int>> inNeighbors)
    {
        var reachedFrom = Enumerable.Range(0, vertexCount).Select(u => Component(u, outNeighbors).ToHashSet()).ToList();
        var components = new List<int[]>();
        for (var v = 0; v < vertexCount; v++)
        {
            var component = Component(v, u => outNeighbors(u).Concat(inNeighbors(u)));
            var reachedByAll = component.Where(w => component.All(u => reachedFrom[u].Contains(w))).ToList();
            var componentNumber = table.ComponentNumber(v);
            Assert.Equal(component, table.ComponentVertices(componentNumber).ToArray());
            Assert.Equal(reachedByAll, table.ReachedByAll(componentNumber).ToArray());
            Assert.Equal(reachedByAll.Contains(v), table.IsReachedByAll(v));
            if (component[0] == v)
            {
                components.Add([.. component]);
            }
        }

        // Numbered in the order of their smallest vertex.
        Assert.Equal(components.Count, table.ComponentCount);
        Assert.Equal(components, Enumerable.Range(0, table.ComponentCount).Select(c => table.ComponentVertices(c).ToArray()));
    }

    /// <summary>
    /// The frozen graph gives the components it keeps, and the mutable graph's search of each
    /// vertex's component finds the same one.
    /// </summary>
    private static void AssertSameComponents(FrozenGraph frozen, MutableGraph mutable)
    {
        Assert.Null(mutable.KeptComponents);
        Assert.Same(frozen.KeptComponents, frozen.Components());
        for (var v = 0; v < mutable.VertexCount; v++)
        {
            Assert.Equal(frozen.Component(v).ToArray(), mutable.Component(v).ToArray().Order());
        }
    }
}
