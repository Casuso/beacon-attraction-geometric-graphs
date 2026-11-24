using CsCheck;
using static BeaconAttraction.Tests.Properties.AttractionChecks;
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
        RandomGraphs.Undirected(dimension).Sample(g =>
        {
            for (var b = 0; b < g.VertexCount; b++)
            {
                var forest = g.AttractionForest(b);
                ForestCoversEveryVertexOnce_EndsInOrder(g, forest);
                BeaconTreeMatchesTheForest(g, forest);
                TreeOfEachVertexMatchesTheForest(g, forest);
                PathsAreBranches(g, forest);
                MovesGetCloser(g, forest, g.HasEdge);
                ReferenceModeAgrees(g.Engine, forest);
            }

            KernelsMatchTheirDefinition(g, v => Component(v, g.Neighbors));
        }, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void FrozenCopy_GivesTheSameResults(int dimension)
    {
        RandomGraphs.Undirected(dimension).Sample(g =>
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

                f.Engine.ReferenceMode = true;
                Assert.Equal(Describe(forest), Describe(f.AttractionForest(b)));
                f.Engine.ReferenceMode = false;

                Assert.Equal(g.IsInKernel(b), f.IsInKernel(b));
                Assert.Equal(g.ComponentKernel(b), f.ComponentKernel(b));
                Assert.Equal(g.IsInComponentKernel(b), f.IsInComponentKernel(b));
            }

            Assert.Equal(g.Kernel(), f.Kernel());
        }, iter: Iterations);
    }
}
