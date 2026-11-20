using System.Numerics;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction.AttractionCompute;

/// <summary>Builds the attraction results (MODEL.md §6) from steepest steps.</summary>
internal static class Attraction
{
    public static AttractionPath Path(IGraphView graph, int beacon, int vertex) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Path<Int128>(graph, beacon, vertex)
            : Path<BigInteger>(graph, beacon, vertex);

    public static AttractionTree Tree(IGraphView graph, int beacon, int vertex) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Tree<Int128>(graph, beacon, vertex)
            : Tree<BigInteger>(graph, beacon, vertex);

    public static AttractionTree BeaconTree(IGraphView graph, int beacon) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? BeaconTree<Int128>(graph, beacon)
            : BeaconTree<BigInteger>(graph, beacon);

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

    private static AttractionTree Tree<T>(IGraphView graph, int beacon, int vertex)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);

        // Up to the vertex's end, then down from it. The steps along the path are cached, so the
        // search reuses them.
        var steps = new Dictionary<int, Step>();
        var (motion, step) = Follow(search, vertex, steps);
        return ReverseSearch(graph, search, beacon, RootFor(graph, beacon, motion[^1], step), steps);
    }

    private static AttractionTree BeaconTree<T>(IGraphView graph, int beacon)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);
        return ReverseSearch(graph, search, beacon, new BeaconNode(beacon), []);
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

    /// <summary>The end node of a motion that stops at <paramref name="last"/> with <paramref name="step"/>.</summary>
    private static AttractionNode RootFor(IGraphView graph, int beacon, int last, Step step) =>
        step.Kind == StepKind.DeadPoint ? DeadEdge(graph, beacon, last, step.Next) : VertexNodeFor(last, step.Kind);

    /// <summary>
    /// Every vertex that ends at <paramref name="root"/>, linked under it: a reverse search. A
    /// neighbor v of a tree vertex u joins under u when its step moves to u. A vertex's step
    /// never changes, so it joins at most once (when its Next leaves the queue). Steps are
    /// cached in a dictionary, so the cost follows the tree and its neighbors, not the size of
    /// the graph; each step is computed at most once.
    /// </summary>
    private static AttractionTree ReverseSearch<T>(
        IGraphView graph, NeighborSearch<T> search, int beacon, AttractionNode root, Dictionary<int, Step> steps)
        where T : IBinaryInteger<T>
    {
        Step StepOf(int v)
        {
            if (!steps.TryGetValue(v, out var step))
            {
                step = search.Steepest(v);
                steps[v] = step;
            }

            return step;
        }

        var queue = new Queue<VertexNode>();
        if (root is VertexNode r)
        {
            queue.Enqueue(r);   // the beacon or a dead vertex: the root is a vertex itself
        }
        else if (root is DeadEdgeNode dead)
        {
            // The endpoints that slide into this dead point (U < V keeps the children ascending).
            foreach (var (p, q) in new[] { (dead.Edge.U, dead.Edge.V), (dead.Edge.V, dead.Edge.U) })
            {
                var step = StepOf(p);
                if (step.Kind == StepKind.DeadPoint && step.Next == q)
                {
                    var child = new VertexNode(p);
                    root.AddChild(child);
                    queue.Enqueue(child);
                }
            }
        }

        while (queue.TryDequeue(out var node))
        {
            var u = node.Vertex;
            foreach (var v in graph.NeighborSpan(u))
            {
                var step = StepOf(v);
                if (step.Kind == StepKind.Moves && step.Next == u)
                {
                    var child = new VertexNode(v);
                    node.AddChild(child);
                    queue.Enqueue(child);
                }
            }

            node.SortChildren();   // neighbors come in no particular order
        }

        return new AttractionTree(beacon, root);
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
