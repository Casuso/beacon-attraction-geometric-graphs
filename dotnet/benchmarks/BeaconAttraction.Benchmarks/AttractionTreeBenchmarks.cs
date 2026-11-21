using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Phases 2 and 4: the attracted tree of the family's central beacon, sequentially
/// (<see cref="Threads"/> 1) and in parallel on 2, 4 and 8 threads. The same class runs on
/// each branch that implements the parallel reverse search differently.
/// </summary>
public class AttractionTreeBenchmarks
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
    public int BeaconTree() => _graph.AttractionBeaconTree(_beacon, _parallel).Vertices.Count;
}
