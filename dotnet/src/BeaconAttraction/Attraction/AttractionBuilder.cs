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

        // Read it back from the root: the end, then the vertices toward the start.
        var last = motion[^1];
        var nodes = new List<AttractionNode> { EndNode(graph, beacon, last, step) };
        var plain = step.Kind == StepKind.DeadPoint ? motion.Count : motion.Count - 1;
        for (var i = plain - 1; i >= 0; i--)
        {
            nodes.Add(new VertexNode(motion[i]));
        }

        return new AttractionPath(beacon, [.. nodes]);
    }

    private static AttractionTree AttractedTree<T>(IGraphView graph, GreedyStep<T> greedy, int beacon)
        where T : IBinaryInteger<T>
    {
        // Reverse search from the beacon: u joins under w when its step moves to w. Each step is
        // computed at most once.
        var steps = new Step[graph.VertexCount];
        var links = new AttractionLinks(graph.VertexCount);
        var children = new Dictionary<int, List<int>>();
        var queue = new Queue<int>([beacon]);
        links.TreeOf[beacon] = 0;
        var count = 0;
        while (queue.TryDequeue(out var w))
        {
            count++;
            foreach (var u in graph.NeighborSpan(w))
            {
                if (links.TreeOf[u] >= 0)
                {
                    continue;
                }

                if (steps[u].Kind == StepKind.Unknown)
                {
                    steps[u] = greedy.From(u);
                }

                if (steps[u].Kind == StepKind.Moves && steps[u].Next == w)
                {
                    links.TreeOf[u] = 0;
                    links.Parent[u] = w;
                    (children.TryGetValue(w, out var list) ? list : children[w] = []).Add(u);
                    queue.Enqueue(u);
                }
            }
        }

        foreach (var (w, list) in children)
        {
            list.Sort();
            links.Children[w] = [.. list];
        }

        return new AttractionTree(beacon, new BeaconNode(beacon), count, links, index: 0, tops: []);
    }

    private static AttractionForest Forest<T>(IGraphView graph, GreedyStep<T> greedy, int beacon)
        where T : IBinaryInteger<T>
    {
        var n = graph.VertexCount;
        var steps = new Step[n];
        for (var v = 0; v < n; v++)
        {
            steps[v] = greedy.From(v);
        }

        // Children, ascending because v ascends.
        var links = new AttractionLinks(n);
        var children = new List<int>?[n];
        for (var v = 0; v < n; v++)
        {
            if (steps[v].Kind == StepKind.Moves)
            {
                links.Parent[v] = steps[v].Next;
                (children[steps[v].Next] ??= []).Add(v);
            }
        }

        for (var v = 0; v < n; v++)
        {
            if (children[v] is { } list)
            {
                links.Children[v] = [.. list];
            }
        }

        // One tree per end. Root vertices are those whose step does not move; vertices sliding
        // into the same dead point (the two endpoints of its edge) share a tree.
        var groups = new Dictionary<(int A, int B), (AttractionNode Root, List<int> Tops)>();
        for (var v = 0; v < n; v++)
        {
            var step = steps[v];
            if (step.Kind == StepKind.Moves)
            {
                continue;
            }

            if (step.Kind == StepKind.DeadPoint)
            {
                var key = (Math.Min(v, step.Next), Math.Max(v, step.Next));
                if (!groups.TryGetValue(key, out var group))
                {
                    group = (EndNode(graph, beacon, v, step), []);
                    groups[key] = group;
                }

                group.Tops.Add(v);
            }
            else
            {
                groups[(v, -1)] = (EndNode(graph, beacon, v, step), []);
            }
        }

        // Members of each tree, breadth-first, to number the trees and count them.
        var built = new List<(AttractionNode Root, int[] Tops, int Count, int Min)>();
        foreach (var (root, tops) in groups.Values)
        {
            var start = root is VertexNode rv ? [rv.Vertex] : tops;
            var queue = new Queue<int>(start);
            int count = 0, min = int.MaxValue;
            while (queue.TryDequeue(out var v))
            {
                count++;
                min = Math.Min(min, v);
                foreach (var c in links.Children[v])
                {
                    queue.Enqueue(c);
                }
            }

            built.Add((root, [.. tops], count, min));
        }

        built.Sort((a, b) => (a.Root is BeaconNode, b.Root is BeaconNode) switch
        {
            (true, false) => -1,
            (false, true) => 1,
            _ => a.Min.CompareTo(b.Min),
        });

        var trees = new AttractionTree[built.Count];
        for (var i = 0; i < trees.Length; i++)
        {
            var (root, tops, count, _) = built[i];
            var queue = new Queue<int>(root is VertexNode rv ? [rv.Vertex] : tops);
            while (queue.TryDequeue(out var v))
            {
                links.TreeOf[v] = i;
                foreach (var c in links.Children[v])
                {
                    queue.Enqueue(c);
                }
            }

            trees[i] = new AttractionTree(beacon, root, count, links, i, tops);
        }

        return new AttractionForest(beacon, trees);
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

    /// <summary>The dead point on the edge from <paramref name="v"/> toward <paramref name="w"/>.</summary>
    private static DeadEdgeNode DeadEdge(IGraphView graph, int beacon, int v, int w)
    {
        var pv = graph.Position(v);
        var pw = graph.Position(w);
        var pb = graph.Position(beacon);
        BigInteger n = 0, m = 0;
        for (var i = 0; i < pv.Length; i++)
        {
            BigInteger r = pw[i] - pv[i];
            n += ((BigInteger)pb[i] - pv[i]) * r;
            m += r * r;
        }

        var point = DeadPoint.Coordinates(pv, pw, n, m, graph.Precision);
        return new DeadEdgeNode(new Edge(v, w).Normalized(), Array.AsReadOnly(point));
    }
}
