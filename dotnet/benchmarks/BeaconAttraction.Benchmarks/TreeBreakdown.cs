using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using BeaconAttraction.Indexes;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Where the attracted tree's time goes, phase by phase
/// (<c>dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- tree</c>). It
/// runs a copy of the library's reverse search (<c>Attraction.ReverseSearch</c> and
/// <c>ReverseSearchInParallel</c>, beacon tree, <c>Int128</c>) as it was before
/// docs/research/parallel-benchmarks.md, section 9 (two passes per level and a final sort),
/// with a stopwatch around each phase, and the variants of its parallel phase that section
/// measures; variant 3 is the library's design since then. Every run of every variant is
/// checked against the library's tree.
/// </summary>
internal static class TreeBreakdown
{
    private const int MinParallelLevel = 256;

    // A vertex not in the tree, in the array of next vertices.
    private const int NotInTree = -2;

    private static readonly (string Name, Func<IGraphView, int, ParallelOptions, Phases> Measure)[] _variants =
    [
        ("two passes (before section 9)", (g, b, p) => TwoPasses(g, b, p, checkFirst: false, nextArray: false)),
        ("1: read before claiming", (g, b, p) => TwoPasses(g, b, p, checkFirst: true, nextArray: false)),
        ("1 + 2: array of nexts, no sort", (g, b, p) => TwoPasses(g, b, p, checkFirst: true, nextArray: true)),
        ("1 + 2 + 3: one pass per level", OnePass),
        ("4: every step at once (bound)", EveryStepAtOnce),
    ];

    public static void Run()
    {
        Console.WriteLine("## Beacon tree, phase by phase (central beacon, median of 9 runs, ms)");
        Console.WriteLine();
        Console.WriteLine("| Family | Threads | Variant | Total | Sequential start | Hand-off | Pass 1 | Pass 2 | Merge | Sort or scan | Levels: sequential / parallel | GCs (gen 0/1/2) |");
        Console.WriteLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var family in new[] { "grid2d", "grid3d", "cycle", "rgg-dense" })
        {
            var (graph, beacon) = GraphFamilies.Frozen(family);
            var reference = graph.AttractionBeaconTree(beacon);
            var sequential = Median(() => graph.AttractionBeaconTree(beacon));
            Console.WriteLine(Invariant($"| {family} | — | library, sequential (null) | {sequential:F2} | | | | | | | | |"));
            foreach (var threads in new[] { 1, 2, 4, 8 })
            {
                var parallel = new ParallelOptions { MaxDegreeOfParallelism = threads };
                var library = Median(() => graph.AttractionBeaconTree(beacon, parallel));
                Console.WriteLine(Invariant($"| {family} | {threads} | library | {library:F2} | | | | | | | | |"));
                foreach (var (name, measure) in _variants)
                {
                    var runs = Enumerable.Range(0, 11).Select(_ => measure(graph.Engine, beacon, parallel)).ToList();
                    if (runs.Any(r => !r.Vertices.SequenceEqual(reference.Vertices) || !r.Nexts.SequenceEqual(reference.Nexts)))
                    {
                        throw new InvalidOperationException($"Variant '{name}' gives another tree on {family}.");
                    }

                    runs = [.. runs.Skip(2).OrderBy(r => r.Total)];
                    var p = runs[runs.Count / 2];
                    Console.WriteLine(Invariant(
                        $"| {family} | {threads} | {name} | {p.Total:F2} | {p.Sequential:F2} | {p.HandOff:F2} | {p.Pass1:F2} | {p.Pass2:F2} | {p.Merge:F2} | {p.Sort:F2} | {p.SequentialLevels} / {p.ParallelLevels} | {p.Gcs} |"));
                }
            }
        }

        Console.WriteLine();
    }

    private sealed class Phases
    {
        public double Sequential { get; set; }

        public double HandOff { get; set; }

        public double Pass1 { get; set; }

        public double Pass2 { get; set; }

        public double Merge { get; set; }

        public double Sort { get; set; }

        public double Total => Sequential + HandOff + Pass1 + Pass2 + Merge + Sort;

        public int SequentialLevels { get; set; }

        public int ParallelLevels { get; set; }

        public string Gcs { get; set; } = "";

        public int[] Vertices { get; set; } = [];

        public int[] Nexts { get; set; } = [];
    }

    /// <summary>The sequential start, as in the library: steps in a dictionary while the levels are narrow.</summary>
    private sealed class Start
    {
        public Start(IGraphView graph, int beacon, Phases phases)
        {
            var search = graph.NeighborIndex.CreateSearch<Int128>(beacon);
            Step StepOf(int v)
            {
                if (!Known.TryGetValue(v, out var step))
                {
                    step = search.Steepest(v);
                    Known[v] = step;
                }

                return step;
            }

            Level = [beacon];
            Vertices = [beacon];
            Nexts = [-1];
            while (Level.Count > 0 && Level.Count < MinParallelLevel)
            {
                phases.SequentialLevels++;
                var children = new List<int>();
                foreach (var u in Level)
                {
                    foreach (var v in graph.InNeighborSpan(u))
                    {
                        if (MovesTo(StepOf(v), u))
                        {
                            children.Add(v);
                            Vertices.Add(v);
                            Nexts.Add(u);
                        }
                    }
                }

                Level = children;
            }
        }

        public Dictionary<int, Step> Known { get; } = [];

        public List<int> Level { get; }

        public List<int> Vertices { get; }

        public List<int> Nexts { get; }
    }

    /// <summary>
    /// The library's parallel phase: two passes per level. <paramref name="checkFirst"/> reads a
    /// claim before trying to take it; <paramref name="nextArray"/> writes each vertex's next
    /// vertex into an array of the graph's size, collects the next level in per-thread
    /// buffers, and reads the result off the array in vertex order instead of sorting it.
    /// </summary>
    private static Phases TwoPasses(IGraphView graph, int beacon, ParallelOptions parallel, bool checkFirst, bool nextArray)
    {
        var phases = new Phases();
        var gcs = GcCounts();
        var watch = Stopwatch.StartNew();
        var start = new Start(graph, beacon, phases);
        phases.Sequential = Lap(watch);

        var (vertices, nexts, level) = (start.Vertices, start.Nexts, start.Level);
        var nextOf = nextArray ? NextArray(graph.VertexCount, vertices, nexts) : null;
        if (level.Count > 0)
        {
            var steps = new Step[graph.VertexCount];
            var claimed = new int[graph.VertexCount];
            foreach (var (v, step) in start.Known)
            {
                steps[v] = step;
                claimed[v] = 1;
            }

            phases.HandOff = Lap(watch);

            while (level.Count > 0)
            {
                var current = level;
                phases.ParallelLevels++;
                ParallelLoop.For(
                    current.Count,
                    parallel,
                    () => graph.NeighborIndex.CreateSearch<Int128>(beacon),
                    (i, search) =>
                    {
                        foreach (var v in graph.InNeighborSpan(current[i]))
                        {
                            if ((!checkFirst || Volatile.Read(ref claimed[v]) == 0) && Interlocked.Exchange(ref claimed[v], 1) == 0)
                            {
                                steps[v] = search.Steepest(v);
                            }
                        }
                    },
                    MinParallelLevel);
                phases.Pass1 += Lap(watch);

                if (nextOf is null)
                {
                    var children = new List<int>?[current.Count];
                    ParallelLoop.For(current.Count, parallel, i => children[i] = ChildrenOf(graph, current[i], steps), MinParallelLevel);
                    phases.Pass2 += Lap(watch);

                    level = [];
                    for (var i = 0; i < current.Count; i++)
                    {
                        if (children[i] is { } found)
                        {
                            level.AddRange(found);
                            vertices.AddRange(found);
                            nexts.AddRange(Enumerable.Repeat(current[i], found.Count));
                        }
                    }

                    phases.Merge += Lap(watch);
                }
                else
                {
                    var buffers = new ConcurrentQueue<List<int>>();
                    ParallelLoop.For(
                        current.Count,
                        parallel,
                        () => NewBuffer(buffers),
                        (i, buffer) =>
                        {
                            var u = current[i];
                            foreach (var v in graph.InNeighborSpan(u))
                            {
                                if (MovesTo(steps[v], u))
                                {
                                    nextOf[v] = u;
                                    buffer.Add(v);
                                }
                            }
                        },
                        MinParallelLevel);
                    phases.Pass2 += Lap(watch);

                    level = Concatenate(buffers);
                    phases.Merge += Lap(watch);
                }
            }
        }

        if (nextOf is null)
        {
            int[] sortedVertices = [.. vertices];
            int[] sortedNexts = [.. nexts];
            Array.Sort(sortedVertices, sortedNexts);
            (phases.Vertices, phases.Nexts) = (sortedVertices, sortedNexts);
        }
        else
        {
            (phases.Vertices, phases.Nexts) = ScanNextArray(nextOf);
        }

        phases.Sort = Lap(watch);
        phases.Gcs = GcDifference(gcs);
        return phases;
    }

    /// <summary>
    /// One pass per level. A vertex is claimed once, by the thread that computes its step, and
    /// joins the next level when its step moves to a vertex of the current level. That thread
    /// adds it if it claimed it in this level; if it was claimed in an earlier level, its step
    /// is already known, and the thread of the vertex it moves to adds it. Claims and levels
    /// are numbered, so each thread can tell which case it is in.
    /// </summary>
    private static Phases OnePass(IGraphView graph, int beacon, ParallelOptions parallel)
    {
        var phases = new Phases();
        var gcs = GcCounts();
        var watch = Stopwatch.StartNew();
        var start = new Start(graph, beacon, phases);
        phases.Sequential = Lap(watch);

        var nextOf = NextArray(graph.VertexCount, start.Vertices, start.Nexts);
        var level = start.Level;
        if (level.Count > 0)
        {
            // claimedAt[v]: 0 if no thread has taken v's step; 1 if the sequential start computed
            // it; depth + 2 if it was claimed while expanding the level at that depth.
            // joinedAt[v]: 0 if v is not in the tree (yet); its depth + 1 otherwise.
            var steps = new Step[graph.VertexCount];
            var claimedAt = new int[graph.VertexCount];
            var joinedAt = new int[graph.VertexCount];
            foreach (var (v, step) in start.Known)
            {
                steps[v] = step;
                claimedAt[v] = 1;
            }

            var depth = phases.SequentialLevels;   // the depth of the first parallel level
            foreach (var v in level)
            {
                joinedAt[v] = depth + 1;
            }

            phases.HandOff = Lap(watch);

            while (level.Count > 0)
            {
                var current = level;
                var tag = depth + 2;
                var inCurrent = depth + 1;
                phases.ParallelLevels++;
                var buffers = new ConcurrentQueue<List<int>>();
                ParallelLoop.For(
                    current.Count,
                    parallel,
                    () => (Search: graph.NeighborIndex.CreateSearch<Int128>(beacon), Buffer: NewBuffer(buffers)),
                    (i, local) =>
                    {
                        var u = current[i];
                        foreach (var v in graph.InNeighborSpan(u))
                        {
                            var claim = Volatile.Read(ref claimedAt[v]);
                            if (claim == 0)
                            {
                                if (Interlocked.CompareExchange(ref claimedAt[v], tag, 0) != 0)
                                {
                                    continue;   // another thread took it in this level, and handles it
                                }

                                var step = local.Search.Steepest(v);
                                steps[v] = step;
                                if (step.Kind == StepKind.Moves && joinedAt[step.Next] == inCurrent)
                                {
                                    nextOf[v] = step.Next;
                                    joinedAt[v] = inCurrent + 1;
                                    local.Buffer.Add(v);
                                }
                            }
                            else if (claim != tag && MovesTo(steps[v], u))
                            {
                                nextOf[v] = u;
                                joinedAt[v] = inCurrent + 1;
                                local.Buffer.Add(v);
                            }
                        }
                    },
                    MinParallelLevel);
                phases.Pass1 += Lap(watch);

                level = Concatenate(buffers);
                depth++;
                phases.Merge += Lap(watch);
            }
        }

        (phases.Vertices, phases.Nexts) = ScanNextArray(nextOf);
        phases.Sort = Lap(watch);
        phases.Gcs = GcDifference(gcs);
        return phases;
    }

    /// <summary>
    /// No levels after the sequential start: the steps of every vertex not yet known, in one
    /// parallel loop (as the forest computes them), then the rest of the tree by a sequential
    /// reverse search that only reads them. It computes steps outside the tree too, so it is a
    /// bound for trees that cover the graph, not a design for every tree.
    /// </summary>
    private static Phases EveryStepAtOnce(IGraphView graph, int beacon, ParallelOptions parallel)
    {
        var phases = new Phases();
        var gcs = GcCounts();
        var watch = Stopwatch.StartNew();
        var start = new Start(graph, beacon, phases);
        phases.Sequential = Lap(watch);

        var nextOf = NextArray(graph.VertexCount, start.Vertices, start.Nexts);
        var level = start.Level;
        if (level.Count > 0)
        {
            var steps = new Step[graph.VertexCount];
            var known = new bool[graph.VertexCount];
            foreach (var (v, step) in start.Known)
            {
                steps[v] = step;
                known[v] = true;
            }

            phases.HandOff = Lap(watch);

            ParallelLoop.For(
                graph.VertexCount,
                parallel,
                () => graph.NeighborIndex.CreateSearch<Int128>(beacon),
                (v, search) =>
                {
                    if (!known[v])
                    {
                        steps[v] = search.Steepest(v);
                    }
                });
            phases.Pass1 = Lap(watch);

            while (level.Count > 0)
            {
                phases.ParallelLevels++;
                var children = new List<int>();
                foreach (var u in level)
                {
                    foreach (var v in graph.InNeighborSpan(u))
                    {
                        if (MovesTo(steps[v], u))
                        {
                            nextOf[v] = u;
                            children.Add(v);
                        }
                    }
                }

                level = children;
            }

            phases.Pass2 = Lap(watch);
        }

        (phases.Vertices, phases.Nexts) = ScanNextArray(nextOf);
        phases.Sort = Lap(watch);
        phases.Gcs = GcDifference(gcs);
        return phases;
    }

    private static int[] NextArray(int vertexCount, List<int> vertices, List<int> nexts)
    {
        var nextOf = new int[vertexCount];
        Array.Fill(nextOf, NotInTree);
        for (var i = 0; i < vertices.Count; i++)
        {
            nextOf[vertices[i]] = nexts[i];
        }

        return nextOf;
    }

    /// <summary>The tree's vertices in ascending order, and their next vertices.</summary>
    private static (int[] Vertices, int[] Nexts) ScanNextArray(int[] nextOf)
    {
        var count = 0;
        foreach (var next in nextOf)
        {
            if (next != NotInTree)
            {
                count++;
            }
        }

        var vertices = new int[count];
        var nexts = new int[count];
        var j = 0;
        for (var v = 0; v < nextOf.Length; v++)
        {
            if (nextOf[v] != NotInTree)
            {
                vertices[j] = v;
                nexts[j] = nextOf[v];
                j++;
            }
        }

        return (vertices, nexts);
    }

    private static List<int> NewBuffer(ConcurrentQueue<List<int>> buffers)
    {
        var buffer = new List<int>();
        buffers.Enqueue(buffer);
        return buffer;
    }

    private static List<int> Concatenate(ConcurrentQueue<List<int>> buffers)
    {
        var level = new List<int>(buffers.Sum(b => b.Count));
        foreach (var buffer in buffers)
        {
            level.AddRange(buffer);
        }

        return level;
    }

    private static List<int>? ChildrenOf(IGraphView graph, int u, Step[] steps)
    {
        List<int>? children = null;
        foreach (var v in graph.InNeighborSpan(u))
        {
            if (MovesTo(steps[v], u))
            {
                (children ??= []).Add(v);
            }
        }

        return children;
    }

    private static bool MovesTo(Step step, int u) => step.Kind == StepKind.Moves && step.Next == u;

    private static (int, int, int) GcCounts() => (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));

    private static string GcDifference((int Gen0, int Gen1, int Gen2) before) =>
        $"{GC.CollectionCount(0) - before.Gen0}/{GC.CollectionCount(1) - before.Gen1}/{GC.CollectionCount(2) - before.Gen2}";

    /// <summary>Milliseconds since the last lap, and restarts the watch.</summary>
    private static double Lap(Stopwatch watch)
    {
        var elapsed = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        return elapsed;
    }

    /// <summary>The median time of 9 runs, after 2 warm-up runs, in milliseconds.</summary>
    private static double Median(Action action)
    {
        for (var i = 0; i < 2; i++)
        {
            action();
        }

        var times = new List<double>();
        for (var i = 0; i < 9; i++)
        {
            var watch = Stopwatch.StartNew();
            action();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        return times[4];
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
