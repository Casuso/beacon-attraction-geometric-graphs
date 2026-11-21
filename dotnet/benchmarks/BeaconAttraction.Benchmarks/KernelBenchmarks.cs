using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Phase 4: the vertex kernel and <c>IsInKernel</c>, sequentially (<see cref="Threads"/> 1) and
/// on 2, 4 and 8 threads, on graphs of about 2,000 vertices (a kernel costs up to V² steps).
/// On the line every vertex is in the kernel (the worst case); on the grid and the random
/// geometric graph most candidates fail early.
/// </summary>
public class KernelBenchmarks
{
    private FrozenGeometricGraph _graph = null!;
    private int _beacon;
    private ParallelOptions? _parallel;

    [Params("line", "grid2d", "rgg-dense")]
    public string Family { get; set; } = "line";

    [Params(1, 2, 4, 8)]
    public int Threads { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        (_graph, _beacon) = GraphFamilies.Frozen(Family, size: Family == "line" ? 1.0 : 0.02);
        _parallel = Threads == 1 ? null : new ParallelOptions { MaxDegreeOfParallelism = Threads };
    }

    [Benchmark]
    public int Kernel() => _graph.Kernel(_parallel).Count;

    [Benchmark]
    public bool IsInKernel() => _graph.IsInKernel(_beacon, _parallel);
}
