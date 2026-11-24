using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// The vertex kernel and <c>IsInKernel</c> on the frozen copies of the scenarios of about
/// 2,000 vertices (a kernel costs up to V² steps), sequentially (<see cref="Threads"/> 1) and
/// on 2, 4 and 8 threads. On the line every vertex is in the kernel (the worst case); on the
/// grid and the random geometric graphs most candidates fail early.
/// </summary>
public class KernelBenchmarks
{
    private IAttractionGraph _graph = null!;
    private int _beacon;
    private ParallelOptions? _parallel;

    [ParamsSource(nameof(Scenarios))]
    public string Scenario { get; set; } = "line-2k";

    [Params(1, 2, 4, 8)]
    public int Threads { get; set; }

    public static IEnumerable<string> Scenarios => QueryScenarios.Small;

    [GlobalSetup]
    public void Setup()
    {
        _graph = Benchmarks.Scenario.Frozen(Scenario);
        _beacon = Benchmarks.Scenario.Load(Scenario).Beacons[0];
        _parallel = Threads == 1 ? null : new ParallelOptions { MaxDegreeOfParallelism = Threads };
    }

    [Benchmark]
    public int Kernel() => _graph.Kernel(_parallel).Count;

    [Benchmark]
    public bool IsInKernel() => _graph.IsInKernel(_beacon, _parallel);
}
