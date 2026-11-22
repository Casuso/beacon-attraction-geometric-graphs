using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Phase 4: <c>ToFrozen</c>, sequentially (<see cref="Threads"/> 1) and on 2, 4 and 8 threads:
/// the copy and the index build (circular in 2D, cone k-d tree in 3D).
/// </summary>
public class ToFrozenBenchmarks
{
    private GeometricGraph _source = null!;
    private ParallelOptions? _parallel;

    [Params("grid2d", "grid3d", "rgg-dense")]
    public string Family { get; set; } = "grid2d";

    [Params(1, 2, 4, 8)]
    public int Threads { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        (_source, _) = GraphFamilies.Mutable(Family);
        _parallel = Threads == 1 ? null : new ParallelOptions { MaxDegreeOfParallelism = Threads };
    }

    [Benchmark]
    public int ToFrozen() => _source.ToFrozen(parallel: _parallel).VertexCount;
}
