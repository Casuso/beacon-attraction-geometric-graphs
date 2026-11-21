using System.Numerics;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction.AttractionCompute;

/// <summary>Builds the attraction results (MODEL.md §6) from steepest steps.</summary>
internal static class Attraction
{
    /// <summary>
    /// A reverse search hands off to its parallel phase at its first level with at least this
    /// many vertices, and from then on each pass goes parallel from this many items. Measured
    /// (docs/research/parallel-benchmarks.md): smaller hand-offs lose on medium trees, whose
    /// levels stay narrow.
    /// </summary>
    private const int MinParallelLevel = 256;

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

        // Link it from the root: the end, then the vertices back to the start, one child each.
        var root = RootFor(graph, beacon, motion[^1], step);
        var tail = root;
        var plain = step.Kind == StepKind.DeadPoint ? motion.Count : motion.Count - 1;
        for (var i = plain - 1; i >= 0; i--)
        {
            var node = new VertexNode(motion[i]);
            tail.AddChild(node);
            tail = node;
        }

        return new AttractionPath(beacon, root);
    }

    private static AttractionTree Tree<T>(IGraphView graph, int beacon, int vertex, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);

        // Up to the vertex's end, then down from it. The steps along the path are kept, so the
        // reverse search reuses them.
        var known = new Dictionary<int, Step>();
        var (motion, step) = Follow(search, vertex, known);
        var root = RootFor(graph, beacon, motion[^1], step);
        return ReverseSearch<T>(graph, beacon, root, known, parallel);
    }

    private static AttractionTree BeaconTree<T>(IGraphView graph, int beacon, ParallelOptions? parallel)
        where T : IBinaryInteger<T> =>
        ReverseSearch<T>(graph, beacon, new BeaconNode(beacon), [], parallel);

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

    /// <summary>The end node of a motion that stops at <paramref name="last"/> with <paramref name="step"/>.</summary>
    private static AttractionNode RootFor(IGraphView graph, int beacon, int last, Step step) =>
        step.Kind == StepKind.DeadPoint ? DeadEdge(graph, beacon, last, step.Next) : VertexNodeFor(last, step.Kind);

    /// <summary>
    /// Every vertex that ends at <paramref name="root"/>, linked under it: a reverse search, level
    /// by level (a level is the tree vertices at one depth). A neighbor v of a tree vertex u
    /// joins under u when its step moves to u. A vertex's step never changes, so it has one
    /// parent and joins at most once. <paramref name="known"/> holds the steps already computed,
    /// and the search adds the ones it computes, so each step is computed once.
    /// </summary>
    /// <remarks>
    /// While the levels are narrow, and always when <paramref name="parallel"/> is
    /// <see langword="null"/>, the search runs sequentially, with the steps in a dictionary, so a
    /// small tree costs only its own size. At the first level of at least
    /// <see cref="MinParallelLevel"/> vertices it hands off to <see cref="ReverseSearchInParallel"/>.
    /// The tree is the same either way: parents are unique and children are sorted.
    /// </remarks>
    private static AttractionTree ReverseSearch<T>(
        IGraphView graph,
        int beacon,
        AttractionNode root,
        Dictionary<int, Step> known,
        ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);
        Func<int, Step> stepOf = v =>
        {
            if (!known.TryGetValue(v, out var step))
            {
                step = search.Steepest(v);
                known[v] = step;
            }

            return step;
        };

        var level = new List<VertexNode>();
        if (root is VertexNode r)
        {
            level.Add(r);   // the beacon or a dead vertex: the root is a vertex itself
        }
        else if (root is DeadEdgeNode dead)
        {
            // The endpoints that slide into this dead point (U < V keeps the children ascending).
            foreach (var (p, q) in new[] { (dead.Edge.U, dead.Edge.V), (dead.Edge.V, dead.Edge.U) })
            {
                var step = stepOf(p);
                if (step.Kind == StepKind.DeadPoint && step.Next == q)
                {
                    var child = new VertexNode(p);
                    root.AddChild(child);
                    level.Add(child);
                }
            }
        }

        while (level.Count > 0 && (parallel is null || level.Count < MinParallelLevel))
        {
            foreach (var node in level)
            {
                LinkChildren(graph, node, stepOf);
            }

            level = [.. level.SelectMany(node => node.Children)];
        }

        if (level.Count > 0 && parallel is not null)
        {
            ReverseSearchInParallel<T>(graph, beacon, level, known, parallel);
        }

        return new AttractionTree(beacon, root);
    }

    /// <summary>
    /// The rest of a reverse search, from <paramref name="level"/> on, with the steps in arrays
    /// of the graph's size; the steps of the sequential phase (<paramref name="known"/>) are
    /// copied into them first. Each level takes two passes, and the first ends before the second
    /// starts. Each step has one writer, the thread that claimed it, and is read only in the
    /// second pass, so nothing needs a lock.
    /// </summary>
    /// <remarks>
    /// Arrays beat a shared <c>ConcurrentDictionary</c> here, which made 2D trees slower than
    /// sequential (docs/research/parallel-benchmarks.md). They cost <c>O(V)</c> memory, paid
    /// only once a tree has a wide level.
    /// </remarks>
    private static void ReverseSearchInParallel<T>(
        IGraphView graph, int beacon, List<VertexNode> level, Dictionary<int, Step> known, ParallelOptions parallel)
        where T : IBinaryInteger<T>
    {
        var steps = new Step[graph.VertexCount];
        var claimed = new int[graph.VertexCount];   // 1 once a thread has taken the vertex's step
        foreach (var (v, step) in known)
        {
            steps[v] = step;
            claimed[v] = 1;
        }

        Func<int, Step> stepOf = v => steps[v];
        while (level.Count > 0)
        {
            var current = level;

            // 1. Each vertex computes the steps of its neighbors that no thread has claimed yet.
            //    Claiming is atomic: of the threads that reach the same neighbor, exactly one sees
            //    0, and only it writes the step.
            ParallelLoop.For(
                current.Count,
                parallel,
                () => graph.NeighborIndex.CreateSearch<T>(beacon),
                (i, search) =>
                {
                    foreach (var v in graph.NeighborSpan(current[i].Vertex))
                    {
                        if (Interlocked.Exchange(ref claimed[v], 1) == 0)
                        {
                            steps[v] = search.Steepest(v);
                        }
                    }
                },
                MinParallelLevel);

            // 2. Each vertex links its own children, reading the steps only.
            ParallelLoop.For(current.Count, parallel, i => LinkChildren(graph, current[i], stepOf), MinParallelLevel);

            level = [.. current.SelectMany(node => node.Children)];
        }
    }

    /// <summary>Links under <paramref name="node"/> every neighbor whose step moves to it, ascending.</summary>
    private static void LinkChildren(IGraphView graph, VertexNode node, Func<int, Step> stepOf)
    {
        var u = node.Vertex;
        foreach (var v in graph.NeighborSpan(u))
        {
            var step = stepOf(v);
            if (step.Kind == StepKind.Moves && step.Next == u)
            {
                node.AddChild(new VertexNode(v));
            }
        }

        node.SortChildren();   // neighbors come in no particular order
    }

    private static AttractionForest Forest<T>(IGraphView graph, int beacon, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var n = graph.VertexCount;
        var steps = new Step[n];
        var nodes = new VertexNode[n];

        // Every vertex's step and node. Each vertex writes only its own entries, so the vertices
        // can run in parallel, with one search per thread.
        ParallelLoop.For(n, parallel, () => graph.NeighborIndex.CreateSearch<T>(beacon), (v, search) =>
        {
            steps[v] = search.Steepest(v);
            nodes[v] = VertexNodeFor(v, steps[v].Kind);
        });

        // Link every vertex under the vertex it moves to, or under the dead edge it slides into
        // (the two endpoints of one edge share that root). Ascending v keeps children ascending.
        var roots = new List<AttractionNode>();
        var deadEdges = new Dictionary<Edge, DeadEdgeNode>();
        for (var v = 0; v < n; v++)
        {
            var step = steps[v];
            switch (step.Kind)
            {
                case StepKind.Moves:
                    nodes[step.Next].AddChild(nodes[v]);
                    break;
                case StepKind.DeadPoint:
                    var edge = new Edge(v, step.Next).Normalized();
                    if (!deadEdges.TryGetValue(edge, out var deadEdge))
                    {
                        deadEdge = DeadEdge(graph, beacon, v, step.Next);
                        deadEdges[edge] = deadEdge;
                        roots.Add(deadEdge);
                    }

                    deadEdge.AddChild(nodes[v]);
                    break;
                case StepKind.AtBeacon:
                    roots.Insert(0, nodes[v]);   // the beacon's tree comes first
                    break;
                default:
                    roots.Add(nodes[v]);         // a dead vertex: the root itself
                    break;
            }
        }

        var trees = roots.Select(root => new AttractionTree(beacon, root)).ToArray();
        return new AttractionForest(beacon, trees);
    }

    /// <summary>
    /// The node for vertex <paramref name="v"/> given its step: an end node when the object
    /// stops there (the beacon, a tie, no descent), otherwise a plain vertex node.
    /// </summary>
    private static VertexNode VertexNodeFor(int v, StepKind kind) => kind switch
    {
        StepKind.AtBeacon => new BeaconNode(v),
        StepKind.Tie => new DeadVertexNode(v, StuckReason.Tie),
        StepKind.NoDescent => new DeadVertexNode(v, StuckReason.NoDescent),
        _ => new VertexNode(v),
    };

    /// <summary>The dead point on the edge from <paramref name="u"/> toward <paramref name="v"/>.</summary>
    private static DeadEdgeNode DeadEdge(IGraphView graph, int beacon, int u, int v)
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
        return new DeadEdgeNode(new Edge(u, v).Normalized(), Array.AsReadOnly(point));
    }
}
