using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Attraction;

/// <summary>Builds the attraction results (MODEL.md §6) from greedy steps.</summary>
internal static class AttractionBuilder
{
    public static AttractionPath Path(IGraphView graph, int beacon, int vertex) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Path(graph, new GreedyStep<Int128>(graph, beacon), beacon, vertex)
            : Path(graph, new GreedyStep<BigInteger>(graph, beacon), beacon, vertex);

    public static AttractionTree AttractedTree(IGraphView graph, int beacon) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? AttractedTree(graph, new GreedyStep<Int128>(graph, beacon), beacon)
            : AttractedTree(graph, new GreedyStep<BigInteger>(graph, beacon), beacon);

    public static AttractionForest Forest(IGraphView graph, int beacon) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Forest(graph, new GreedyStep<Int128>(graph, beacon), beacon)
            : Forest(graph, new GreedyStep<BigInteger>(graph, beacon), beacon);

    private static AttractionPath Path<T>(IGraphView graph, GreedyStep<T> greedy, int beacon, int vertex)
        where T : IBinaryInteger<T>
    {
        // Follow the motion; the distance to the beacon strictly decreases, so no vertex repeats.
        var motion = new List<int> { vertex };
        var step = greedy.From(vertex);
        while (step.Kind == StepKind.Moves)
        {
            motion.Add(step.Next);
            step = greedy.From(step.Next);
        }

        // Link it from the root: the end, then the vertices back to the start, one child each.
        var root = EndNode(graph, beacon, motion[^1], step);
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

    private static AttractionTree AttractedTree<T>(IGraphView graph, GreedyStep<T> greedy, int beacon)
        where T : IBinaryInteger<T>
    {
        // Reverse search from the beacon: a neighbor v of a tree vertex u joins under u when its
        // step moves to u. A vertex's step never changes, so it joins at most once (when its
        // Next leaves the queue), and the beacon never joins (its step is AtBeacon).
        // Steps are cached in a dictionary, so the cost follows the tree and its neighbors, not
        // the size of the graph; each step is computed at most once.
        var steps = new Dictionary<int, Step>();
        var root = new BeaconNode(beacon);
        var queue = new Queue<VertexNode>([root]);
        var count = 0;
        while (queue.TryDequeue(out var node))
        {
            count++;
            var u = node.Vertex;
            foreach (var v in graph.NeighborSpan(u))
            {
                if (!steps.TryGetValue(v, out var step))
                {
                    step = greedy.From(v);
                    steps[v] = step;
                }

                if (step.Kind == StepKind.Moves && step.Next == u)
                {
                    var child = new VertexNode(v);
                    node.AddChild(child);
                    queue.Enqueue(child);
                }
            }

            node.SortChildren();   // neighbors come in no particular order
        }

        return new AttractionTree(beacon, root, count);
    }

    private static AttractionForest Forest<T>(IGraphView graph, GreedyStep<T> greedy, int beacon)
        where T : IBinaryInteger<T>
    {
        var n = graph.VertexCount;
        var steps = new Step[n];
        var nodes = new VertexNode[n];
        for (var v = 0; v < n; v++)
        {
            steps[v] = greedy.From(v);
            nodes[v] = steps[v].Kind switch
            {
                StepKind.AtBeacon => new BeaconNode(v),
                StepKind.Tie => new DeadVertexNode(v, StuckReason.Tie),
                StepKind.NoDescent => new DeadVertexNode(v, StuckReason.NoDescent),
                _ => new VertexNode(v),
            };
        }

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
                default:
                    roots.Add(nodes[v]);   // the beacon or a dead vertex: the root itself
                    break;
            }
        }

        // One tree per root, ordered: the beacon's tree first, then by smallest vertex id.
        var trees = roots
            .Select(root => (Root: root, Members: Members(root)))
            .OrderBy(t => t.Root is BeaconNode ? 0 : 1)
            .ThenBy(t => t.Members.Min)
            .Select(t => new AttractionTree(beacon, t.Root, t.Members.Count))
            .ToArray();
        return new AttractionForest(beacon, trees);
    }

    /// <summary>The number of vertices under (and including) a root, and the smallest id.</summary>
    private static (int Count, int Min) Members(AttractionNode root)
    {
        int count = 0, min = int.MaxValue;
        var stack = new Stack<AttractionNode>([root]);
        while (stack.TryPop(out var node))
        {
            if (node is VertexNode v)
            {
                count++;
                min = Math.Min(min, v.Vertex);
            }

            foreach (var child in node.Children)
            {
                stack.Push(child);
            }
        }

        return (count, min);
    }

    /// <summary>The end node for a vertex whose step does not move.</summary>
    private static AttractionNode EndNode(IGraphView graph, int beacon, int v, Step step) => step.Kind switch
    {
        StepKind.AtBeacon => new BeaconNode(beacon),
        StepKind.Tie => new DeadVertexNode(v, StuckReason.Tie),
        StepKind.NoDescent => new DeadVertexNode(v, StuckReason.NoDescent),
        StepKind.DeadPoint => DeadEdge(graph, beacon, v, step.Next),
        _ => throw new InvalidOperationException($"Vertex {v} does not end here ({step.Kind})."),
    };

    /// <summary>The dead point on the edge from <paramref name="u"/> toward <paramref name="v"/>.</summary>
    private static DeadEdgeNode DeadEdge(IGraphView graph, int beacon, int u, int v)
    {
        var pu = graph.Position(u);
        var pv = graph.Position(v);
        var pb = graph.Position(beacon);
        BigInteger n = 0, m = 0;
        for (var i = 0; i < pu.Length; i++)
        {
            BigInteger r = pv[i] - pu[i];
            n += ((BigInteger)pb[i] - pu[i]) * r;
            m += r * r;
        }

        var point = DeadPoint.Coordinates(pu, pv, n, m, graph.Precision);
        return new DeadEdgeNode(new Edge(u, v).Normalized(), Array.AsReadOnly(point));
    }
}
