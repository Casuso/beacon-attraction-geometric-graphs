using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// The greedy cover on the frozen copies of the scenarios of about 50,000 to 100,000 vertices,
/// sequentially (<see cref="Threads"/> 1) and on 2, 4 and 8 threads. A call takes up to a few
/// seconds, so a full run takes long: filter it to the scenarios of interest. The minimum cover
/// has no benchmark here: it computes a beacon tree per vertex, and its search can run for
/// minutes (docs/PERFORMANCE.md, "C#", "Covers").
/// </summary>
public class GreedyCoverBenchmarks
{
    private IAttractionGraph _graph = null!;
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
        _parallel = Threads == 1 ? null : new ParallelOptions { MaxDegreeOfParallelism = Threads };
    }

    [Benchmark]
    public int GreedyCover() => _graph.GreedyCover(parallel: _parallel).Beacons.Count;
}
