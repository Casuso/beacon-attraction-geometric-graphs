using System.Numerics;
using BeaconAttraction.AttractionCompute;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.KernelCompute;

/// <summary>
/// The vertex kernel of the graph and of a component (MODEL.md §6, §9), by the early-exit
/// test: <c>b</c> is in the kernel when every other vertex (of the graph or of its component)
/// has a greedy step that reaches its neighbor. No tree is built.
/// </summary>
internal static class Kernels
{
    /// <summary>K_V(G), ascending. Empty when the graph is disconnected.</summary>
    public static int[] Of(IGraphView graph)
    {
        if (graph.VertexCount == 0)
        {
            return [];
        }

        var all = Component(graph, 0);
        return all.Length == graph.VertexCount ? Of(graph, all) : [];
    }

    /// <summary>K_V(C) of the component containing <paramref name="vertex"/>, ascending.</summary>
    public static int[] OfComponent(IGraphView graph, int vertex) => Of(graph, Component(graph, vertex));

    /// <summary>
    /// Whether <paramref name="beacon"/> is in K_V(G). No connectivity check: in a disconnected
    /// graph, the vertex of another component closest to the beacon cannot step closer.
    /// </summary>
    public static bool Contains(IGraphView graph, int beacon) =>
        Contains(graph, beacon, [.. Enumerable.Range(0, graph.VertexCount)]);

    /// <summary>Whether <paramref name="beacon"/> is in the kernel of its own component.</summary>
    public static bool ContainsInComponent(IGraphView graph, int beacon) =>
        Contains(graph, beacon, Component(graph, beacon));

    private static int[] Of(IGraphView graph, int[] members) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Of(new GreedyStep<Int128>(graph), graph, members)
            : Of(new GreedyStep<BigInteger>(graph), graph, members);

    private static bool Contains(IGraphView graph, int beacon, int[] members) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Contains(new GreedyStep<Int128>(graph), beacon, ByDegree(graph, members))
            : Contains(new GreedyStep<BigInteger>(graph), beacon, ByDegree(graph, members));

    /// <summary>
    /// Every candidate of <paramref name="members"/> (ascending) gets the early-exit test, with
    /// the witnesses in move-to-front order: fewest edges first, and a witness that eliminates
    /// a candidate moves to the front. The order changes the number of steps, not the result.
    /// </summary>
    private static int[] Of<T>(GreedyStep<T> greedy, IGraphView graph, int[] members)
        where T : IBinaryInteger<T>
    {
        var order = new WitnessOrder(ByDegree(graph, members), graph.VertexCount);
        var kernel = new List<int>();
        foreach (var b in members)
        {
            var eliminated = false;
            for (var v = order.First; v >= 0; v = order.Next(v))
            {
                if (v != b && greedy.From(v, b).Kind != StepKind.Moves)
                {
                    order.MoveToFront(v);
                    eliminated = true;
                    break;
                }
            }

            if (!eliminated)
            {
                kernel.Add(b);
            }
        }

        return [.. kernel];
    }

    /// <summary>The early-exit test for one candidate, witnesses in the given order.</summary>
    private static bool Contains<T>(GreedyStep<T> greedy, int beacon, int[] witnesses)
        where T : IBinaryInteger<T>
    {
        foreach (var v in witnesses)
        {
            if (v != beacon && greedy.From(v, beacon).Kind != StepKind.Moves)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The connected component of <paramref name="start"/>, ascending.</summary>
    private static int[] Component(IGraphView graph, int start)
    {
        var seen = new HashSet<int> { start };
        var stack = new Stack<int>([start]);
        while (stack.TryPop(out var u))
        {
            foreach (var v in graph.NeighborSpan(u))
            {
                if (seen.Add(v))
                {
                    stack.Push(v);
                }
            }
        }

        var component = seen.ToArray();
        Array.Sort(component);
        return component;
    }

    /// <summary>
    /// <paramref name="members"/> (ascending) by number of edges, fewest first, ties by id: a
    /// counting sort, <c>O(n + maximum degree)</c>.
    /// </summary>
    private static int[] ByDegree(IGraphView graph, int[] members)
    {
        var maxDegree = 0;
        foreach (var v in members)
        {
            maxDegree = Math.Max(maxDegree, graph.NeighborSpan(v).Length);
        }

        var start = new int[maxDegree + 2];
        foreach (var v in members)
        {
            start[graph.NeighborSpan(v).Length + 1]++;
        }

        for (var d = 1; d < start.Length; d++)
        {
            start[d] += start[d - 1];
        }

        var sorted = new int[members.Length];
        foreach (var v in members)
        {
            sorted[start[graph.NeighborSpan(v).Length]++] = v;
        }

        return sorted;
    }
}
