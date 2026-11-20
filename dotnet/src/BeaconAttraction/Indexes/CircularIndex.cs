using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>
/// 2D: each vertex's neighbors in angular order around it (MODEL.md §7), so a step
/// binary-searches them. The order is the graph's own neighbor array, sorted once by
/// <see cref="Build"/>; the index holds nothing else.
/// </summary>
internal sealed class CircularIndex : NeighborIndex
{
    private CircularIndex(IGraphView graph)
        : base(graph)
    {
    }

    public override NeighborSearch<T> CreateSearch<T>(int beacon) => new CircularSearch<T>(Graph, beacon);

    /// <summary>
    /// Sorts every vertex's neighbors, in place, in angular order around it, and returns the
    /// index over them. It computes in the arithmetic of the graph's queries, which the
    /// angular order's bound always allows (MODEL.md §8.2).
    /// </summary>
    /// <param name="graph">A 2D graph whose neighbor array is <paramref name="neighbors"/>.</param>
    /// <param name="neighbors">The neighbors of <c>v</c> are <c>neighbors[start[v] .. start[v + 1]]</c>.</param>
    /// <param name="start">Where each vertex's neighbors start, then their total.</param>
    public static CircularIndex Build(IGraphView graph, Span<int> neighbors, ReadOnlySpan<int> start)
    {
        if (graph.Dimension != 2)
        {
            throw new ArgumentException("The circular index is for 2D graphs.", nameof(graph));
        }

        // Each vertex writes only its own run, so this loop can run in parallel.
        for (var v = 0; v < start.Length - 1; v++)
        {
            var run = neighbors[start[v]..start[v + 1]];
            if (graph.QueryArithmetic == ArithmeticPath.BigInteger)
            {
                SortNeighbors<BigInteger>(graph, v, run);
            }
            else
            {
                SortNeighbors<Int128>(graph, v, run);
            }
        }

        return new CircularIndex(graph);
    }

    private static void SortNeighbors<T>(IGraphView graph, int u, Span<int> neighbors)
        where T : IBinaryInteger<T>
    {
        var direction = new T[2];
        var directions = new (T X, T Y)[neighbors.Length];
        for (var i = 0; i < neighbors.Length; i++)
        {
            VectorMath.Direction(graph.ScaledCoordinates(u), graph.ScaledCoordinates(neighbors[i]), direction);
            directions[i] = (direction[0], direction[1]);
        }

        directions.AsSpan().Sort(neighbors, (uv, uw) => Predicates.AngularOrder(uv.X, uv.Y, uw.X, uw.Y));
    }
}
