using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Unit.Graph;

public class FrozenGeometricGraphTests
{
    [Fact]
    public void Copy_HasTheSameVerticesEdgesAndCoordinates()
    {
        var g = Square();
        var f = g.ToFrozen();

        Assert.Equal(2, f.Dimension);
        Assert.Equal(1, f.Decimals);
        Assert.Equal(4, f.VertexCount);
        Assert.Equal(4, f.EdgeCount);
        Assert.Equal([0.5m, 0m], f.Coordinates(1));
        Assert.Equal([new Edge(0, 1), new Edge(0, 3), new Edge(1, 2), new Edge(2, 3)], f.Edges.OrderBy(e => e.U).ThenBy(e => e.V));
        Assert.Equal([1, 3], f.Neighbors(0).Order());
        Assert.True(f.HasEdge(3, 2));
        Assert.False(f.HasEdge(0, 2));
    }

    [Fact]
    public void Copy_DoesNotChange_WhenTheSourceChanges()
    {
        var g = Square();
        var f = g.ToFrozen();

        g.AddVertex(0.2m, 0.7m);
        g.MoveVertex(1, 0.6m, 0);
        g.RemoveEdge(0, 1);
        g.AddEdge(0, 4);

        Assert.Equal(4, f.VertexCount);
        Assert.Equal(4, f.EdgeCount);
        Assert.Equal([0.5m, 0m], f.Coordinates(1));
        Assert.True(f.HasEdge(0, 1));
    }

    [Fact]
    public void Neighbors_IsReadOnly()
    {
        var neighbors = Square().ToFrozen().Neighbors(0);

        Assert.Throws<NotSupportedException>(() => ((IList<int>)neighbors)[0] = 2);
    }

    [Fact]
    public void EmptyGraph_CanBeFrozen()
    {
        var f = new GeometricGraph(dimension: 3, decimals: 0).ToFrozen();

        Assert.Equal(0, f.VertexCount);
        Assert.Empty(f.Edges);
        Assert.Empty(f.Kernel());
    }

    [Fact]
    public void UnknownVertex_Throws()
    {
        var f = Square().ToFrozen();

        Assert.Throws<ArgumentOutOfRangeException>(() => f.Coordinates(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.AttractionPath(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => f.IsInKernel(4));
    }

    /// <summary>
    /// The mutable graph's bounding box only grows: after a vertex goes out to 2^40 and back,
    /// it still spans 2^40, more than the 31 bits that 2D queries allow for Int128 (MODEL.md
    /// §8.2). The frozen copy measures the real box and stays on Int128.
    /// </summary>
    [Fact]
    public void ExactBoundingBox_KeepsQueriesOnInt128()
    {
        var g = Square();
        g.MoveVertex(2, 1L << 40, 1);
        g.MoveVertex(2, 1, 1);
        var f = g.ToFrozen();

        Assert.Equal(ArithmeticPath.BigInteger, g.Engine.QueryArithmetic);
        Assert.Equal(ArithmeticPath.Int128, f.Engine.QueryArithmetic);
        Assert.Equal(g.Kernel(), f.Kernel());
    }

    /// <summary>The square 0 (0, 0), 1 (0.5, 0), 2 (1, 1), 3 (0, 1), with its four sides.</summary>
    [Fact]
    public void VerticesByOutDegree_AreEveryVertexOnce_FewestEdgesFirst()
    {
        // A star of 5 leaves around vertex 0, plus an edge between two leaves: degrees 5, 2, 2, 1, 1, 1.
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(0, 4);
        g.AddVertex(-4, 0);
        g.AddVertex(0, -4);
        g.AddVertex(3, 3);
        for (var v = 1; v <= 5; v++)
        {
            g.AddEdge(0, v);
        }

        g.AddEdge(1, 2);

        foreach (IGraphView view in new IGraphView[] { g.Engine, g.ToFrozen().Engine, g.ToFrozen(NeighborIndexKind.Precomputed).Engine })
        {
            var order = view.VerticesByOutDegree().ToArray();
            Assert.Equal(Enumerable.Range(0, 6), order.Order());
            Assert.Equal([1, 1, 1, 2, 2, 5], order.Select(v => view.OutNeighborSpan(v).Length));
        }
    }

    private static GeometricGraph Square()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 1);
        g.AddVertex(0, 0);
        g.AddVertex(0.5m, 0);
        g.AddVertex(1, 1);
        g.AddVertex(0, 1);
        g.AddEdge(0, 1);
        g.AddEdge(1, 2);
        g.AddEdge(2, 3);
        g.AddEdge(3, 0);
        return g;
    }
}
