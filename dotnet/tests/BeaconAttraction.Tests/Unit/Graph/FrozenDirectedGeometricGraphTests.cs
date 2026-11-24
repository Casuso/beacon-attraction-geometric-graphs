namespace BeaconAttraction.Tests.Unit.Graph;

public class FrozenDirectedGeometricGraphTests
{
    [Fact]
    public void Copy_HasTheSameVerticesArcsAndCoordinates()
    {
        var g = Square();
        var f = g.ToFrozen();

        Assert.Equal(2, f.Dimension);
        Assert.Equal(1, f.Decimals);
        Assert.Equal(4, f.VertexCount);
        Assert.Equal(5, f.ArcCount);
        Assert.Equal([0.5m, 0m], f.Coordinates(1));
        Assert.Equal(
            [new Arc(0, 1), new Arc(1, 0), new Arc(1, 2), new Arc(2, 3), new Arc(3, 0)],
            f.Arcs.OrderBy(a => a.U).ThenBy(a => a.V));
        Assert.Equal([1], f.OutNeighbors(0));
        Assert.Equal([1, 3], f.InNeighbors(0).Order());
        Assert.True(f.HasArc(1, 0));
        Assert.False(f.HasArc(0, 3));
    }

    [Fact]
    public void Copy_DoesNotChange_WhenTheSourceChanges()
    {
        var g = Square();
        var f = g.ToFrozen();

        g.AddVertex(0.2m, 0.7m);
        g.MoveVertex(1, 0.6m, 0);
        g.RemoveArc(0, 1);
        g.AddArc(0, 4);

        Assert.Equal(4, f.VertexCount);
        Assert.Equal(5, f.ArcCount);
        Assert.Equal([0.5m, 0m], f.Coordinates(1));
        Assert.True(f.HasArc(0, 1));
    }

    [Fact]
    public void Neighbors_AreReadOnly()
    {
        var f = Square().ToFrozen();

        Assert.Throws<NotSupportedException>(() => ((IList<int>)f.OutNeighbors(0))[0] = 2);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)f.InNeighbors(0))[0] = 2);
    }

    [Fact]
    public void EmptyGraph_CanBeFrozen()
    {
        var f = new DirectedGeometricGraph(dimension: 3, decimals: 0).ToFrozen();

        Assert.Equal(0, f.VertexCount);
        Assert.Empty(f.Arcs);
        Assert.Empty(f.Kernel());
    }

    [Fact]
    public void UnknownVertex_Throws()
    {
        var f = Square().ToFrozen();

        Assert.Throws<ArgumentOutOfRangeException>(() => f.Coordinates(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.OutNeighbors(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.InNeighbors(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.HasArc(0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.AttractionPath(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.IsInKernel(4));
    }

    /// <summary>
    /// The witness order counts the arcs that leave a vertex: a star of 5 leaves whose arcs all
    /// point into vertex 0, which has none of its own, plus the arc 1→2.
    /// </summary>
    [Fact]
    public void VerticesByOutDegree_FewestOutNeighborsFirst()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(0, 4);
        g.AddVertex(-4, 0);
        g.AddVertex(0, -4);
        g.AddVertex(3, 3);
        for (var v = 1; v <= 5; v++)
        {
            g.AddArc(v, 0);
        }

        g.AddArc(1, 2);

        foreach (IGraphView view in new IGraphView[] { g.Engine, g.ToFrozen().Engine, g.ToFrozen(NeighborIndexKind.Precomputed).Engine })
        {
            var order = view.VerticesByOutDegree().ToArray();
            Assert.Equal(Enumerable.Range(0, 6), order.Order());
            Assert.Equal([0, 1, 1, 1, 1, 2], order.Select(v => view.OutNeighborSpan(v).Length));
            Assert.Equal(5, view.InNeighborSpan(0).Length);
        }
    }

    /// <summary>The square 0 (0, 0), 1 (0.5, 0), 2 (1, 1), 3 (0, 1), one way around, plus the arc 1→0.</summary>
    private static DirectedGeometricGraph Square()
    {
        var g = new DirectedGeometricGraph(dimension: 2, decimals: 1);
        g.AddVertex(0, 0);
        g.AddVertex(0.5m, 0);
        g.AddVertex(1, 1);
        g.AddVertex(0, 1);
        g.AddArc(0, 1);
        g.AddArc(1, 2);
        g.AddArc(2, 3);
        g.AddArc(3, 0);
        g.AddArc(1, 0);
        return g;
    }
}
