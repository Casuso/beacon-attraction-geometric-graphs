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
/// <remarks>
/// A component is a connected component; in a directed graph, a weakly connected one (the arcs
/// taken either way), which attraction never leaves either. In a directed graph, a kernel
/// vertex must be reached from every vertex, which only the vertices of one strongly connected
/// part can be, so the kernel lists test only them.
/// </remarks>
internal static class Kernels
{
    /// <summary>
    /// The vertex kernel of the graph, ascending. Empty when the graph is disconnected, or
    /// when no vertex is reached from every vertex.
    /// </summary>
    public static int[] Kernel(IGraphView graph, ParallelOptions? parallel)
    {
        if (graph.VertexCount == 0)
        {
            return [];
        }

        var component = graph.Component(0);
        if (component.Length < graph.VertexCount)
        {
            return [];   // disconnected
        }

        return Kernel(graph, component, parallel);
    }

    /// <summary>The vertex kernel of the component containing <paramref name="vertex"/>, ascending.</summary>
    public static int[] ComponentKernel(IGraphView graph, int vertex, ParallelOptions? parallel) =>
        Kernel(graph, graph.Component(vertex), parallel);

    /// <summary>
    /// Whether <paramref name="beacon"/> is in the vertex kernel of the graph.
    /// </summary>
    public static bool IsInKernel(IGraphView graph, int beacon, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? IsInKernel<Int128>(graph, beacon, graph.VerticesByOutDegree(), parallel)
            : IsInKernel<BigInteger>(graph, beacon, graph.VerticesByOutDegree(), parallel);

    /// <summary>Whether <paramref name="beacon"/> is in the kernel of its own component.</summary>
    public static bool IsInComponentKernel(IGraphView graph, int beacon, ParallelOptions? parallel) =>
        IsInKernel(graph, beacon, graph.Component(beacon), parallel);

    /// <summary>
    /// The smallest vertex in the kernel of <paramref name="component"/>, or -1 when its kernel
    /// is empty. The candidates are tested in ascending order, and the first that passes is the
    /// answer: the rest are not tested.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="component">A component of the graph, as from <see cref="GraphViewExtensions.Component"/>.</param>
    /// <param name="parallel">Options test each candidate's witnesses in parallel once it has passed the first ones.</param>
    public static int SmallestKernelVertex(IGraphView graph, int[] component, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? SmallestKernelVertex<Int128>(graph, component, parallel)
            : SmallestKernelVertex<BigInteger>(graph, component, parallel);

    /// <summary>
    /// The kernel of <paramref name="component"/>: its candidates (<see cref="Candidates"/>) get
    /// the early-exit test, against every vertex of the component.
    /// </summary>
    private static int[] Kernel(IGraphView graph, int[] component, ParallelOptions? parallel)
    {
        var candidates = Candidates(graph, component);
        if (candidates.Length == 0)
        {
            return [];
        }

        var witnesses = ByOutDegree(graph, component);
        return graph.QueryArithmetic == ArithmeticPath.Int128
            ? Kernel<Int128>(graph, candidates, witnesses, parallel)
            : Kernel<BigInteger>(graph, candidates, witnesses, parallel);
    }

    private static bool IsInKernel(IGraphView graph, int beacon, int[] vertices, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? IsInKernel<Int128>(graph, beacon, ByOutDegree(graph, vertices), parallel)
            : IsInKernel<BigInteger>(graph, beacon, ByOutDegree(graph, vertices), parallel);

    /// <summary>
    /// Each of <paramref name="candidates"/> gets the early-exit test, with the witnesses in
    /// move-to-front order: fewest out-neighbors first, and a witness that eliminates a
    /// candidate moves to the front. The order changes the number of steps, not the result.
    /// The kernel is sorted at the end.
    /// </summary>
    /// <remarks>
    /// In parallel, the candidates are shared among the threads, and each thread keeps its own
    /// move-to-front order (two arrays of the graph's size). Each candidate writes only its
    /// own entry of the result.
    /// </remarks>
    private static int[] Kernel<T>(IGraphView graph, int[] candidates, ReadOnlyMemory<int> witnesses, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var inKernel = new bool[candidates.Length];
        ParallelLoop.For(
            candidates.Length,
            parallel,
            () => new WitnessOrder(witnesses.Span, graph.VertexCount),
            (i, order) => inKernel[i] = PassesEveryWitness<T>(graph, candidates[i], order),
            graph.NeighborIndex.Thresholds.KernelLoop);

        var kernel = candidates.Where((_, i) => inKernel[i]).ToArray();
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
    /// <see cref="ParallelThresholds.SequentialWitnesses"/> are tried sequentially; if the candidate survives them,
    /// the rest can run in parallel, all stopped at the first witness that fails.
    /// </summary>
    private static bool IsInKernel<T>(IGraphView graph, int beacon, ReadOnlyMemory<int> witnesses, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var search = graph.NeighborIndex.CreateSearch<T>(beacon);
        var token = parallel?.CancellationToken ?? CancellationToken.None;
        var first = Math.Min(graph.NeighborIndex.Thresholds.SequentialWitnesses, witnesses.Length);
        for (var i = 0; i < first; i++)
        {
            token.ThrowIfCancellationRequested();
            if (Fails(search, beacon, witnesses.Span[i]))
            {
                return false;
            }
        }

        var rest = witnesses[first..];
        var anyFails = ParallelLoop.Any(
            rest.Length,
            parallel,
            () => graph.NeighborIndex.CreateSearch<T>(beacon),
            (i, threadSearch) => Fails(threadSearch, beacon, rest.Span[i]),
            graph.NeighborIndex.Thresholds.KernelLoop);
        return !anyFails;
    }

    /// <summary>
    /// The candidates of <paramref name="component"/> in ascending order, each given the
    /// early-exit test of <see cref="IsInKernel{T}"/> until one passes. Each candidate keeps
    /// the witnesses in their order by out-degree: a move-to-front order would cost two arrays
    /// of the graph's size, which a small component of a large graph should not pay.
    /// </summary>
    private static int SmallestKernelVertex<T>(IGraphView graph, int[] component, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        int[] candidates = [.. Candidates(graph, component)];
        Array.Sort(candidates);
        var witnesses = ByOutDegree(graph, component);
        foreach (var candidate in candidates)
        {
            if (IsInKernel<T>(graph, candidate, witnesses, parallel))
            {
                return candidate;
            }
        }

        return -1;
    }

    /// <summary>
    /// Whether witness <paramref name="v"/> keeps <paramref name="beacon"/> out of the kernel:
    /// its steepest step does not reach a neighbor.
    /// </summary>
    private static bool Fails<T>(NeighborSearch<T> search, int beacon, int v)
        where T : IBinaryInteger<T> =>
        v != beacon && search.Steepest(v).Kind != StepKind.Moves;

    /// <summary>
    /// The vertices of <paramref name="component"/> that can attract all of it: those that
    /// every vertex of it reaches. In an undirected graph that is all of it (it is connected).
    /// </summary>
    private static int[] Candidates(IGraphView graph, int[] component) =>
        graph.Kind == GraphKind.Directed ? ReachedByAll(graph, component) : component;

    /// <summary>
    /// The vertices of a weakly connected <paramref name="component"/> of a directed graph that
    /// every vertex of it reaches: its strongly connected part that no arc leaves, when it has
    /// just one; otherwise none.
    /// </summary>
    /// <remarks>
    /// The component is searched backward, against the arcs, from each vertex not found yet.
    /// If some vertex <c>m</c> is reached by every vertex, the last search starts at one too:
    /// the search that finds <c>m</c> starts at a vertex that <c>m</c> reaches, which every
    /// vertex then reaches, so that search finds every vertex not found before. One more
    /// backward search tells whether every vertex reaches that start. If so, the vertices
    /// that every vertex reaches are those the start reaches: each of them reaches the start
    /// back, so they are its strongly connected part. Three searches, linear in the
    /// component's size.
    /// </remarks>
    private static int[] ReachedByAll(IGraphView graph, int[] component)
    {
        var found = new HashSet<int>();
        var last = component[0];
        foreach (var v in component)
        {
            if (!found.Contains(v))
            {
                last = v;
                graph.AddReachable(v, forward: false, backward: true, found);
            }
        }

        var reachingLast = new HashSet<int>();
        graph.AddReachable(last, forward: false, backward: true, reachingLast);
        if (reachingLast.Count < component.Length)
        {
            return [];   // two or more parts that no arc leaves
        }

        var part = new HashSet<int>();
        graph.AddReachable(last, forward: true, backward: false, part);
        return [.. part];
    }

    /// <summary>
    /// <paramref name="vertices"/> by number of out-neighbors, fewest first. The whole graph's
    /// order is the graph's own (a frozen graph keeps it); a smaller component is sorted, which
    /// costs its own size.
    /// </summary>
    private static ReadOnlyMemory<int> ByOutDegree(IGraphView graph, int[] vertices)
    {
        if (vertices.Length == graph.VertexCount)
        {
            return graph.VerticesByOutDegree();
        }

        return graph.SortByOutDegree(vertices);
    }
}
