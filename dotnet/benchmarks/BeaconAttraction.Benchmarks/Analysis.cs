using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Measurements that are counts or shares rather than timings of one call, printed as tables
/// (<c>dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- analyze</c>):
/// the shape of each family, where failing kernel candidates fail, the share of the forest's
/// time spent on dead points, where the forest's time goes, and the trees' times. Times use a
/// stopwatch (median of several runs), so they are approximate. Run it with
/// <c>DOTNET_gcServer=1</c> to compare with the server garbage collector.
/// </summary>
internal static class Analysis
{
    public static void Run()
    {
        Families();
        WitnessPositions();
        DeadPoints();
        ForestBreakdown();
        TreeTimes();
    }

    /// <summary>The families' sizes, degrees and indexes, and the shape of the central beacon's tree.</summary>
    private static void Families()
    {
        Console.WriteLine("## Families (size 1)");
        Console.WriteLine();
        Console.WriteLine("| Family | Vertices | Edges | Mean degree | Index | Beacon tree | Levels | Widest level | Levels ≥ 64 |");
        Console.WriteLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var family in new[] { "grid2d", "grid3d", "rgg-dense", "rgg-sparse", "cycle", "line" })
        {
            var (graph, beacon) = GraphFamilies.Frozen(family);
            var tree = graph.AttractionBeaconTree(beacon);
            var widths = LevelWidths(tree);
            var index = graph.Engine.NeighborIndex.GetType().Name;
            Console.WriteLine(Invariant(
                $"| {family} | {graph.VertexCount:N0} | {graph.EdgeCount:N0} | {2.0 * graph.EdgeCount / graph.VertexCount:F1} | {index} | {tree.Vertices.Count:N0} | {widths.Count:N0} | {widths.DefaultIfEmpty(0).Max():N0} | {widths.Count(w => w >= 64):N0} |"));
        }

        Console.WriteLine();
    }

    /// <summary>
    /// For each candidate of a small graph, the position (in the order <c>IsInKernel</c> tries
    /// them: fewest edges first) of the first witness whose step does not move. Kernel members
    /// pass every witness.
    /// </summary>
    private static void WitnessPositions()
    {
        Console.WriteLine("## Where kernel candidates fail (IsInKernel order, fewest edges first)");
        Console.WriteLine();
        Console.WriteLine("| Family | Vertices | In kernel | Failing: median position | 90% | 99% | Max | Failing after 128 |");
        Console.WriteLine("|---|---|---|---|---|---|---|---|");
        foreach (var family in new[] { "grid2d", "rgg-dense", "rgg-sparse", "cycle", "line" })
        {
            var (graph, _) = GraphFamilies.Frozen(family, size: family == "line" ? 1.0 : 0.02);
            var view = graph.Engine;
            var witnesses = Enumerable.Range(0, graph.VertexCount).OrderBy(v => view.OutNeighborSpan(v).Length).ToArray();
            var positions = new List<int>();
            var members = 0;
            foreach (var b in Enumerable.Range(0, graph.VertexCount))
            {
                var search = view.NeighborIndex.CreateSearch<Int128>(b);
                var position = Array.FindIndex(witnesses, v => v != b && search.Steepest(v).Kind != StepKind.Moves);
                if (position < 0)
                {
                    members++;
                }
                else
                {
                    positions.Add(position);
                }
            }

            positions.Sort();
            string At(double q) => positions.Count == 0 ? "—" : positions[(int)Math.Min(positions.Count - 1, q * positions.Count)].ToString(CultureInfo.InvariantCulture);
            Console.WriteLine(Invariant(
                $"| {family} | {graph.VertexCount:N0} | {members:N0} | {At(0.5)} | {At(0.9)} | {At(0.99)} | {(positions.Count == 0 ? "—" : positions[^1].ToString(CultureInfo.InvariantCulture))} | {positions.Count(p => p >= 128):N0} |"));
        }

        Console.WriteLine();
    }

    /// <summary>
    /// The forest's dead points: how many there are, and the time to compute them all (as the
    /// forest's sequential phase does) against the whole forest, sequential and on 8 threads.
    /// </summary>
    private static void DeadPoints()
    {
        Console.WriteLine("## Dead points in the forest (central beacon)");
        Console.WriteLine();
        Console.WriteLine("| Family | Trees | Dead points | Forest, sequential | Forest, 8 threads | Dead points | Share of sequential | Share of 8 threads |");
        Console.WriteLine("|---|---|---|---|---|---|---|---|");
        var eight = new ParallelOptions { MaxDegreeOfParallelism = 8 };
        foreach (var family in new[] { "grid2d", "grid3d", "rgg-dense", "rgg-sparse", "cycle" })
        {
            var (graph, beacon) = GraphFamilies.Frozen(family);
            var forest = graph.AttractionForest(beacon);
            var dead = forest.Ends.OfType<DeadPointEnd>().Select(d => d.Segment).ToList();
            var sequential = Median(() => graph.AttractionForest(beacon));
            var parallel = Median(() => graph.AttractionForest(beacon, eight));
            var points = Median(() =>
            {
                foreach (var segment in dead)
                {
                    DeadEdgePoint(graph.Engine, beacon, segment.U, segment.V);
                }
            });
            Console.WriteLine(Invariant(
                $"| {family} | {forest.Ends.Count:N0} | {dead.Count:N0} | {sequential:F1} ms | {parallel:F1} ms | {points:F2} ms | {100 * points / sequential:F1}% | {100 * points / parallel:F1}% |"));
        }

        Console.WriteLine();
    }

    /// <summary>
    /// Where the forest's time goes: its steps alone (one per vertex, as its parallel phase
    /// computes them) against the whole forest, sequential and on 8 threads, with the garbage
    /// collections a forest run causes.
    /// </summary>
    private static void ForestBreakdown()
    {
        Console.WriteLine("## Where the forest's time goes (central beacon)");
        Console.WriteLine();
        Console.WriteLine("| Family | Steps only, sequential | Steps only, 8 threads | Forest, sequential | Forest, 8 threads | GCs per forest (gen 0/1/2) |");
        Console.WriteLine("|---|---|---|---|---|---|");
        var eight = new ParallelOptions { MaxDegreeOfParallelism = 8 };
        foreach (var family in new[] { "grid2d", "grid3d", "rgg-dense", "rgg-sparse", "cycle" })
        {
            var (graph, beacon) = GraphFamilies.Frozen(family);
            var view = graph.Engine;
            var steps = new Step[graph.VertexCount];
            var stepsSequential = Median(() =>
            {
                var search = view.NeighborIndex.CreateSearch<Int128>(beacon);
                for (var v = 0; v < steps.Length; v++)
                {
                    steps[v] = search.Steepest(v);
                }
            });
            var stepsParallel = Median(() => Parallel.For(
                0,
                steps.Length,
                eight,
                () => view.NeighborIndex.CreateSearch<Int128>(beacon),
                (v, _, search) =>
                {
                    steps[v] = search.Steepest(v);
                    return search;
                },
                _ => { }));
            var forestSequential = Median(() => graph.AttractionForest(beacon));
            var forestParallel = Median(() => graph.AttractionForest(beacon, eight));
            var (gen0, gen1, gen2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
            graph.AttractionForest(beacon);
            var gcs = $"{GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}";
            Console.WriteLine(Invariant(
                $"| {family} | {stepsSequential:F1} ms | {stepsParallel:F1} ms | {forestSequential:F1} ms | {forestParallel:F1} ms | {gcs} |"));
        }

        Console.WriteLine();
    }

    /// <summary>The central beacon's tree, sequential and on 8 threads (stopwatch medians).</summary>
    private static void TreeTimes()
    {
        Console.WriteLine("## Beacon tree (central beacon)");
        Console.WriteLine();
        Console.WriteLine("| Family | Sequential | 8 threads | Speedup |");
        Console.WriteLine("|---|---|---|---|");
        var eight = new ParallelOptions { MaxDegreeOfParallelism = 8 };
        foreach (var family in new[] { "grid2d", "grid3d", "rgg-dense", "rgg-sparse", "cycle" })
        {
            var (graph, beacon) = GraphFamilies.Frozen(family);
            var sequential = Median(() => graph.AttractionBeaconTree(beacon));
            var parallel = Median(() => graph.AttractionBeaconTree(beacon, eight));
            Console.WriteLine(Invariant($"| {family} | {sequential:F2} ms | {parallel:F2} ms | {sequential / parallel:F2}× |"));
        }

        Console.WriteLine();
    }

    /// <summary>The dead point on edge u–v, computed as the forest computes it.</summary>
    private static decimal[] DeadEdgePoint(FrozenGraph graph, int beacon, int u, int v)
    {
        var pu = graph.ScaledCoordinates(u);
        var pv = graph.ScaledCoordinates(v);
        var uv = new BigInteger[graph.Dimension];
        var ub = new BigInteger[graph.Dimension];
        VectorMath.Direction(pu, pv, uv);
        VectorMath.Direction(pu, graph.ScaledCoordinates(beacon), ub);
        var n = VectorMath.Dot<BigInteger>(ub, uv);
        var m = VectorMath.Dot<BigInteger>(uv, uv);
        return DeadPoint.Coordinates(pu, pv, n, m, graph.Precision);
    }

    /// <summary>The number of vertices at each depth of the tree, from the vertices directly under its end.</summary>
    private static List<int> LevelWidths(AttractionTree tree)
    {
        var children = tree.Vertices.Zip(tree.Nexts).ToLookup(p => p.Second, p => p.First);
        var widths = new List<int>();
        var level = children[-1].ToList();
        while (level.Count > 0)
        {
            widths.Add(level.Count);
            level = [.. level.SelectMany(v => children[v])];
        }

        return widths;
    }

    /// <summary>The median time of 7 runs, after 2 warm-up runs, in milliseconds.</summary>
    private static double Median(Action action)
    {
        for (var i = 0; i < 2; i++)
        {
            action();
        }

        var times = new List<double>();
        for (var i = 0; i < 7; i++)
        {
            var watch = Stopwatch.StartNew();
            action();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        return times[3];
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
