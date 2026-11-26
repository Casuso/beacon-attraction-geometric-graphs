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
    /// Attraction never leaves it (MODEL.md §6).
    /// </summary>
    public static int[] Component(this IGraphView graph, int start)
    {
        var component = new HashSet<int>();
        graph.AddReachable(start, forward: true, backward: graph.Kind == GraphKind.Directed, component);
        return [.. component];
    }

    /// <summary>
    /// Every component of the graph, as <see cref="Component"/> gives them, each with its
    /// vertices ascending, in the order of their smallest vertex.
    /// </summary>
    public static IEnumerable<int[]> Components(this IGraphView graph)
    {
        var found = new bool[graph.VertexCount];
        for (var v = 0; v < graph.VertexCount; v++)
        {
            if (found[v])
            {
                continue;
            }

            var component = graph.Component(v);
            Array.Sort(component);
            foreach (var u in component)
            {
                found[u] = true;
            }

            yield return component;
        }
    }

    /// <summary>
    /// Adds <paramref name="start"/> to <paramref name="found"/>, which does not hold it yet,
    /// with every vertex it reaches through vertices not in it: along the arcs when
    /// <paramref name="forward"/>, against them when <paramref name="backward"/>, or both
    /// ways (in an undirected graph the two are the same).
    /// </summary>
    public static void AddReachable(this IGraphView graph, int start, bool forward, bool backward, HashSet<int> found)
    {
        found.Add(start);
        var stack = new Stack<int>([start]);
        while (stack.TryPop(out var u))
        {
            if (forward)
            {
                Visit(graph.OutNeighborSpan(u), found, stack);
            }

            if (backward)
            {
                Visit(graph.InNeighborSpan(u), found, stack);
            }
        }

        static void Visit(ReadOnlySpan<int> neighbors, HashSet<int> found, Stack<int> stack)
        {
            foreach (var v in neighbors)
            {
                if (found.Add(v))
                {
                    stack.Push(v);
                }
            }
        }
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
