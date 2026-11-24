using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// <c>ToFrozen</c> on the scenario's mutable graph (scenarios/README.md), sequentially
/// (<see cref="Threads"/> 1) and on 2, 4 and 8 threads: the copy and the index build (the
/// circular order in 2D, the cone k-d tree from 3D on).
/// </summary>
public class ToFrozenBenchmarks
{
    private IAttractionGraph _source = null!;
    private ParallelOptions? _parallel;

    [ParamsSource(nameof(Scenarios))]
    public string Scenario { get; set; } = "king-grid-90k";

    [Params(1, 2, 4, 8)]
    public int Threads { get; set; }

    public static IEnumerable<string> Scenarios => QueryScenarios.Large;

    [GlobalSetup]
    public void Setup()
    {
        _source = Benchmarks.Scenario.Load(Scenario).Build(validate: false);
        _parallel = Threads == 1 ? null : new ParallelOptions { MaxDegreeOfParallelism = Threads };
    }

    [Benchmark]
    public int ToFrozen() => _source switch
    {
        GeometricGraph g => g.ToFrozen(parallel: _parallel).VertexCount,
        DirectedGeometricGraph d => d.ToFrozen(parallel: _parallel).VertexCount,
        _ => throw new InvalidOperationException($"Not a mutable graph: {_source}."),
    };
}
