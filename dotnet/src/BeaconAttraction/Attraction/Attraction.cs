using System.Collections.Concurrent;
using System.Numerics;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction;

/// <summary>Builds the attraction results (MODEL.md §6) from steepest steps.</summary>
internal static class Attraction
{
    /// <summary>A vertex not in the tree, in the parallel phase's array of next vertices.</summary>
    private const int NotInTree = -2;

    public static AttractionPath Path(IGraphView graph, int beacon, int vertex) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Path<Int128>(graph, beacon, vertex)
            : Path<BigInteger>(graph, beacon, vertex);

    public static AttractionTree Tree(IGraphView graph, int beacon, int vertex, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Tree<Int128>(graph, beacon, vertex, parallel)
            : Tree<BigInteger>(graph, beacon, vertex, parallel);

    public static AttractionTree BeaconTree(IGraphView graph, int beacon, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? BeaconTree<Int128>(graph, beacon, parallel)
            : BeaconTree<BigInteger>(graph, beacon, parallel);

    public static AttractionForest Forest(IGraphView graph, int beacon, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Forest<Int128>(graph, beacon, parallel)
            : Forest<BigInteger>(graph, beacon, parallel);

    private static AttractionPath Path<T>(IGraphView graph, int beacon, int vertex)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);
        var (motion, step) = Follow(search, vertex, cache: null);
        var end = EndFor(graph, beacon, motion[^1], step);
        return new AttractionPath(beacon, [.. motion], end);
    }

    private static AttractionTree Tree<T>(IGraphView graph, int beacon, int vertex, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);

        // Up to the vertex's end, then down from it. Computed steps along the path are kept, so
        // the reverse search reuses them; stored steps are cheaper to read again than to keep
        // (docs/research/precomputed-index.md, section 4).
        Dictionary<int, Step>? known = graph.NeighborIndex is PrecomputedIndex ? null : [];
        var (motion, step) = Follow(search, vertex, known);
        var end = EndFor(graph, beacon, motion[^1], step);
        return ReverseSearch<T>(graph, beacon, end, known, parallel);
    }

    private static AttractionTree BeaconTree<T>(IGraphView graph, int beacon, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        Dictionary<int, Step>? known = graph.NeighborIndex is PrecomputedIndex ? null : [];
        return ReverseSearch<T>(graph, beacon, new BeaconEnd(beacon), known, parallel);
    }

    /// <summary>
    /// Follows the steps from <paramref name="vertex"/> while it moves. Returns the vertices in
    /// the order they are visited and the step that ends the motion. The distance to the beacon
    /// strictly decreases, so no vertex repeats.
    /// </summary>
    private static (List<int> Motion, Step Last) Follow<T>(
        NeighborSearch<T> search, int vertex, Dictionary<int, Step>? cache)
        where T : IBinaryInteger<T>
    {
        var motion = new List<int> { vertex };
        var step = search.Steepest(vertex);
        cache?.TryAdd(vertex, step);
        while (step.Kind == StepKind.Moves)
        {
            motion.Add(step.Next);
            step = search.Steepest(step.Next);
            cache?.TryAdd(motion[^1], step);
        }

        return (motion, step);
    }

    /// <summary>The end of a motion whose last vertex is <paramref name="last"/>, which stops with <paramref name="step"/>.</summary>
    private static AttractionEnd EndFor(IGraphView graph, int beacon, int last, Step step) => step.Kind switch
    {
        StepKind.AtBeacon => new BeaconEnd(last),
        StepKind.Tie => new DeadVertexEnd(last, StuckReason.Tie),
        StepKind.NoDescent => new DeadVertexEnd(last, StuckReason.NoDescent),
        StepKind.DeadPoint => DeadPointEndFor(graph, beacon, last, step.Next),
        _ => throw new ArgumentException("A step that moves does not end a motion.", nameof(step)),
    };

    /// <summary>
    /// Every vertex that ends at <paramref name="end"/>, with its next vertex: a reverse search,
    /// level by level (a level is the tree vertices at one depth). An in-neighbor v of a tree
    /// vertex u (a neighbor, in an undirected graph; the tail of an arc into u, in a directed
    /// one) joins the tree with next vertex u when its step moves to u. A vertex's step never
    /// changes, so it joins at most once. <paramref name="known"/> holds the steps already
    /// computed, and the search adds the ones it computes, so each step is computed once. It is
    /// <see langword="null"/> when the index stores its steps: they are read again instead.
    /// </summary>
    /// <remarks>
    /// While the levels are narrow, and always when <paramref name="parallel"/> is
    /// <see langword="null"/>, the search runs sequentially, so a small tree costs only its own
    /// size. At the first level of at least <see cref="ParallelThresholds.TreeLevel"/> vertices
    /// it hands off to <see cref="ReverseSearchInParallel"/>, or to
    /// <see cref="ReverseSearchReadingSteps"/> when the steps are stored.
    /// The tree is the same either way: next vertices are unique, and the vertices come out in
    /// ascending order.
    /// </remarks>
    private static AttractionTree ReverseSearch<T>(
        IGraphView graph,
        int beacon,
        AttractionEnd end,
        Dictionary<int, Step>? known,
        ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        // A local function, not a delegate, so each step is a direct call.
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);
        Step StepOf(int v)
        {
            if (known is null)
            {
                return search.Steepest(v);
            }

            if (!known.TryGetValue(v, out var step))
            {
                step = search.Steepest(v);
                known[v] = step;
            }

            return step;
        }

        // The tree's vertices with their next vertices, in the order the search finds them. The
        // first level is the vertices directly under the end: their paths end there (-1).
        var level = UnderEnd(end, StepOf);
        var vertices = new List<int>(level);
        var nexts = new List<int>(Enumerable.Repeat(-1, level.Count));

        var token = parallel?.CancellationToken ?? CancellationToken.None;
        var handOff = graph.NeighborIndex.Thresholds.TreeLevel;
        while (level.Count > 0 && (parallel is null || level.Count < handOff))
        {
            token.ThrowIfCancellationRequested();
            var children = new List<int>();
            foreach (var u in level)
            {
                foreach (var v in graph.InNeighborSpan(u))
                {
                    if (MovesTo(StepOf(v), u))
                    {
                        children.Add(v);
                        vertices.Add(v);
                        nexts.Add(u);
                    }
                }
            }

            level = children;
        }

        if (level.Count > 0 && parallel is not null)
        {
            if (known is null)
            {
                return ReverseSearchReadingSteps<T>(graph, beacon, end, level, vertices, nexts, parallel);
            }

            return ReverseSearchInParallel<T>(graph, beacon, end, level, known, vertices, nexts, parallel);
        }

        // Ascending vertices, each next vertex kept beside its vertex.
        int[] sortedVertices = [.. vertices];
        int[] sortedNexts = [.. nexts];
        Array.Sort(sortedVertices, sortedNexts);
        return new AttractionTree(beacon, end, sortedVertices, sortedNexts);
    }

    /// <summary>
    /// The vertices directly under <paramref name="end"/>: the beacon or the dead vertex itself,
    /// or the endpoints that slide into the dead point (one or two).
    /// </summary>
    private static List<int> UnderEnd(AttractionEnd end, Func<int, Step> stepOf)
    {
        if (end is not DeadPointEnd dead)
        {
            return [end is BeaconEnd beaconEnd ? beaconEnd.Vertex : ((DeadVertexEnd)end).Vertex];
        }

        var under = new List<int>();
        foreach (var (p, q) in new[] { (dead.Segment.U, dead.Segment.V), (dead.Segment.V, dead.Segment.U) })
        {
            var step = stepOf(p);
            if (step.Kind == StepKind.DeadPoint && step.Next == q)
            {
                under.Add(p);
            }
        }

        return under;
    }

    /// <summary>
    /// The rest of a reverse search, from <paramref name="level"/> on, with the steps and the
    /// next vertices in arrays of the graph's size; those of the sequential phase
    /// (<paramref name="known"/>, <paramref name="vertices"/> and <paramref name="nexts"/>) are
    /// copied in first. Each level takes one parallel pass, and the tree is read off the array
    /// of next vertices in vertex order, so it comes out ascending without a sort.
    /// </summary>
    /// <remarks>
    /// <para>
    /// In the pass, each vertex of the level claims the steps of its in-neighbors that no
    /// thread has claimed yet, and computes them. A claimed vertex whose step moves into the
    /// current level joins the next one, added by the thread that claimed it. A vertex claimed
    /// in an earlier level already has its step, written before that level's pass ended; it
    /// joins when the vertex it moves to is in the current level, added by that vertex's
    /// thread. A vertex claimed in this level by another thread is left to that thread. Claims
    /// record their level, so each thread knows which case it is in, and each vertex joins
    /// exactly once: its next vertex is unique, and its claim is taken once. Nothing needs a
    /// lock.
    /// </para>
    /// <para>
    /// The order in which the threads collect a level does not change the tree, which is read
    /// off the array at the end. Arrays beat a shared <c>ConcurrentDictionary</c>, and one pass
    /// with no sort beats two passes per level with a final sort
    /// (docs/research/parallel-benchmarks.md, sections 3 and 9). They cost <c>O(V)</c> memory,
    /// paid only once a tree has a wide level.
    /// </para>
    /// </remarks>
    private static AttractionTree ReverseSearchInParallel<T>(
        IGraphView graph,
        int beacon,
        AttractionEnd end,
        List<int> level,
        Dictionary<int, Step> known,
        List<int> vertices,
        List<int> nexts,
        ParallelOptions parallel)
        where T : IBinaryInteger<T>
    {
        // claimedAt[v]: 0 while no thread has taken v's step; 1 if the sequential phase kept it;
        // the level's number + 1 if it was claimed while expanding that level.
        var steps = new Step[graph.VertexCount];
        var claimedAt = new int[graph.VertexCount];
        foreach (var (v, step) in known)
        {
            steps[v] = step;
            claimedAt[v] = 1;
        }

        var nextOf = NextOf(graph.VertexCount, vertices, nexts);

        // levelOf[v]: the number of v's level, counted from 1 at the hand-off; 0 for the vertices
        // of the sequential phase's levels and those not in the tree (yet).
        var levelOf = new int[graph.VertexCount];
        var number = 1;
        foreach (var v in level)
        {
            levelOf[v] = number;
        }

        while (level.Count > 0)
        {
            var current = level;
            var currentNumber = number;
            var claim = number + 1;
            var buffers = new ConcurrentQueue<List<int>>();
            ParallelLoop.For(
                current.Count,
                parallel,
                () => (Search: graph.NeighborIndex.CreateSearch<T>(beacon), Children: NewBuffer(buffers)),
                (i, local) =>
                {
                    var u = current[i];
                    foreach (var v in graph.InNeighborSpan(u))
                    {
                        var claimed = Volatile.Read(ref claimedAt[v]);
                        if (claimed == 0)
                        {
                            if (Interlocked.CompareExchange(ref claimedAt[v], claim, 0) != 0)
                            {
                                continue;   // another thread took it in this level, and adds it if it joins
                            }

                            var step = local.Search.Steepest(v);
                            steps[v] = step;
                            if (step.Kind == StepKind.Moves && levelOf[step.Next] == currentNumber)
                            {
                                nextOf[v] = step.Next;
                                levelOf[v] = currentNumber + 1;
                                local.Children.Add(v);
                            }
                        }
                        else if (claimed != claim && MovesTo(steps[v], u))
                        {
                            nextOf[v] = u;
                            levelOf[v] = currentNumber + 1;
                            local.Children.Add(v);
                        }
                    }
                },
                graph.NeighborIndex.Thresholds.TreeLevel);

            level = Concatenate(buffers);
            number++;
        }

        return TreeFromNexts(beacon, end, nextOf);
    }

    /// <summary>
    /// The rest of a reverse search, from <paramref name="level"/> on, when the index stores its
    /// steps. The next vertices go in an array of the graph's size, with those of the sequential
    /// phase (<paramref name="vertices"/> and <paramref name="nexts"/>) copied in first. Each
    /// level takes one parallel pass, and the tree is read off the array in vertex order.
    /// </summary>
    /// <remarks>
    /// Each vertex of the level reads its in-neighbors' steps, and one whose step moves to it
    /// joins the next level. A vertex has one next vertex, which is in one level at most, so
    /// only the thread expanding that vertex adds it or writes its entry: each vertex joins
    /// exactly once, with no claims, no atomics and no lock. A vertex already in the tree moves
    /// to a vertex of an earlier level, never to one of the current level. Claims, as in
    /// <see cref="ReverseSearchInParallel"/>, would only make each step computed once, and a
    /// stored step is not computed.
    /// </remarks>
    private static AttractionTree ReverseSearchReadingSteps<T>(
        IGraphView graph,
        int beacon,
        AttractionEnd end,
        List<int> level,
        List<int> vertices,
        List<int> nexts,
        ParallelOptions parallel)
        where T : IBinaryInteger<T>
    {
        var nextOf = NextOf(graph.VertexCount, vertices, nexts);
        while (level.Count > 0)
        {
            var current = level;
            var buffers = new ConcurrentQueue<List<int>>();
            ParallelLoop.For(
                current.Count,
                parallel,
                () => (Search: graph.NeighborIndex.CreateSearch<T>(beacon), Children: NewBuffer(buffers)),
                (i, local) =>
                {
                    var u = current[i];
                    foreach (var v in graph.InNeighborSpan(u))
                    {
                        if (MovesTo(local.Search.Steepest(v), u))
                        {
                            nextOf[v] = u;
                            local.Children.Add(v);
                        }
                    }
                },
                graph.NeighborIndex.Thresholds.TreeLevel);

            level = Concatenate(buffers);
        }

        return TreeFromNexts(beacon, end, nextOf);
    }

    /// <summary>
    /// The next vertex of every vertex, <see cref="NotInTree"/> for those not in the tree (yet),
    /// with the sequential phase's <paramref name="vertices"/> and <paramref name="nexts"/> in.
    /// </summary>
    private static int[] NextOf(int vertexCount, List<int> vertices, List<int> nexts)
    {
        var nextOf = new int[vertexCount];
        Array.Fill(nextOf, NotInTree);
        for (var i = 0; i < vertices.Count; i++)
        {
            nextOf[vertices[i]] = nexts[i];
        }

        return nextOf;
    }

    /// <summary>A buffer for one thread's share of the next level, registered in <paramref name="buffers"/>.</summary>
    private static List<int> NewBuffer(ConcurrentQueue<List<int>> buffers)
    {
        var buffer = new List<int>();
        buffers.Enqueue(buffer);
        return buffer;
    }

    /// <summary>The vertices of every buffer, in one list.</summary>
    private static List<int> Concatenate(ConcurrentQueue<List<int>> buffers)
    {
        var all = new List<int>(buffers.Sum(buffer => buffer.Count));
        foreach (var buffer in buffers)
        {
            all.AddRange(buffer);
        }

        return all;
    }

    /// <summary>The tree whose next vertices are <paramref name="nextOf"/>, read in ascending vertex order.</summary>
    private static AttractionTree TreeFromNexts(int beacon, AttractionEnd end, int[] nextOf)
    {
        var count = nextOf.Count(next => next != NotInTree);
        var vertices = new int[count];
        var nexts = new int[count];
        var i = 0;
        for (var v = 0; v < nextOf.Length; v++)
        {
            if (nextOf[v] != NotInTree)
            {
                vertices[i] = v;
                nexts[i] = nextOf[v];
                i++;
            }
        }

        return new AttractionTree(beacon, end, vertices, nexts);
    }

    /// <summary>Whether <paramref name="step"/> moves to <paramref name="u"/>.</summary>
    private static bool MovesTo(Step step, int u) => step.Kind == StepKind.Moves && step.Next == u;

    /// <summary>
    /// Every vertex's next vertex and end. The steps can run in parallel (each vertex writes only
    /// its own entry); the ends are then found in one sequential pass.
    /// </summary>
    private static AttractionForest Forest<T>(IGraphView graph, int beacon, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var n = graph.VertexCount;
        var steps = new Step[n];
        ParallelLoop.For(
            n,
            parallel,
            () => graph.NeighborIndex.CreateSearch<T>(beacon),
            (v, search) => steps[v] = search.Steepest(v),
            graph.NeighborIndex.Thresholds.StepLoop);

        var nexts = new int[n];
        for (var v = 0; v < n; v++)
        {
            nexts[v] = steps[v].Kind == StepKind.Moves ? steps[v].Next : -1;
        }

        // Each vertex's end: follow its path to a vertex whose end is known, or to where it ends,
        // and give every vertex passed the same end. The beacon's end is index 0. Going up the
        // ids, the first vertex met in a tree is its smallest, so the other ends get their
        // indices in the order of their trees' smallest vertices.
        var ends = new List<AttractionEnd> { new BeaconEnd(beacon) };
        var endIndex = new int[n];
        Array.Fill(endIndex, -1);
        endIndex[beacon] = 0;
        var deadPoints = new Dictionary<Segment, int>();   // the two endpoints of a segment share its dead point
        var passed = new List<int>();
        for (var v = 0; v < n; v++)
        {
            if (endIndex[v] >= 0)
            {
                continue;
            }

            passed.Clear();
            var u = v;
            while (endIndex[u] < 0 && nexts[u] >= 0)
            {
                passed.Add(u);
                u = nexts[u];
            }

            if (endIndex[u] < 0)
            {
                endIndex[u] = NewEnd(u);   // u is where the path ends, and its end is new
            }

            foreach (var w in passed)
            {
                endIndex[w] = endIndex[u];
            }
        }

        return new AttractionForest(beacon, [.. ends], endIndex, nexts);

        int NewEnd(int u)
        {
            var step = steps[u];
            if (step.Kind == StepKind.DeadPoint)
            {
                var segment = new Segment(u, step.Next);
                if (deadPoints.TryGetValue(segment, out var shared))
                {
                    return shared;
                }

                deadPoints[segment] = ends.Count;
            }

            ends.Add(EndFor(graph, beacon, u, step));
            return ends.Count - 1;
        }
    }

    /// <summary>
    /// The dead point on the segment from <paramref name="u"/> toward <paramref name="v"/>,
    /// named by the segment: both its endpoints can slide into it.
    /// </summary>
    private static DeadPointEnd DeadPointEndFor(IGraphView graph, int beacon, int u, int v)
    {
        var pu = graph.ScaledCoordinates(u);
        var pv = graph.ScaledCoordinates(v);
        var uv = new BigInteger[graph.Dimension];
        var ub = new BigInteger[graph.Dimension];
        VectorMath.Direction(pu, pv, uv);
        VectorMath.Direction(pu, graph.ScaledCoordinates(beacon), ub);

        // P3's integers (MODEL.md §5): n = ub·uv and m = |uv|².
        var n = VectorMath.Dot<BigInteger>(ub, uv);
        var m = VectorMath.Dot<BigInteger>(uv, uv);
        var point = DeadPoint.Coordinates(pu, pv, n, m, graph.Precision);
        return new DeadPointEnd(new Segment(u, v), Array.AsReadOnly(point));
    }
}
