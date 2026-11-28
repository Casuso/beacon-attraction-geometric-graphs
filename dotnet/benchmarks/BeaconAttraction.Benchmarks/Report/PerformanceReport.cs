using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// The C# numbers of docs/PERFORMANCE.md: what a user's calls cost on the shared scenarios
/// (scenarios/README.md), up to about a million vertices. Each time is the median of several
/// runs after a warm-up, measured with a stopwatch: on graphs this size a single call takes
/// milliseconds to seconds, and BenchmarkDotNet's many iterations would take hours. Prints
/// markdown tables.
/// </summary>
/// <remarks>
/// Run from <c>dotnet/</c>:
/// <c>dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- report</c>,
/// after generating the scenarios (<c>python3 tools/scenarios/build.py</c>).
/// </remarks>
internal static class PerformanceReport
{
    /// <summary>The scenarios of the main table: about 100,000 vertices and up.</summary>
    private static readonly string[] _large =
    [
        "king-grid-90k",
        "random-geometric-2d-100k",
        "random-geometric-3d-50k",
        "grid-3d-64k",
        "directed-random-geometric-2d-100k",
        "king-grid-1m",
        "random-geometric-2d-1m",
        "grid-3d-216k",
        "directed-random-geometric-2d-1m",
    ];

    /// <summary>The scenarios of the kernel table: about 2,000 vertices (a kernel costs up to V² steps).</summary>
    private static readonly string[] _small = ["line-2k", "king-grid-2k", "random-geometric-2d-2k", "directed-random-geometric-2d-2k"];

    private static readonly ParallelOptions _eight = new() { MaxDegreeOfParallelism = 8 };

    /// <summary>The time limit of the minimum cover's search, which can take far longer on a graph without a kernel vertex.</summary>
    private static readonly TimeSpan _searchLimit = TimeSpan.FromSeconds(10);

    public static void Run(string[] only)
    {
        WarmUp();
        Console.WriteLine($"{RuntimeInformation.OSDescription}, {RuntimeInformation.OSArchitecture}, " +
                          $"{Environment.ProcessorCount} logical cores, {RuntimeInformation.FrameworkDescription}");
        Console.WriteLine();
        Console.WriteLine("| Scenario | Vertices | Links | Build, validated | ToFrozen 1 / 8 threads | Forest 1 / 8 | Beacon tree 1 / 8 | Tree size | Path | IsInKernel | Forest, mutable |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|");
        foreach (var name in _large.Where(n => only.Length == 0 || only.Contains(n)))
        {
            LargeRow(name);
        }

        Console.WriteLine();
        Console.WriteLine("| Scenario | Vertices | Links | Kernel 1 / 8 threads | Kernel size | IsInKernel | Precomputed: ToFrozen 8 threads | Precomputed: Kernel 1 / 8 |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|--:|--:|");
        foreach (var name in _small.Where(n => only.Length == 0 || only.Contains(n)))
        {
            SmallRow(name);
        }

        Console.WriteLine();
        Console.WriteLine("| Scenario | Vertices | Links | MinimumCover 1 / 8 threads | Minimum | GreedyCover 1 / 8 threads | Greedy |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|--:|");
        foreach (var name in _small.Concat(_large).Where(n => only.Length == 0 || only.Contains(n)))
        {
            CoverRow(name, minimum: _small.Contains(name));
        }
    }

    private static void LargeRow(string name)
    {
        var scenario = Scenario.Load(name);
        var runs = scenario.VertexCount >= 500_000 ? 3 : 5;
        var beacon = scenario.Beacons[0];

        var build = Median(1, () => scenario.Build(validate: true));
        var mutable = scenario.Build(validate: false);
        var toFrozen = Median(runs, () => Freeze(mutable, parallel: null));
        var toFrozenEight = Median(runs, () => Freeze(mutable, _eight));
        var frozen = Freeze(mutable, _eight);

        var forest = Median(runs, () => frozen.AttractionForest(beacon));
        var forestEight = Median(runs, () => frozen.AttractionForest(beacon, _eight));
        var tree = Median(runs, () => frozen.AttractionBeaconTree(beacon));
        var treeEight = Median(runs, () => frozen.AttractionBeaconTree(beacon, _eight));
        var treeSize = frozen.AttractionBeaconTree(beacon).Vertices.Count;
        var path = Median(runs * 20, () => frozen.AttractionPath(beacon, scenario.Beacons[1]));
        var isInKernel = Median(runs * 20, () => frozen.IsInKernel(beacon));
        var mutableForest = Median(Math.Min(runs, 3), () => mutable.AttractionForest(beacon));

        Console.WriteLine($"| `{name}` | {scenario.VertexCount:N0} | {scenario.Links.Length:N0} | {Time(build)} | " +
                          $"{Time(toFrozen)} / {Time(toFrozenEight)} | {Time(forest)} / {Time(forestEight)} | " +
                          $"{Time(tree)} / {Time(treeEight)} | {treeSize:N0} | {Time(path)} | {Time(isInKernel)} | {Time(mutableForest)} |");
    }

    private static void SmallRow(string name)
    {
        var scenario = Scenario.Load(name);
        var mutable = scenario.Build(validate: false);
        var frozen = Freeze(mutable, _eight);
        var kernel = Median(5, () => frozen.Kernel());
        var kernelEight = Median(5, () => frozen.Kernel(_eight));
        var isInKernel = Median(50, () => frozen.IsInKernel(scenario.Beacons[0]));
        var precomputing = Median(3, () => Freeze(mutable, _eight, NeighborIndexKind.Precomputed));
        var precomputed = Freeze(mutable, _eight, NeighborIndexKind.Precomputed);
        var lookupKernel = Median(5, () => precomputed.Kernel());
        var lookupKernelEight = Median(5, () => precomputed.Kernel(_eight));
        Console.WriteLine($"| `{name}` | {scenario.VertexCount:N0} | {scenario.Links.Length:N0} | " +
                          $"{Time(kernel)} / {Time(kernelEight)} | {frozen.Kernel().Count:N0} | {Time(isInKernel)} | " +
                          $"{Time(precomputing)} | {Time(lookupKernel)} / {Time(lookupKernelEight)} |");
    }

    /// <summary>
    /// The covers of one scenario: the minimum cover only on the small scenarios (it computes a
    /// beacon tree per vertex), with its search stopped at <see cref="_searchLimit"/>, and the
    /// greedy cover on all. A call on the large scenarios takes seconds, so they get fewer runs.
    /// </summary>
    private static void CoverRow(string name, bool minimum)
    {
        var scenario = Scenario.Load(name);
        var frozen = Freeze(scenario.Build(validate: false), _eight);
        var runs = scenario.VertexCount >= 500_000 ? 1 : 3;
        var minimumColumns = "— | —";
        if (minimum)
        {
            var exact = Median(runs, () => frozen.MinimumCover(_searchLimit));
            var exactEight = Median(runs, () => frozen.MinimumCover(_searchLimit, _eight));
            var minimumCover = frozen.MinimumCover(_searchLimit, _eight);
            var size = $"{minimumCover.Beacons.Count:N0}";
            if (!minimumCover.IsOptimal)
            {
                size += $" (≥ {minimumCover.LowerBound:N0})";   // the search stopped at the limit
            }

            minimumColumns = $"{Time(exact)} / {Time(exactEight)} | {size}";
        }

        var greedy = Median(runs, () => frozen.GreedyCover());
        var greedyEight = Median(runs, () => frozen.GreedyCover(parallel: _eight));
        var greedyCover = frozen.GreedyCover(parallel: _eight);
        Console.WriteLine($"| `{name}` | {scenario.VertexCount:N0} | {scenario.Links.Length:N0} | {minimumColumns} | " +
                          $"{Time(greedy)} / {Time(greedyEight)} | {greedyCover.Beacons.Count:N0} |");
    }

    /// <summary>
    /// Runs every measured call on a few small scenarios first. .NET compiles a method quickly
    /// at first and optimizes it in the background once it runs often, so without this the
    /// first measurements would time partly unoptimized code.
    /// </summary>
    private static void WarmUp()
    {
        foreach (var name in new[] { "king-grid-2k", "directed-random-geometric-2d-2k", "grid-3d-64k" })
        {
            var scenario = Scenario.Load(name);
            var beacon = scenario.Beacons[0];
            for (var i = 0; i < 5; i++)
            {
                var mutable = scenario.Build(validate: true);
                var frozen = Freeze(mutable, parallel: null);
                Freeze(mutable, _eight);
                frozen.AttractionForest(beacon);
                frozen.AttractionForest(beacon, _eight);
                frozen.AttractionBeaconTree(beacon);
                frozen.AttractionBeaconTree(beacon, _eight);
                frozen.AttractionPath(beacon, scenario.Beacons[1]);
                frozen.IsInKernel(beacon);
                mutable.AttractionForest(beacon);
            }
        }

        Thread.Sleep(1000);   // the background compiler's turn
    }

    private static IAttractionGraph Freeze(IAttractionGraph graph, ParallelOptions? parallel, NeighborIndexKind index = NeighborIndexKind.Automatic) => graph switch
    {
        GeometricGraph g => g.ToFrozen(index, parallel),
        DirectedGeometricGraph d => d.ToFrozen(index, parallel),
        _ => throw new InvalidOperationException($"Not a mutable graph: {graph}."),
    };

    /// <summary>The median time of <paramref name="runs"/> calls, after one call to warm up.</summary>
    private static TimeSpan Median(int runs, Func<object> call)
    {
        call();
        var times = new List<TimeSpan>();
        for (var i = 0; i < runs; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var watch = Stopwatch.StartNew();
            call();
            times.Add(watch.Elapsed);
        }

        times.Sort();
        return times[times.Count / 2];
    }

    private static string Time(TimeSpan t) => t.TotalMilliseconds switch
    {
        < 0.01 => $"{t.TotalMicroseconds:N1} µs",
        < 1 => $"{t.TotalMicroseconds:N0} µs",
        < 100 => $"{t.TotalMilliseconds:N1} ms",
        < 1000 => $"{t.TotalMilliseconds:N0} ms",
        _ => $"{t.TotalSeconds:N2} s",
    };
}
