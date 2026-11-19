using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>
/// 2D: each vertex's neighbors in angular order around it (MODEL.md §7), so a step
/// binary-searches them. The order is the graph's own neighbor array, sorted once by
/// <see cref="SortNeighbors"/>; the index holds nothing else.
/// </summary>
internal sealed class CircularIndex : NeighborIndex
{
    /// <param name="graph">A 2D graph whose neighbors were sorted by <see cref="SortNeighbors"/>.</param>
    public CircularIndex(IGraphView graph)
        : base(graph)
    {
        if (graph.Dimension != 2)
        {
            throw new ArgumentException("The circular index is for 2D graphs.", nameof(graph));
        }
    }

    public override NeighborSearch<T> CreateSearch<T>(int beacon) => new CircularSearch<T>(Graph, beacon);

    /// <summary>
    /// Sorts the neighbors of <paramref name="u"/>, in place, in angular order around it. It
    /// computes in the arithmetic of the graph's queries, which the angular order's bound
    /// always allows (MODEL.md §8.2).
    /// </summary>
    public static void SortNeighbors(IGraphView graph, int u, Span<int> neighbors)
    {
        if (graph.QueryArithmetic == ArithmeticPath.BigInteger)
        {
            SortNeighbors<BigInteger>(graph, u, neighbors);
            return;
        }

        SortNeighbors<Int128>(graph, u, neighbors);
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
