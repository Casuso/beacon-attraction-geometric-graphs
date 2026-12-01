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
/// <para>
/// A component is a connected component; in a directed graph, a weakly connected one (the arcs
/// taken either way), which attraction never leaves either. In a directed graph, a kernel
/// vertex must be reached by every vertex, which only the vertices of one strongly connected
/// part can be, so the kernel lists test only the vertices reached by all of the component:
/// its kernel candidates.
/// </para>
/// <para>
/// A frozen graph keeps its components and the vertices reached by all of each
/// (<see cref="ComponentTable"/>), so its kernel queries make no graph search, and the single
/// tests return false at once for a beacon that is not a candidate. The mutable graph searches
/// its components on each call: with one flag per vertex when the search may cover the whole
/// graph (<see cref="Kernel(IGraphView, ParallelOptions?)"/>), and with a hash set for one
/// component, which may be much smaller.
/// </para>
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

        if (graph.KeptComponents is { } kept)
        {
            if (kept.ComponentCount > 1)
            {
                return [];   // disconnected
            }

            return Kernel(graph, kept.ComponentVertices(0), parallel);
        }

        // A mutable graph: the search from vertex 0 is expected to find every vertex, so it marks
        // them with one flag each.
        var found = new VertexFlags(graph.VertexCount);
        var component = graph.AddReachable(0, forward: true, backward: graph.Kind == GraphKind.Directed, found);
        if (component.Count < graph.VertexCount)
        {
            return [];   // disconnected
        }

        return Kernel(graph, component.ToArray(), parallel);
    }

    /// <summary>The vertex kernel of the component containing <paramref name="vertex"/>, ascending.</summary>
    public static int[] ComponentKernel(IGraphView graph, int vertex, ParallelOptions? parallel) =>
        Kernel(graph, graph.Component(vertex), parallel);

    /// <summary>
    /// Whether <paramref name="beacon"/> is in the vertex kernel of the graph. With kept
    /// components, false at once when the graph is disconnected or some vertex does not reach
    /// the beacon.
    /// </summary>
    public static bool IsInKernel(IGraphView graph, int beacon, ParallelOptions? parallel)
    {
        if (graph.KeptComponents is { } kept && (kept.ComponentCount > 1 || !kept.IsReachedByAll(beacon)))
        {
            return false;   // disconnected, or some vertex does not reach the beacon
        }

        return graph.QueryArithmetic == ArithmeticPath.Int128
            ? IsInKernel<Int128>(graph, beacon, graph.VerticesByOutDegree(), parallel)
            : IsInKernel<BigInteger>(graph, beacon, graph.VerticesByOutDegree(), parallel);
    }

    /// <summary>
    /// Whether <paramref name="beacon"/> is in the kernel of its own component. With kept
    /// components, false at once when some vertex of its component does not reach the beacon.
    /// </summary>
    public static bool IsInComponentKernel(IGraphView graph, int beacon, ParallelOptions? parallel)
    {
        if (graph.KeptComponents is { } kept && !kept.IsReachedByAll(beacon))
        {
            return false;   // some vertex of its component does not reach the beacon
        }

        return IsInKernel(graph, beacon, graph.Component(beacon), parallel);
    }

    /// <summary>
    /// The smallest vertex in the kernel of <paramref name="component"/>, or -1 when its kernel
    /// is empty. The candidates are tested in ascending order, and the first that passes is the
    /// answer: the rest are not tested.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="component">A component of the graph, as from <see cref="GraphViewExtensions.Component"/>.</param>
    /// <param name="parallel">Options test each candidate's witnesses in parallel once it has passed the first ones.</param>
    public static int SmallestKernelVertex(IGraphView graph, ReadOnlyMemory<int> component, ParallelOptions? parallel) =>
        graph.QueryArithmetic == ArithmeticPath.Int128
            ? SmallestKernelVertex<Int128>(graph, component, parallel)
            : SmallestKernelVertex<BigInteger>(graph, component, parallel);

    /// <summary>
    /// The kernel of <paramref name="component"/>: its candidates (<see cref="Candidates"/>) get
    /// the early-exit test, against every vertex of the component.
    /// </summary>
    private static int[] Kernel(IGraphView graph, ReadOnlyMemory<int> component, ParallelOptions? parallel)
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

    private static bool IsInKernel(IGraphView graph, int beacon, ReadOnlyMemory<int> vertices, ParallelOptions? parallel) =>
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
    private static int[] Kernel<T>(IGraphView graph, ReadOnlyMemory<int> candidates, ReadOnlyMemory<int> witnesses, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        var inKernel = new bool[candidates.Length];
        ParallelLoop.For(
            candidates.Length,
            parallel,
            () => new WitnessOrder(witnesses.Span, graph.VertexCount),
            (i, order) => inKernel[i] = PassesEveryWitness<T>(graph, candidates.Span[i], order),
            graph.NeighborIndex.Thresholds.KernelLoop);

        var kernel = new List<int>();
        for (var i = 0; i < candidates.Length; i++)
        {
            if (inKernel[i])
            {
                kernel.Add(candidates.Span[i]);
            }
        }

        kernel.Sort();
        return [.. kernel];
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
    private static int SmallestKernelVertex<T>(IGraphView graph, ReadOnlyMemory<int> component, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        // A copy of its own, to sort: a mutable graph's component comes in no particular order.
        var candidates = Candidates(graph, component).ToArray();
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
    /// A frozen directed graph keeps them; otherwise three graph searches find them, with one
    /// flag per vertex when the component is the whole graph, and with hash sets when it may be
    /// much smaller.
    /// </summary>
    private static ReadOnlyMemory<int> Candidates(IGraphView graph, ReadOnlyMemory<int> component)
    {
        if (graph.Kind == GraphKind.Undirected)
        {
            return component;
        }

        if (graph.KeptComponents is { } kept)
        {
            var componentNumber = kept.ComponentNumber(component.Span[0]);
            return kept.ReachedByAll(componentNumber);
        }

        // The whole of a mutable graph: one flag per vertex.
        if (component.Length == graph.VertexCount)
        {
            var foundFlags = new VertexFlags(graph.VertexCount);
            var reachingLastFlags = new VertexFlags(graph.VertexCount);
            var reachedFromLastFlags = new VertexFlags(graph.VertexCount);
            return graph.ReachedByAll(component.Span, foundFlags, reachingLastFlags, reachedFromLastFlags);
        }

        // One component of a mutable graph, which may be much smaller than the graph: hash sets.
        var found = new VertexHashSet();
        var reachingLast = new VertexHashSet();
        var reachedFromLast = new VertexHashSet();
        return graph.ReachedByAll(component.Span, found, reachingLast, reachedFromLast);
    }

    /// <summary>
    /// <paramref name="vertices"/> by number of out-neighbors, fewest first. The whole graph's
    /// order is the graph's own (a frozen graph keeps it); a smaller component is sorted, which
    /// costs its own size.
    /// </summary>
    private static ReadOnlyMemory<int> ByOutDegree(IGraphView graph, ReadOnlyMemory<int> vertices)
    {
        if (vertices.Length == graph.VertexCount)
        {
            return graph.VerticesByOutDegree();
        }

        return graph.SortByOutDegree(vertices.Span);
    }
}
