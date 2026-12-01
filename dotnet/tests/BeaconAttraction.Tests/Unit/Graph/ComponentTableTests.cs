namespace BeaconAttraction.Tests.Unit.Graph;

/// <summary>
/// The components of a graph (MODEL.md §6), and those a frozen graph keeps, with the vertices
/// reached by all of each (§9, "Components").
/// </summary>
public class ComponentTableTests
{
    [Fact]
    public void Directed_EachComponentKeepsItsSinkPart_OrNoneWhenItHasTwo()
    {
        var table = ThreeComponents().ToFrozen().Engine.KeptComponents;

        Assert.Equal(3, table.ComponentCount);
        Assert.Equal([0, 1, 0, 2, 1, 0, 2, 2], Enumerable.Range(0, 8).Select(table.ComponentNumber));   // in the order of their smallest vertex
        Assert.Equal([0, 2, 5], table.ComponentVertices(0).ToArray());
        Assert.Equal([1, 4], table.ComponentVertices(1).ToArray());
        Assert.Equal([3, 6, 7], table.ComponentVertices(2).ToArray());
        Assert.Equal([2, 5], table.ReachedByAll(0).ToArray());   // 0 reaches 2, and no arc leaves {2, 5}
        Assert.Equal([4], table.ReachedByAll(1).ToArray());
        Assert.True(table.ReachedByAll(2).IsEmpty);              // {3} and {7} are both sink parts
        Assert.Equal([2, 4, 5], Enumerable.Range(0, 8).Where(table.IsReachedByAll));
    }

    [Fact]
    public void Undirected_EveryVertexIsReachedByAll()
    {
        var table = ThreeComponents().ToUndirected().ToFrozen().Engine.KeptComponents;

        Assert.Equal([0, 1, 0, 2, 1, 0, 2, 2], Enumerable.Range(0, 8).Select(table.ComponentNumber));
        Assert.Equal([3, 6, 7], table.ComponentVertices(2).ToArray());
        Assert.Equal([3, 6, 7], table.ReachedByAll(2).ToArray());
        Assert.All(Enumerable.Range(0, 8), v => Assert.True(table.IsReachedByAll(v)));
    }

    [Fact]
    public void EmptyGraph_HasNoComponents()
    {
        var table = new DirectedGeometricGraph(2, 0).ToFrozen().Engine.KeptComponents;

        Assert.Equal(0, table.ComponentCount);
    }

    [Fact]
    public void MutableGraph_KeepsNoComponents_AndFindsTheSameOnes()
    {
        var d = ThreeComponents();
        var frozen = d.ToFrozen();
        var mutableTable = d.Components();
        var frozenTable = frozen.Components();

        Assert.Null(d.Engine.KeptComponents);
        Assert.Same(frozen.Engine.KeptComponents, frozenTable);
        Assert.Equal(frozenTable.ComponentCount, mutableTable.ComponentCount);
        for (var c = 0; c < frozenTable.ComponentCount; c++)
        {
            Assert.Equal(frozenTable.ComponentVertices(c).ToArray(), mutableTable.ComponentVertices(c).ToArray());
        }

        Assert.Equal(frozen.Engine.Component(6).ToArray(), d.Engine.Component(6).ToArray().Order());
    }

    [Fact]
    public void MutableGraph_GivesATableThatLaterChangesLeaveAsItWas()
    {
        var d = ThreeComponents();
        var table = d.Components();

        d.AddArc(5, 1);   // joins the first two components
        d.AddVertex(40, 40);

        Assert.Equal(3, table.ComponentCount);
        Assert.Equal([1, 4], table.ComponentVertices(1).ToArray());
        Assert.Equal(3, d.Components().ComponentCount);   // {0, 1, 2, 4, 5}, {3, 6, 7} and {8}
        Assert.Equal([0, 1, 2, 4, 5], d.Components().ComponentVertices(0).ToArray());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(8)]
    public void UnknownVertex_IsRejected(int vertex)
    {
        var table = ThreeComponents().Components();

        Assert.Throws<ArgumentOutOfRangeException>(() => table.ComponentNumber(vertex));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void UnknownComponentNumber_IsRejected(int componentNumber)
    {
        var table = ThreeComponents().ToFrozen().Components();

        Assert.Throws<ArgumentOutOfRangeException>(() => table.ComponentVertices(componentNumber));
    }

    /// <summary>
    /// The street of MODEL.md §6, result 5, with a fourth vertex joined to it by an arc out of it:
    /// the sink part is then <c>{3}</c>, so a frozen copy answers false at once for the street's
    /// vertices, and the mutable graph, which tests them, agrees.
    /// </summary>
    [Fact]
    public void FrozenCopy_AnswersTheKernelTestsAsTheMutableGraph()
    {
        var d = new DirectedGeometricGraph(2, 0);
        d.AddVertex(0, 0);
        d.AddVertex(4, 0);
        d.AddVertex(8, 0);
        d.AddVertex(4, 3);
        d.AddArc(0, 1);
        d.AddArc(1, 2);
        d.AddArc(2, 1);
        d.AddArc(1, 3);
        var f = d.ToFrozen();

        Assert.Equal([3], f.Engine.KeptComponents.ReachedByAll(0).ToArray());
        for (var b = 0; b < d.VertexCount; b++)
        {
            Assert.Equal(d.IsInKernel(b), f.IsInKernel(b));
            Assert.Equal(d.IsInComponentKernel(b), f.IsInComponentKernel(b));
        }

        Assert.Equal(d.Kernel(), f.Kernel());
    }

    /// <summary>
    /// Three components with interleaved ids, the class's example: <c>{0, 2, 5}</c> with the
    /// arcs <c>0→2</c>, <c>2→5</c>, <c>5→2</c>; <c>{1, 4}</c> with <c>1→4</c>; and
    /// <c>{3, 6, 7}</c> with <c>6→3</c>, <c>6→7</c>.
    /// </summary>
    private static DirectedGeometricGraph ThreeComponents()
    {
        var d = new DirectedGeometricGraph(2, 0);
        foreach (var (x, y) in new[] { (0, 0), (10, 0), (2, 4), (20, 0), (12, 5), (4, 9), (24, 6), (30, 1) })
        {
            d.AddVertex(x, y);
        }

        foreach (var (u, v) in new[] { (0, 2), (2, 5), (5, 2), (1, 4), (6, 3), (6, 7) })
        {
            d.AddArc(u, v);
        }

        return d;
    }
}
