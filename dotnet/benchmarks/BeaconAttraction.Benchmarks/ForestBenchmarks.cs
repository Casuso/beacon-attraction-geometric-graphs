using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Phase 4: the attraction forest of the family's central beacon, sequentially
/// (<see cref="Threads"/> 1) and on 2, 4 and 8 threads.
/// </summary>
public class ForestBenchmarks
{
    private FrozenGeometricGraph _graph = null!;
    private int _beacon;
    private ParallelOptions? _parallel;

    [Params("grid2d", "grid3d", "rgg-dense", "rgg-sparse", "cycle")]
    public string Family { get; set; } = "grid2d";

    [Params(1, 2, 4, 8)]
    public int Threads { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        (_graph, _beacon) = GraphFamilies.Frozen(Family);
        _parallel = Threads == 1 ? null : new ParallelOptions { MaxDegreeOfParallelism = Threads };
    }

    [Benchmark]
    public int Forest() => _graph.AttractionForest(_beacon, _parallel).Trees.Count;
}
