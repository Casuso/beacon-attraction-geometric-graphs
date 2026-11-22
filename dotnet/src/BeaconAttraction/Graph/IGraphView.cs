using System.Runtime.CompilerServices;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;

namespace BeaconAttraction;

/// <summary>What the attraction algorithms read from a graph (mutable or frozen).</summary>
internal interface IGraphView
{
    int Dimension { get; }

    int VertexCount { get; }

    Precision Precision { get; }

    /// <summary>The arithmetic for a query: from the coordinate differences (MODEL.md §8.2).</summary>
    ArithmeticPath QueryArithmetic { get; }

    /// <summary>The coordinates of a vertex as stored, <c>value · 10^k</c> (no copy).</summary>
    ReadOnlySpan<Int128> ScaledCoordinates(int vertex);

    /// <summary>The neighbors of a vertex (no copy).</summary>
    ReadOnlySpan<int> NeighborSpan(int vertex);

    /// <summary>How the steepest neighbor is found (MODEL.md §7).</summary>
    NeighborIndex NeighborIndex { get; }

    /// <summary>
    /// Every vertex, fewest edges first (ties in no particular order): the witness order of the
    /// kernel tests. A frozen graph keeps it; the mutable graph sorts on each call.
    /// </summary>
    ReadOnlyMemory<int> VerticesByDegree();
}

/// <summary>
/// What both graphs compute the same way from an <see cref="IGraphView"/>. The names differ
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

    /// <summary>Whether <c>u–v</c> is an edge, by searching the shorter neighbor list.</summary>
    public static bool ContainsEdge(this IGraphView graph, int u, int v)
    {
        graph.CheckVertex(u);
        graph.CheckVertex(v);
        var (shorter, other) = graph.NeighborSpan(u).Length <= graph.NeighborSpan(v).Length ? (u, v) : (v, u);
        return graph.NeighborSpan(shorter).Contains(other);
    }

    /// <summary><paramref name="vertices"/> by number of edges, fewest first, ties in no particular order.</summary>
    public static int[] SortByDegree(this IGraphView graph, ReadOnlySpan<int> vertices)
    {
        int[] sorted = [.. vertices];
        var degrees = new int[sorted.Length];
        for (var i = 0; i < sorted.Length; i++)
        {
            degrees[i] = graph.NeighborSpan(sorted[i]).Length;
        }

        Array.Sort(degrees, sorted);
        return sorted;
    }

    /// <summary>Every edge once, smaller id first.</summary>
    public static IEnumerable<Edge> EnumerateEdges(this IGraphView graph)
    {
        for (var u = 0; u < graph.VertexCount; u++)
        {
            // A span cannot live across a yield, so the neighbors are read again each time.
            for (var i = 0; i < graph.NeighborSpan(u).Length; i++)
            {
                var v = graph.NeighborSpan(u)[i];
                if (u < v)
                {
                    yield return new Edge(u, v);
                }
            }
        }
    }
}
