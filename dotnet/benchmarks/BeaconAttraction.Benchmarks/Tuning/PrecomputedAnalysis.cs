using System.Diagnostics;
using System.Globalization;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// The precomputed index (docs/research/precomputed-index.md), timed with a stopwatch
/// (<c>dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- precomputed</c>):
/// the parallel thresholds for steps that are lookups, what building the table costs, and
/// what the queries gain. The thresholds are varied through a view of the same precomputed
/// copy whose index reports other thresholds, so each table is built once.
/// </summary>
internal static class PrecomputedAnalysis
{
    private static readonly ParallelOptions _eight = new() { MaxDegreeOfParallelism = 8 };

    // About 2,000, 8,000 and 16,000 vertices per family (TuningGraphs' size factors).
    private static readonly (string Family, double Size)[] _small =
        [("grid2d", 0.02), ("grid3d", 0.03), ("rgg-dense", 0.02), ("cycle", 0.02), ("line", 1.0)];

    private static readonly (string Family, double Size)[] _large =
        [("grid2d", 0.09), ("grid3d", 0.125), ("rgg-dense", 0.08), ("cycle", 0.08), ("line", 4.0)];

    private static readonly (string Family, double Size)[] _largest = [("grid2d", 0.18), ("cycle", 0.16)];

    // The values each threshold is tried with.
    private static readonly int[] _stepLoops = [1, 4_096, 16_384];
    private static readonly int[] _treeLevels = [256, 1_024, 4_096];
    private static readonly int[] _kernelLoops = [64, 256, 1_024];
    private static readonly int[] _sequentialWitnesses = [128, 1_024, 4_096];
    private static readonly int[] _witnessLoops = [64, 1_024, 4_096];
    private static readonly int[] _handOffs = [256, 512, 1_024, 2_048, 4_096];

    public static void Run(string part)
    {
        if (part is "thresholds" or "all")
        {
            Thresholds();
        }

        if (part is "tree" or "all")
        {
            TreeLevels();
        }

        if (part is "gains" or "all")
        {
            Gains();
        }
    }

    /// <summary>
    /// For each threshold, the query sequentially and on 8 threads with several values, timed
    /// together (<see cref="Compare"/>). Two probes: the tree's sequential search reading the
    /// steps directly, without its dictionary, and the witness order <c>IsInKernel</c> sorts.
    /// </summary>
    private static void Thresholds()
    {
        Console.WriteLine("## Thresholds for precomputed steps (central beacon, 8 threads, µs; interleaved stopwatch medians)");
        Console.WriteLine();
        Console.WriteLine("| Family | Vertices | Query | Sequential | Parallel, by threshold |");
        Console.WriteLine("|---|---|---|---|---|");
        foreach (var (family, size) in _small.Concat(_large).Concat(_largest))
        {
            var (frozen, beacon) = Precomputed(family, size);
            var graph = frozen.Engine;
            var n = graph.VertexCount;

            // StepLoop: the forest's loop of single steps, forced parallel (1) or sequential.
            Row(family, n, "forest (StepLoop)",
                () => Attraction.Forest(graph, beacon, parallel: null),
                [.. _stepLoops.Select(t => ($"{t}", (Func<object>)(() => Attraction.Forest(View(graph, stepLoop: t), beacon, _eight))))]);

            // TreeLevel: the hand-off to the parallel phase.
            Row(family, n, "beacon tree (TreeLevel)",
                () => Attraction.BeaconTree(graph, beacon, parallel: null),
                [.. _treeLevels.Select(t => ($"{t}", (Func<object>)(() => Attraction.BeaconTree(View(graph, treeLevel: t), beacon, _eight)))),
                 ("probe: no dictionary, sequential", () => TreeReadingSteps(graph, beacon))]);

            // KernelLoop: the candidates of Kernel.
            Row(family, n, "kernel (KernelLoop)",
                () => Kernels.Kernel(graph, parallel: null),
                [.. _kernelLoops.Select(t => ($"{t}", (Func<object>)(() => Kernels.Kernel(View(graph, kernelLoop: t), _eight))))]);

            // SequentialWitnesses, then KernelLoop for the remaining witnesses.
            Row(family, n, "IsInKernel (SequentialWitnesses)",
                () => Kernels.IsInKernel(graph, beacon, parallel: null),
                [.. _sequentialWitnesses.Select(t => ($"{t}", (Func<object>)(() => Kernels.IsInKernel(View(graph, sequentialWitnesses: t), beacon, _eight)))),
                 ("probe: the witness sort alone", () => SortedByOutDegree(graph))]);
            Row(family, n, "IsInKernel (KernelLoop, after 128)",
                () => Kernels.IsInKernel(graph, beacon, parallel: null),
                [.. _witnessLoops.Select(t => ($"{t}", (Func<object>)(() => Kernels.IsInKernel(View(graph, kernelLoop: t), beacon, _eight))))]);
        }

        Console.WriteLine();
    }

    /// <summary>
    /// The tree's hand-off once its sequential phase reads stored steps directly: the beacon
    /// tree sequentially and on 8 threads with several hand-off levels, and its widest level.
    /// Each hand-off level gets its own precomputed copy, built with it, so every call goes
    /// straight to a <see cref="FrozenGeometricGraph"/>: a view in between costs about 20 ns per
    /// tree vertex (two interface calls for its neighbors), which the parallel phase would
    /// spread over the threads and the sequential one would not.
    /// </summary>
    private static void TreeLevels()
    {
        Console.WriteLine("## The tree's hand-off, sequential phase without a dictionary (central beacon, 8 threads, µs)");
        Console.WriteLine();
        Console.WriteLine("| Family | Vertices | Widest level | Sequential | Parallel, by hand-off level | Sequential again (check) | Probe: steps kept | Probe: steps read again |");
        Console.WriteLine("|---|---|---|---|---|---|---|---|");
        foreach (var (family, size) in _small.Concat(_large).Concat(_largest))
        {
            var (source, beacon) = TuningGraphs.Mutable(family, size);
            var defaults = PrecomputedIndex.DefaultThresholds;
            var graphs = _handOffs
                .Select(t => new FrozenGeometricGraph(new FrozenGraph(source.Engine, index: NeighborIndexKind.Precomputed, thresholds: defaults with { TreeLevel = t }, parallel: _eight)))
                .ToList();
            Settle();
            var times = Compare([
                () => graphs[0].AttractionBeaconTree(beacon),
                .. graphs.Select(g => (Func<object>)(() => g.AttractionBeaconTree(beacon, _eight))),
                () => graphs[^1].AttractionBeaconTree(beacon),
                () => TreeKeepingSteps(graphs[0].Engine, beacon),
                () => TreeReadingSteps(graphs[0].Engine, beacon)]);
            Console.WriteLine(Invariant(
                $"| {family} | {source.VertexCount:N0} | {WidestLevel(graphs[0].AttractionBeaconTree(beacon)):N0} | {Micro(times[0])} | {string.Join("; ", _handOffs.Select((t, i) => $"{t}: {Micro(times[i + 1])} ({times[0] / times[i + 1]:F2}×)"))} | {Micro(times[^3])} | {Micro(times[^2])} | {Micro(times[^1])} ({times[^2] / times[^1]:F2}×) |"));
        }

        Console.WriteLine();
    }

    /// <summary>The most vertices at one depth of the tree, counting from the vertices directly under its end.</summary>
    private static int WidestLevel(AttractionTree tree)
    {
        var children = tree.Vertices.Zip(tree.Nexts).ToLookup(p => p.Second, p => p.First);
        var widest = 0;
        var level = children[-1].ToList();
        while (level.Count > 0)
        {
            widest = Math.Max(widest, level.Count);
            level = [.. level.SelectMany(v => children[v])];
        }

        return widest;
    }

    /// <summary>Building the table, and the queries on both copies, sequentially and on 8 threads, with the defaults.</summary>
    private static void Gains()
    {
        Console.WriteLine("## Building the table (ms)");
        Console.WriteLine();
        Console.WriteLine("| Family | Vertices | Table | ToFrozen, Automatic, 8 threads | Precomputed, sequential | Precomputed, 8 threads |");
        Console.WriteLine("|---|---|---|---|---|---|");
        foreach (var (family, size) in _small.Concat(_large))
        {
            var (source, _) = TuningGraphs.Mutable(family, size);
            var n = source.VertexCount;
            var small = size == _small.First(s => s.Family == family).Size;
            var automatic = Once(() => source.ToFrozen(parallel: _eight), runs: 5);
            var sequential = small ? Invariant($"{Once(() => source.ToFrozen(NeighborIndexKind.Precomputed), runs: 3) / 1000:F0}") : "—";
            var parallel = Once(() => source.ToFrozen(NeighborIndexKind.Precomputed, _eight), runs: 3);
            Console.WriteLine(Invariant(
                $"| {family} | {n:N0} | {4.0 * n * n / 1e6:F0} MB | {automatic / 1000:F1} | {sequential} | {parallel / 1000:F0} |"));
        }

        Console.WriteLine();
        Console.WriteLine("## Queries: Automatic against Precomputed (central beacon, µs; interleaved stopwatch medians)");
        Console.WriteLine();
        Console.WriteLine("| Family | Vertices | Query | Automatic, sequential | Precomputed, sequential | Gain | Automatic, 8 threads | Precomputed, 8 threads | Gain |");
        Console.WriteLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var (family, size) in _small.Concat(_large))
        {
            var (source, beacon) = TuningGraphs.Mutable(family, size);
            var automatic = source.ToFrozen(parallel: _eight);
            var precomputed = source.ToFrozen(NeighborIndexKind.Precomputed, _eight);
            Settle();
            var small = size == _small.First(s => s.Family == family).Size;
            var queries = new List<(string Name, Func<FrozenGeometricGraph, ParallelOptions?, object> Run, bool Slow)>
            {
                ("forest", (g, p) => g.AttractionForest(beacon, p), false),
                ("beacon tree", (g, p) => g.AttractionBeaconTree(beacon, p), false),
                ("IsInKernel", (g, p) => g.IsInKernel(beacon, p), false),
                ("kernel", (g, p) => g.Kernel(p), true),
            };
            foreach (var (name, run, slow) in queries)
            {
                // The automatic kernel takes seconds from 8,000 vertices: compared on the small graphs only.
                double[] sequential = slow && !small
                    ? [double.NaN, Compare(() => run(precomputed, null))[0]]
                    : Compare(() => run(automatic, null), () => run(precomputed, null));
                double[] parallel = slow && !small
                    ? [double.NaN, Compare(() => run(precomputed, _eight))[0]]
                    : Compare(() => run(automatic, _eight), () => run(precomputed, _eight));
                Console.WriteLine(Invariant(
                    $"| {family} | {precomputed.VertexCount:N0} | {name} | {Micro(sequential[0])} | {Micro(sequential[1])} | {Ratio(sequential[0], sequential[1])} | {Micro(parallel[0])} | {Micro(parallel[1])} | {Ratio(parallel[0], parallel[1])} |"));
            }
        }

        Console.WriteLine();
    }

    /// <summary>
    /// The beacon tree's sequential reverse search with the steps read directly, without the
    /// dictionary that caches them: what the tree would cost if it skipped its cache when the
    /// steps are stored. Checked against the library's tree.
    /// </summary>
    private static int[] TreeReadingSteps(FrozenGraph graph, int beacon)
    {
        var search = graph.NeighborIndex.CreateSearch<Int128>(beacon);
        var level = new List<int> { beacon };
        var vertices = new List<int> { beacon };
        var nexts = new List<int> { -1 };
        while (level.Count > 0)
        {
            var children = new List<int>();
            foreach (var u in level)
            {
                foreach (var v in graph.InNeighborSpan(u))
                {
                    var step = search.Steepest(v);
                    if (step.Kind == StepKind.Moves && step.Next == u)
                    {
                        children.Add(v);
                        vertices.Add(v);
                        nexts.Add(u);
                    }
                }
            }

            level = children;
        }

        int[] sortedVertices = [.. vertices];
        int[] sortedNexts = [.. nexts];
        Array.Sort(sortedVertices, sortedNexts);
        return sortedVertices;
    }

    /// <summary>
    /// The same search as <see cref="TreeReadingSteps"/>, but keeping each step in a dictionary
    /// as the library does for computed steps: the pair measures what the dictionary costs.
    /// </summary>
    private static int[] TreeKeepingSteps(FrozenGraph graph, int beacon)
    {
        var search = graph.NeighborIndex.CreateSearch<Int128>(beacon);
        var known = new Dictionary<int, Step>();
        var level = new List<int> { beacon };
        var vertices = new List<int> { beacon };
        var nexts = new List<int> { -1 };
        while (level.Count > 0)
        {
            var children = new List<int>();
            foreach (var u in level)
            {
                foreach (var v in graph.InNeighborSpan(u))
                {
                    if (!known.TryGetValue(v, out var step))
                    {
                        step = search.Steepest(v);
                        known[v] = step;
                    }

                    if (step.Kind == StepKind.Moves && step.Next == u)
                    {
                        children.Add(v);
                        vertices.Add(v);
                        nexts.Add(u);
                    }
                }
            }

            level = children;
        }

        int[] sortedVertices = [.. vertices];
        int[] sortedNexts = [.. nexts];
        Array.Sort(sortedVertices, sortedNexts);
        return sortedVertices;
    }

    /// <summary>The witness order of <c>IsInKernel</c>: every vertex, fewest edges first.</summary>
    private static int[] SortedByOutDegree(FrozenGraph graph)
    {
        int[] sorted = [.. Enumerable.Range(0, graph.VertexCount)];
        var outDegrees = new int[sorted.Length];
        for (var v = 0; v < sorted.Length; v++)
        {
            outDegrees[v] = graph.OutNeighborSpan(v).Length;
        }

        Array.Sort(outDegrees, sorted);
        return sorted;
    }

    private static (FrozenGeometricGraph Graph, int Beacon) Precomputed(string family, double size)
    {
        var (source, beacon) = TuningGraphs.Mutable(family, size);
        var graph = source.ToFrozen(NeighborIndexKind.Precomputed, _eight);
        if (!TreeReadingSteps(graph.Engine, beacon).SequenceEqual(graph.AttractionBeaconTree(beacon).Vertices))
        {
            throw new InvalidOperationException($"The probe's tree differs from the library's on {family}.");
        }

        Settle();
        return (graph, beacon);
    }

    /// <summary>
    /// Two full collections, so a new table's rows (thousands of arrays) are promoted before
    /// any timing, instead of being moved by the collections the queries cause.
    /// </summary>
    private static void Settle()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    /// <summary>The graph, with its index's thresholds changed where given (the defaults elsewhere).</summary>
    private static ThresholdView View(
        FrozenGraph graph, int? stepLoop = null, int? treeLevel = null, int? kernelLoop = null, int? sequentialWitnesses = null)
    {
        var defaults = graph.NeighborIndex.Thresholds;
        return new ThresholdView(graph, new ParallelThresholds(
            StepLoop: stepLoop ?? defaults.StepLoop,
            TreeLevel: treeLevel ?? defaults.TreeLevel,
            KernelLoop: kernelLoop ?? defaults.KernelLoop,
            SequentialWitnesses: sequentialWitnesses ?? defaults.SequentialWitnesses));
    }

    private static void Row(string family, int vertices, string query, Func<object> sequential, (string Name, Func<object> Run)[] variants)
    {
        var times = Compare([sequential, .. variants.Select(v => v.Run)]);
        Console.WriteLine(Invariant(
            $"| {family} | {vertices:N0} | {query} | {Micro(times[0])} | {string.Join("; ", variants.Select((v, i) => $"{v.Name}: {Micro(times[i + 1])} ({times[0] / times[i + 1]:F2}×)"))} |"));
    }

    /// <summary>
    /// The median time of one call of each action, in microseconds. Each is warmed up for at
    /// least 100 ms (so the JIT has optimized it), then the actions are timed in interleaved
    /// rounds, so drift affects them alike. Each round times one batch of each, of the same
    /// number of calls for all (about 1 ms of the fastest, measured after the warm-up), so the
    /// first call of a batch, which may find the caches cold, weighs the same in every action.
    /// The rounds go on until every action has 15 batches and they have taken 2 s, or 200
    /// rounds, or, for slow actions, 5 rounds and 60 s.
    /// </summary>
    private static double[] Compare(params Func<object>[] actions)
    {
        foreach (var action in actions)
        {
            var warm = Stopwatch.StartNew();
            var calls = 0;
            while (calls < 2 || warm.ElapsedMilliseconds < 100)
            {
                action();
                calls++;
            }
        }

        var fastest = double.MaxValue;
        foreach (var action in actions)
        {
            var watch = Stopwatch.StartNew();
            for (var k = 0; k < 3; k++)
            {
                action();
            }

            fastest = Math.Min(fastest, watch.Elapsed.TotalMicroseconds / 3);
        }

        var batch = Math.Max(1, (int)(1_000 / fastest));
        var batches = Enumerable.Repeat(batch, actions.Length).ToArray();

        var samples = actions.Select(_ => new List<double>()).ToArray();
        var total = Stopwatch.StartNew();
        var rounds = 0;
        while (rounds < 200 && !(rounds >= 15 && total.ElapsedMilliseconds >= 2_000) && !(rounds >= 5 && total.ElapsedMilliseconds >= 60_000))
        {
            for (var i = 0; i < actions.Length; i++)
            {
                var watch = Stopwatch.StartNew();
                for (var k = 0; k < batches[i]; k++)
                {
                    actions[i]();
                }

                samples[i].Add(watch.Elapsed.TotalMicroseconds / batches[i]);
            }

            rounds++;
        }

        return [.. samples.Select(Median)];
    }

    /// <summary>The median of a few runs of a slow action (a build), in microseconds, after one warm-up run.</summary>
    private static double Once(Func<object> action, int runs)
    {
        action();
        var times = new List<double>();
        for (var i = 0; i < runs; i++)
        {
            Settle();
            var watch = Stopwatch.StartNew();
            action();
            times.Add(watch.Elapsed.TotalMicroseconds);
        }

        return Median(times);
    }

    private static double Median(List<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted[sorted.Count / 2];
    }

    private static string Micro(double microseconds) => double.IsNaN(microseconds)
        ? "—"
        : microseconds.ToString(microseconds < 100 ? "F1" : "N0", CultureInfo.InvariantCulture);

    private static string Ratio(double before, double after) => double.IsNaN(before)
        ? "—"
        : Invariant($"{before / after:F1}×");

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>A graph whose index reports other parallel thresholds; its steps, and so its results, are the graph's.</summary>
    private sealed class ThresholdView(IGraphView graph, ParallelThresholds thresholds) : IGraphView
    {
        private readonly ThresholdIndex _index = new(graph, thresholds);

        public int Dimension => graph.Dimension;

        public int VertexCount => graph.VertexCount;

        public GraphKind Kind => graph.Kind;

        public Precision Precision => graph.Precision;

        public ArithmeticPath QueryArithmetic => graph.QueryArithmetic;

        public NeighborIndex NeighborIndex => _index;

        public ReadOnlyMemory<int> VerticesByOutDegree() => graph.VerticesByOutDegree();

        public ComponentTable? KeptComponents => graph.KeptComponents;

        public ComponentTable Components() => graph.Components();

        public ReadOnlySpan<Int128> ScaledCoordinates(int vertex) => graph.ScaledCoordinates(vertex);

        public ReadOnlySpan<int> OutNeighborSpan(int vertex) => graph.OutNeighborSpan(vertex);

        public ReadOnlySpan<int> InNeighborSpan(int vertex) => graph.InNeighborSpan(vertex);

        private sealed class ThresholdIndex(IGraphView graph, ParallelThresholds thresholds) : NeighborIndex(graph)
        {
            public override ParallelThresholds Thresholds => thresholds;

            public override NeighborSearch<T> CreateSearch<T>(int beacon) => Graph.NeighborIndex.CreateSearch<T>(beacon);
        }
    }
}
