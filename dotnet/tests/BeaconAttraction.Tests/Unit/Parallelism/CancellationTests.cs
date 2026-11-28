namespace BeaconAttraction.Tests.Unit.Parallelism;

/// <summary>
/// A query given a cancelled token in its options throws (docs/CSHARP-API.md, "Parallel
/// execution"), whether its loops run in parallel or sequentially. The 3 × 3 grid is below every
/// parallel threshold, so its loops run sequentially; the 40 × 40 grid (1,600 vertices) is above
/// them.
/// </summary>
public class CancellationTests
{
    private static readonly string[] _queries =
    [
        "ToFrozen", "AttractionTree", "AttractionBeaconTree", "AttractionForest",
        "Kernel", "IsInKernel", "ComponentKernel", "IsInComponentKernel", "MinimumCover",
        "GreedyCover",
    ];

    public static TheoryData<string, int, int> Cases()
    {
        var cases = new TheoryData<string, int, int>();
        foreach (var query in _queries)
        {
            foreach (var side in new[] { 3, 40 })
            {
                foreach (var threads in new[] { 1, -1 })   // -1: as many as the scheduler allows
                {
                    cases.Add(query, side, threads);
                }
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Query_WithACancelledToken_Throws(string query, int side, int threads)
    {
        var (g, center) = KingGrid(side);
        using var source = new CancellationTokenSource();
        source.Cancel();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = source.Token };

        Assert.Throws<OperationCanceledException>(() => Run(g, query, center, parallel));
    }

    /// <summary>The queries again, on a 20 × 20 grid whose steps are precomputed: their plain loops check the token too.</summary>
    public static TheoryData<string, int> PrecomputedCases()
    {
        var cases = new TheoryData<string, int>();
        foreach (var query in _queries.Where(q => q != "ToFrozen"))
        {
            foreach (var threads in new[] { 1, -1 })
            {
                cases.Add(query, threads);
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(PrecomputedCases))]
    public void QueryOnPrecomputedSteps_WithACancelledToken_Throws(string query, int threads)
    {
        var (g, center) = KingGrid(20);
        var frozen = g.ToFrozen(NeighborIndexKind.Precomputed);
        using var source = new CancellationTokenSource();
        source.Cancel();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = source.Token };

        Assert.Throws<OperationCanceledException>(() => Run(frozen, query, center, parallel));
    }

    [Fact]
    public void Precomputing_WithACancelledToken_Throws()
    {
        var (g, _) = KingGrid(20);
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            g.ToFrozen(NeighborIndexKind.Precomputed, new ParallelOptions { CancellationToken = source.Token }));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(40)]
    public void Query_WithATokenNotCancelled_GivesTheSequentialResult(int side)
    {
        var (g, center) = KingGrid(side);
        using var source = new CancellationTokenSource();
        var parallel = new ParallelOptions { CancellationToken = source.Token };

        Assert.Equal(g.Kernel(), g.Kernel(parallel));
        Assert.Equal(g.IsInKernel(center), g.IsInKernel(center, parallel));
        Assert.Equal(g.AttractionBeaconTree(center).Vertices.ToArray(), g.AttractionBeaconTree(center, parallel).Vertices.ToArray());
    }

    private static object Run(IGeometricGraph g, string query, int center, ParallelOptions parallel) => query switch
    {
        "ToFrozen" => ((GeometricGraph)g).ToFrozen(parallel: parallel),
        "AttractionTree" => g.AttractionTree(center, 0, parallel),
        "AttractionBeaconTree" => g.AttractionBeaconTree(center, parallel),
        "AttractionForest" => g.AttractionForest(center, parallel),
        "Kernel" => g.Kernel(parallel),
        "IsInKernel" => g.IsInKernel(center, parallel),
        "ComponentKernel" => g.ComponentKernel(center, parallel),
        "IsInComponentKernel" => g.IsInComponentKernel(center, parallel),
        "MinimumCover" => g.MinimumCover(parallel: parallel),
        "GreedyCover" => g.GreedyCover(parallel: parallel),
        _ => throw new ArgumentException($"Unknown query '{query}'.", nameof(query)),
    };

    /// <summary>
    /// A side × side king's grid at whole coordinates, each point joined to its 8 neighbors
    /// (no point lies inside an edge), and its center vertex.
    /// </summary>
    private static (GeometricGraph Graph, int Center) KingGrid(int side)
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0, validate: false);
        for (var row = 0; row < side; row++)
        {
            for (var column = 0; column < side; column++)
            {
                g.AddVertex(column, row);
            }
        }

        for (var u = 0; u < g.VertexCount; u++)
        {
            var (row, column) = Math.DivRem(u, side);
            foreach (var (rowOffset, columnOffset) in new[] { (0, 1), (1, -1), (1, 0), (1, 1) })
            {
                var neighborRow = row + rowOffset;
                var neighborColumn = column + columnOffset;
                if (neighborRow < side && neighborColumn >= 0 && neighborColumn < side)
                {
                    g.AddEdge(u, (neighborRow * side) + neighborColumn);
                }
            }
        }

        return (g, ((side / 2) * side) + (side / 2));
    }
}
