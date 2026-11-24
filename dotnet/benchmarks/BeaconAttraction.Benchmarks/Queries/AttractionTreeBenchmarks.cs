using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// The attracted tree of the scenario's central beacon (scenarios/README.md), on its frozen
/// copy, sequentially (<see cref="Threads"/> 1) and on 2, 4 and 8 threads.
/// </summary>
public class AttractionTreeBenchmarks
{
    private IAttractionGraph _graph = null!;
    private int _beacon;
    private ParallelOptions? _parallel;

    [ParamsSource(nameof(Scenarios))]
    public string Scenario { get; set; } = "king-grid-90k";

    [Params(1, 2, 4, 8)]
    public int Threads { get; set; }

    public static IEnumerable<string> Scenarios => QueryScenarios.Large;

    [GlobalSetup]
    public void Setup()
    {
        _graph = Benchmarks.Scenario.Frozen(Scenario);
        _beacon = Benchmarks.Scenario.Load(Scenario).Beacons[0];
        _parallel = Threads == 1 ? null : new ParallelOptions { MaxDegreeOfParallelism = Threads };
    }

    [Benchmark]
    public int BeaconTree() => _graph.AttractionBeaconTree(_beacon, _parallel).Vertices.Count;
}
