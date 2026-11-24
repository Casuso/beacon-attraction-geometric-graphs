using BeaconAttraction.Indexes;
using BeaconAttraction.Parallelism;
using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Phase 1: where a parallel loop starts to beat a plain one. A loop of <see cref="Count"/>
/// items, each costing <see cref="ItemSteps"/> steepest steps (on the 2D grid, toward its
/// center), run by <see cref="ParallelLoop"/> forced to go parallel (minimum 0) on all cores,
/// against the same loop sequentially. Each thread creates its own search, as the library does.
/// About 1 step is a forest item or an <c>IsInKernel</c> witness, about 8 a vertex of a tree
/// level or a failing kernel candidate, 64 a heavier kernel candidate.
/// </summary>
public class ParallelOverheadBenchmarks
{
    private static readonly ParallelOptions _allCores = new();

    private FrozenGraph _graph = null!;
    private int _beacon;
    private NeighborSearch<Int128> _search = null!;
    private int[] _results = [];

    [Params(8, 16, 32, 64, 128, 256, 512, 1024, 2048)]
    public int Count { get; set; }

    [Params(1, 8, 64)]
    public int ItemSteps { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var (graph, beacon) = GraphFamilies.Frozen("grid2d");
        _graph = graph.Engine;
        _beacon = beacon;
        _search = _graph.NeighborIndex.CreateSearch<Int128>(beacon);
        _results = new int[Count];
    }

    [Benchmark(Baseline = true)]
    public int Sequential()
    {
        for (var i = 0; i < Count; i++)
        {
            _results[i] = Item(i, _search);
        }

        return _results[^1];
    }

    [Benchmark]
    public int Parallel()
    {
        ParallelLoop.For(
            Count,
            _allCores,
            () => _graph.NeighborIndex.CreateSearch<Int128>(_beacon),
            (i, search) => _results[i] = Item(i, search),
            minParallelCount: 0);
        return _results[^1];
    }

    /// <summary>Item <paramref name="i"/>: the steps of <see cref="ItemSteps"/> consecutive vertices, its own.</summary>
    private int Item(int i, NeighborSearch<Int128> search)
    {
        var sum = 0;
        for (var k = 0; k < ItemSteps; k++)
        {
            sum += search.Steepest(((i * ItemSteps) + k) % _graph.VertexCount).Next;
        }

        return sum;
    }
}
