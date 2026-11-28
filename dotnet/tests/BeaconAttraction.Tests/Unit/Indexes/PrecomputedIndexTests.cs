using BeaconAttraction.Indexes;

namespace BeaconAttraction.Tests.Unit.Indexes;

public class PrecomputedIndexTests
{
    [Fact]
    public void Steps_AreStoredAsTheDocumentedCodes_AndReadBack()
    {
        // (step, code): docs/CSHARP-API.md, "Neighbor indexes".
        var cases = new (Step Step, int Code)[]
        {
            (new Step(StepKind.Moves, 0), 0),
            (new Step(StepKind.Moves, 7), 7),
            (Step.Of(StepKind.AtBeacon), -1),
            (Step.Of(StepKind.Tie), -2),
            (Step.Of(StepKind.NoDescent), -3),
            (new Step(StepKind.DeadPoint, 0), -4),
            (new Step(StepKind.DeadPoint, 7), -11),
            (new Step(StepKind.Moves, int.MaxValue), int.MaxValue),
            (new Step(StepKind.DeadPoint, int.MaxValue - 3), int.MinValue),
        };

        foreach (var (step, code) in cases)
        {
            Assert.Equal(code, PrecomputedIndex.Encode(step));
            Assert.Equal(step, PrecomputedIndex.Decode(code));
        }
    }

    [Fact]
    public void Precomputed_IsChosenAtFreezing_AndKeepsTheNeighborOrder()
    {
        var g = Square();

        var automatic = g.ToFrozen();
        var precomputed = g.ToFrozen(NeighborIndexKind.Precomputed);

        Assert.IsType<CircularIndex>(automatic.Engine.NeighborIndex);
        Assert.IsType<PrecomputedIndex>(precomputed.Engine.NeighborIndex);
        for (var u = 0; u < g.VertexCount; u++)
        {
            Assert.Equal(automatic.Neighbors(u), precomputed.Neighbors(u));   // the angular order of 2D copies
        }
    }

    [Fact]
    public void UndefinedIndexKind_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Square().ToFrozen((NeighborIndexKind)7));
    }

    [Fact]
    public void EmptyGraph_HasNoRows()
    {
        var f = new GeometricGraph(dimension: 2, decimals: 0).ToFrozen(NeighborIndexKind.Precomputed);

        Assert.Equal(0, f.VertexCount);
        Assert.Empty(f.Kernel());
    }

    /// <summary>A square with one diagonal.</summary>
    private static GeometricGraph Square()
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0);
        g.AddVertex(0, 0);
        g.AddVertex(4, 0);
        g.AddVertex(4, 4);
        g.AddVertex(0, 4);
        g.AddEdge(0, 1);
        g.AddEdge(1, 2);
        g.AddEdge(2, 3);
        g.AddEdge(3, 0);
        g.AddEdge(0, 2);
        return g;
    }
}
