using System.Numerics;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.KernelCompute;

/// <summary>
/// The vertex kernel of the graph and of a component (MODEL.md §6, §9), by the early-exit
/// test: <c>b</c> is in the kernel when every other vertex (of the graph or of its component)
/// has a steepest step that reaches its neighbor. No tree is built.
/// </summary>
internal static class Kernels
{
    /// <summary>The vertex kernel of the graph, ascending. Empty when the graph is disconnected.</summary>
    public static int[] Kernel(IGraphView graph)
    {
        if (graph.VertexCount == 0)
        {
            return [];
        }

        var component = Component(graph, 0);
        if (component.Length < graph.VertexCount)
        {
            return [];   // disconnected
        }

        return Kernel(graph, component);
    }

    /// <summary>The vertex kernel of the component containing <paramref name="vertex"/>, ascending.</summary>
    public static int[] ComponentKernel(IGraphView graph, int vertex) => Kernel(graph, Component(graph, vertex));

    /// <summary>
    /// Whether <paramref name="beacon"/> is in the vertex kernel of the graph.
    /// </summary>
    public static bool IsInKernel(IGraphView graph, int beacon) =>
        IsInKernel(graph, beacon, [.. Enumerable.Range(0, graph.VertexCount)]);

    /// <summary>Whether <paramref name="beacon"/> is in the kernel of its own component.</summary>
    public static bool IsInComponentKernel(IGraphView graph, int beacon) =>
        IsInKernel(graph, beacon, Component(graph, beacon));

    private static int[] Kernel(IGraphView graph, int[] vertices) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Kernel<Int128>(graph, vertices)
            : Kernel<BigInteger>(graph, vertices);

    private static bool IsInKernel(IGraphView graph, int beacon, int[] vertices) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? IsInKernel(graph.NeighborIndex.CreateSearch<Int128>(beacon), beacon, SortedByDegree(graph, vertices))
            : IsInKernel(graph.NeighborIndex.CreateSearch<BigInteger>(beacon), beacon, SortedByDegree(graph, vertices));

    /// <summary>
    /// Each of <paramref name="vertices"/> is a candidate and gets the early-exit test, with the
    /// witnesses in move-to-front order: fewest edges first, and a witness that eliminates a
    /// candidate moves to the front. The order changes the number of steps, not the result.
    /// The kernel is sorted at the end. A search serves one beacon, so each candidate gets its own.
    /// </summary>
    private static int[] Kernel<T>(IGraphView graph, int[] vertices)
        where T : IBinaryInteger<T>
    {
        var order = new WitnessOrder(SortedByDegree(graph, vertices), graph.VertexCount);
        var kernel = new List<int>();
        foreach (var b in vertices)
        {
            var search = graph.NeighborIndex.CreateSearch<T>(b);
            var eliminated = false;
            for (var v = order.First; v >= 0; v = order.Next(v))
            {
                if (v != b && search.Steepest(v).Kind != StepKind.Moves)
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

        kernel.Sort();
        return [.. kernel];
    }

    /// <summary>The early-exit test for one candidate, witnesses in the given order.</summary>
    private static bool IsInKernel<T>(NeighborSearch<T> search, int beacon, int[] witnesses)
        where T : IBinaryInteger<T>
    {
        foreach (var v in witnesses)
        {
            if (v != beacon && search.Steepest(v).Kind != StepKind.Moves)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The connected component of <paramref name="start"/>, in no particular order.</summary>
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

        return [.. seen];
    }

    /// <summary><paramref name="vertices"/> by number of edges, fewest first, ties in no particular order.</summary>
    private static int[] SortedByDegree(IGraphView graph, int[] vertices)
    {
        int[] sorted = [.. vertices];
        var degrees = Array.ConvertAll(sorted, v => graph.NeighborSpan(v).Length);
        Array.Sort(degrees, sorted);
        return sorted;
    }
}
