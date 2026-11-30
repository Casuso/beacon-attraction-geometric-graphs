using System.Runtime.CompilerServices;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;

namespace BeaconAttraction;

/// <summary>
/// What the attraction algorithms read from a graph (mutable or frozen, undirected or
/// directed). They work on arcs: a step from <c>u</c> follows an arc <c>u→v</c>. An undirected
/// graph has both arcs of every edge, and its in-neighbors are its out-neighbors.
/// </summary>
internal interface IGraphView
{
    int Dimension { get; }

    int VertexCount { get; }

    /// <summary>Whether the links are edges or arcs: only arcs let a vertex's in-neighbors differ from its out-neighbors.</summary>
    GraphKind Kind { get; }

    Precision Precision { get; }

    /// <summary>The arithmetic for a query: from the coordinate differences (MODEL.md §8.2).</summary>
    ArithmeticPath QueryArithmetic { get; }

    /// <summary>The coordinates of a vertex as stored, <c>value · 10^k</c> (no copy).</summary>
    ReadOnlySpan<Int128> ScaledCoordinates(int vertex);

    /// <summary>
    /// The vertices a step from <paramref name="vertex"/> can move to: the heads of its arcs,
    /// its neighbors in an undirected graph (no copy).
    /// </summary>
    ReadOnlySpan<int> OutNeighborSpan(int vertex);

    /// <summary>
    /// The vertices that can step to <paramref name="vertex"/>: the tails of the arcs into it,
    /// its neighbors in an undirected graph, the same span as <see cref="OutNeighborSpan"/> (no copy).
    /// </summary>
    ReadOnlySpan<int> InNeighborSpan(int vertex);

    /// <summary>How the steepest neighbor is found (MODEL.md §7).</summary>
    NeighborIndex NeighborIndex { get; }

    /// <summary>
    /// Every vertex, fewest out-neighbors first (ties in no particular order): the witness order
    /// of the kernel tests. A frozen graph keeps it; the mutable graph sorts on each call.
    /// </summary>
    ReadOnlyMemory<int> VerticesByOutDegree();

    /// <summary>
    /// The components a frozen graph finds once and keeps, with the vertices reached by all of
    /// each (MODEL.md §9, "Components"); <see langword="null"/> for the mutable graph, whose
    /// components change with every link, so its queries search them on each call.
    /// </summary>
    ComponentTable? KeptComponents { get; }
}

/// <summary>
/// What every graph computes the same way from an <see cref="IGraphView"/>. The names differ
/// from the public members that call them (an instance member always wins over an
/// extension of the same name, so it would call itself).
/// </summary>
internal static class GraphViewExtensions
{
    /// <summary>Throws if <paramref name="vertex"/> is not a vertex of the graph.</summary>
    public static void CheckVertex(
        this IGraphView graph, int vertex, [CallerArgumentExpression(nameof(vertex))] string? name = null)
    {
        if (vertex < 0 || vertex >= graph.VertexCount)
        {
            throw new ArgumentOutOfRangeException(
                name, vertex, $"There is no vertex {vertex}; the graph has {graph.VertexCount}.");
        }
    }

    /// <summary>The coordinates of a vertex in original units.</summary>
    public static decimal[] DecimalCoordinates(this IGraphView graph, int vertex)
    {
        graph.CheckVertex(vertex);
        var scaled = graph.ScaledCoordinates(vertex);
        var result = new decimal[scaled.Length];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = graph.Precision.ToDecimal(scaled[i]);
        }

        return result;
    }

    /// <summary>
    /// Whether <c>u→v</c> is an arc (in an undirected graph, whether <c>u–v</c> is an edge), by
    /// searching the shorter list: the out-neighbors of <paramref name="u"/> or the in-neighbors
    /// of <paramref name="v"/>.
    /// </summary>
    public static bool ContainsArc(this IGraphView graph, int u, int v)
    {
        graph.CheckVertex(u);
        graph.CheckVertex(v);
        var outOfU = graph.OutNeighborSpan(u);
        var intoV = graph.InNeighborSpan(v);
        return outOfU.Length <= intoV.Length ? outOfU.Contains(v) : intoV.Contains(u);
    }

    /// <summary><paramref name="vertices"/> by number of out-neighbors, fewest first, ties in no particular order.</summary>
    public static int[] SortByOutDegree(this IGraphView graph, ReadOnlySpan<int> vertices)
    {
        int[] sorted = [.. vertices];
        var outDegrees = new int[sorted.Length];
        for (var i = 0; i < sorted.Length; i++)
        {
            outDegrees[i] = graph.OutNeighborSpan(sorted[i]).Length;
        }

        Array.Sort(outDegrees, sorted);
        return sorted;
    }

    /// <summary>
    /// The component of <paramref name="start"/>, in no particular order: its connected
    /// component, or in a directed graph its weakly connected one (the arcs taken either way).
    /// Attraction never leaves it (MODEL.md §6). A frozen graph gives a view of the components it
    /// keeps (ascending), and copies nothing. The mutable graph searches it, and keeps what it
    /// finds in a hash set: the component may be much smaller than the graph.
    /// </summary>
    public static ReadOnlyMemory<int> Component(this IGraphView graph, int start)
    {
        if (graph.KeptComponents is { } kept)
        {
            var componentNumber = kept.ComponentNumber(start);
            return kept.ComponentVertices(componentNumber);
        }

        var found = new VertexHashSet();
        var component = graph.AddReachable(start, forward: true, backward: graph.Kind == GraphKind.Directed, found);
        return component.ToArray();
    }

    /// <summary>
    /// Every component of the graph, each with its vertices ascending, in the order of their
    /// smallest vertex. A frozen graph gives views of the components it keeps, and copies
    /// nothing. The mutable graph searches them, with one flag per vertex: the searches cover the
    /// whole graph.
    /// </summary>
    public static ReadOnlyMemory<int>[] Components(this IGraphView graph)
    {
        if (graph.KeptComponents is { } kept)
        {
            return [.. Enumerable.Range(0, kept.ComponentCount).Select(kept.ComponentVertices)];
        }

        var found = new VertexFlags(graph.VertexCount);
        var components = new List<ReadOnlyMemory<int>>();
        for (var v = 0; v < graph.VertexCount; v++)
        {
            if (found.Contains(v))
            {
                continue;
            }

            var component = graph.AddReachable(v, forward: true, backward: graph.Kind == GraphKind.Directed, found);
            component.Sort();
            components.Add(component.ToArray());
        }

        return [.. components];
    }

    /// <summary>
    /// Adds <paramref name="start"/> to <paramref name="found"/>, which does not hold it yet,
    /// with every vertex it reaches through vertices not in it: along the arcs when
    /// <paramref name="forward"/>, against them when <paramref name="backward"/>, or both
    /// ways (in an undirected graph the two are the same). Returns the vertices it added,
    /// <paramref name="start"/> first, in the order found.
    /// </summary>
    /// <remarks>
    /// A breadth-first search whose queue is the list it returns: the vertices are added to the
    /// list as they are found, and taken in the list's order.
    /// </remarks>
    public static List<int> AddReachable<TSet>(this IGraphView graph, int start, bool forward, bool backward, TSet found)
        where TSet : IVertexSet
    {
        found.Add(start);
        List<int> reached = [start];
        for (var i = 0; i < reached.Count; i++)
        {
            var u = reached[i];
            if (forward)
            {
                Visit(graph.OutNeighborSpan(u), found, reached);
            }

            if (backward)
            {
                Visit(graph.InNeighborSpan(u), found, reached);
            }
        }

        return reached;

        static void Visit(ReadOnlySpan<int> neighbors, TSet found, List<int> reached)
        {
            foreach (var v in neighbors)
            {
                if (found.Add(v))
                {
                    reached.Add(v);
                }
            }
        }
    }

    /// <summary>
    /// The vertices of <paramref name="component"/>, a weakly connected component of a directed
    /// graph, that every vertex of it reaches, ascending: its strongly connected part that no arc
    /// leaves (its sink part, MODEL.md §6, result 5), when it has just one; otherwise none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The component is searched backward, against the arcs, from each vertex not found yet. If
    /// some vertex <c>m</c> is reached by every vertex, the last search starts at one too: the
    /// search that finds <c>m</c> starts at a vertex that <c>m</c> reaches, which every vertex
    /// then reaches, so that search finds every vertex not found before. One more backward search
    /// tells whether every vertex reaches that start. If so, the vertices that every vertex
    /// reaches are those the start reaches: each of them reaches the start back, so they are its
    /// strongly connected part. Three searches, linear in the component's size (MODEL.md §9).
    /// </para>
    /// <para>
    /// Each search marks what it finds in a set of its own: <paramref name="found"/>,
    /// <paramref name="reachingLast"/> and <paramref name="reachedFromLast"/>, which must hold no
    /// vertex of the component yet. A search never leaves the component, so a caller that runs
    /// this on every component of a graph can pass the same three sets for all of them.
    /// </para>
    /// </remarks>
    public static int[] ReachedByAll<TSet>(
        this IGraphView graph, ReadOnlySpan<int> component, TSet found, TSet reachingLast, TSet reachedFromLast)
        where TSet : IVertexSet
    {
        var last = component[0];
        foreach (var v in component)
        {
            if (!found.Contains(v))
            {
                last = v;
                graph.AddReachable(v, forward: false, backward: true, found);
            }
        }

        var reaching = graph.AddReachable(last, forward: false, backward: true, reachingLast);
        if (reaching.Count < component.Length)
        {
            return [];   // two or more parts that no arc leaves
        }

        var part = graph.AddReachable(last, forward: true, backward: false, reachedFromLast);
        part.Sort();
        return [.. part];
    }

    /// <summary>Every edge of an undirected graph once, smaller id first.</summary>
    public static IEnumerable<Edge> EnumerateEdges(this IGraphView graph)
    {
        for (var u = 0; u < graph.VertexCount; u++)
        {
            // A span cannot live across a yield, so the neighbors are read again each time.
            for (var i = 0; i < graph.OutNeighborSpan(u).Length; i++)
            {
                var v = graph.OutNeighborSpan(u)[i];
                if (u < v)
                {
                    yield return new Edge(u, v);
                }
            }
        }
    }

    /// <summary>Every arc of a directed graph once, by tail.</summary>
    public static IEnumerable<Arc> EnumerateArcs(this IGraphView graph)
    {
        for (var u = 0; u < graph.VertexCount; u++)
        {
            for (var i = 0; i < graph.OutNeighborSpan(u).Length; i++)
            {
                yield return new Arc(u, graph.OutNeighborSpan(u)[i]);
            }
        }
    }
}
