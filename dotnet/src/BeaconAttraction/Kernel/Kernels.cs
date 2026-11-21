using System.Numerics;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction;

/// <summary>
/// The vertex kernel of the graph and of a component (MODEL.md §6, §9), by the early-exit
/// test: <c>b</c> is in the kernel when every other vertex (of the graph or of its component)
/// has a steepest step that reaches its neighbor. No tree is built.
/// </summary>
internal static class Kernels
{
    /// <summary>
    /// A kernel loop goes parallel from this many candidates (or remaining witnesses): each one
    /// can cost many steps, so far fewer than <see cref="ParallelLoop.MinParallelCount"/> already
    /// pay off. Measured (docs/research/parallel-benchmarks.md): where candidates fail at once,
    /// it loses about 1.5 µs; where they test many witnesses, parallel wins from 8.
    /// </summary>
    private const int MinParallelCount = 64;

    /// <summary>
    /// <see cref="IsInKernel{T}"/> tries this many witnesses sequentially before going parallel.
    /// Measured (docs/research/parallel-benchmarks.md): failing candidates fail at the first
    /// witnesses (fewest edges first) or test hundreds, and 128 steps cost about two to three
    /// times a parallel loop's start.
    /// </summary>
    private const int SequentialWitnesses = 128;

    /// <summary>The vertex kernel of the graph, ascending. Empty when the graph is disconnected.</summary>
    public static int[] Kernel(IGraphView graph, ParallelOptions? parallel)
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

        return Kernel(graph, component, parallel);
    }

    /// <summary>The vertex kernel of the component containing <paramref name="vertex"/>, ascending.</summary>
    public static int[] ComponentKernel(IGraphView graph, int vertex, ParallelOptions? parallel) =>
        Kernel(graph, Component(graph, vertex), parallel);

    /// <summary>
    /// Whether <paramref name="beacon"/> is in the vertex kernel of the graph.
    /// </summary>
    public static bool IsInKernel(IGraphView graph, int beacon, ParallelOptions? parallel) =>
        IsInKernel(graph, beacon, [.. Enumerable.Range(0, graph.VertexCount)], parallel);

    /// <summary>Whether <paramref name="beacon"/> is in the kernel of its own component.</summary>
    public static bool IsInComponentKernel(IGraphView graph, int beacon, ParallelOptions? parallel) =>
        IsInKernel(graph, beacon, Component(graph, beacon), parallel);

    private static int[] Kernel(IGraphView graph, int[] vertices, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? Kernel<Int128>(graph, vertices, parallel)
            : Kernel<BigInteger>(graph, vertices, parallel);

    private static bool IsInKernel(IGraphView graph, int beacon, int[] vertices, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? IsInKernel<Int128>(graph, beacon, SortedByDegree(graph, vertices), parallel)
            : IsInKernel<BigInteger>(graph, beacon, SortedByDegree(graph, vertices), parallel);

    /// <summary>
    /// Each of <paramref name="vertices"/> is a candidate and gets the early-exit test, with the
    /// witnesses in move-to-front order: fewest edges first, and a witness that eliminates a
    /// candidate moves to the front. The order changes the number of steps, not the result.
    /// The kernel is sorted at the end.
    /// </summary>
    /// <remarks>
    /// In parallel, the candidates are shared among the threads, and each thread keeps its own
    /// move-to-front order (two arrays of the graph's size). Each candidate writes only its
    /// own entry of the result.
    /// </remarks>
    private static int[] Kernel<T>(IGraphView graph, int[] vertices, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var witnesses = SortedByDegree(graph, vertices);
        var inKernel = new bool[vertices.Length];
        ParallelLoop.For(
            vertices.Length,
            parallel,
            () => new WitnessOrder(witnesses, graph.VertexCount),
            (i, order) => inKernel[i] = PassesEveryWitness<T>(graph, vertices[i], order),
            MinParallelCount);

        var kernel = vertices.Where((_, i) => inKernel[i]).ToArray();
        Array.Sort(kernel);
        return kernel;
    }

    /// <summary>
    /// The early-exit test for candidate <paramref name="beacon"/>, witnesses in move-to-front
    /// order: the witness that eliminates it moves to the front. A search serves one beacon, so
    /// each candidate gets its own.
    /// </summary>
    private static bool PassesEveryWitness<T>(IGraphView graph, int beacon, WitnessOrder order)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);
        for (var v = order.First; v >= 0; v = order.Next(v))
        {
            if (Fails(search, beacon, v))
            {
                order.MoveToFront(v);
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The early-exit test for one candidate, witnesses in the given order. The first
    /// <see cref="SequentialWitnesses"/> are tried sequentially; if the candidate survives them,
    /// the rest can run in parallel, all stopped at the first witness that fails.
    /// </summary>
    private static bool IsInKernel<T>(IGraphView graph, int beacon, int[] witnesses, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);
        var token = parallel?.CancellationToken ?? CancellationToken.None;
        var first = Math.Min(SequentialWitnesses, witnesses.Length);
        for (var i = 0; i < first; i++)
        {
            token.ThrowIfCancellationRequested();
            if (Fails(search, beacon, witnesses[i]))
            {
                return false;
            }
        }

        var rest = witnesses[first..];
        var anyFails = ParallelLoop.Any(
            rest.Length,
            parallel,
            () => graph.NeighborIndex.CreateSearch<T>(beacon),
            (i, threadSearch) => Fails(threadSearch, beacon, rest[i]),
            MinParallelCount);
        return !anyFails;
    }

    /// <summary>
    /// Whether witness <paramref name="v"/> keeps <paramref name="beacon"/> out of the kernel:
    /// its steepest step does not reach a neighbor.
    /// </summary>
    private static bool Fails<T>(NeighborSearch<T> search, int beacon, int v)
        where T : IBinaryInteger<T> =>
        v != beacon && search.Steepest(v).Kind != StepKind.Moves;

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
