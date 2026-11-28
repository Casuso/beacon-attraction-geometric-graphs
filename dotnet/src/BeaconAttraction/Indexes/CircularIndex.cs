using System.Numerics;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction.Indexes;

/// <summary>
/// 2D: each vertex's neighbors in angular order around it (MODEL.md §7), so a step
/// binary-searches them. The order is the graph's own neighbor array, sorted once by
/// <see cref="Build"/>. A vertex with at most <see cref="ScanOutDegree"/> out-neighbors is scanned
/// instead: below that, the scan is faster (docs/CSHARP-API.md, "Neighbor indexes").
/// </summary>
internal sealed class CircularIndex : NeighborIndex
{
    /// <summary>The measured out-degree up to which scanning beats the binary search.</summary>
    public const int DefaultScanOutDegree = 4;

    private CircularIndex(IGraphView graph, int scanOutDegree)
        : base(graph)
    {
        ScanOutDegree = scanOutDegree;
    }

    /// <summary>A vertex with at most this many out-neighbors is scanned instead of searched.</summary>
    public int ScanOutDegree { get; }

    public override NeighborSearch<T> CreateSearch<T>(int beacon) => new CircularSearch<T>(Graph, this, beacon);

    /// <summary>
    /// Sorts every vertex's neighbors, in place, in angular order around it, and returns the
    /// index over them. It computes in the arithmetic of the graph's queries, which the
    /// angular order's bound always allows (MODEL.md §8.2). Every run is sorted, scanned or
    /// not, so the frozen copy's neighbors are always in angular order.
    /// </summary>
    /// <param name="graph">A 2D graph whose neighbor array is <paramref name="neighbors"/>.</param>
    /// <param name="neighbors">The neighbors of <c>v</c> are <c>neighbors[start[v] .. start[v + 1]]</c>.</param>
    /// <param name="start">Where each vertex's neighbors start, then their total.</param>
    /// <param name="scanOutDegree">Defaults to <see cref="DefaultScanOutDegree"/>; tests use 0 to search every vertex.</param>
    /// <param name="parallel">If given, the vertices are sorted in parallel (<see cref="ParallelLoop"/>).</param>
    public static CircularIndex Build(
        IGraphView graph, int[] neighbors, int[] start, int? scanOutDegree = null, ParallelOptions? parallel = null)
    {
        if (graph.Dimension != 2)
        {
            throw new ArgumentException("The circular index is for 2D graphs.", nameof(graph));
        }

        var scan = scanOutDegree ?? DefaultScanOutDegree;
        ArgumentOutOfRangeException.ThrowIfNegative(scan, nameof(scanOutDegree));

        // Each vertex writes only its own run, so the vertices can run in parallel.
        var bigInteger = graph.QueryArithmetic == ArithmeticPath.BigInteger;
        ParallelLoop.For(start.Length - 1, parallel, v =>
        {
            var run = neighbors.AsSpan(start[v]..start[v + 1]);
            if (bigInteger)
            {
                SortNeighbors<BigInteger>(graph, v, run);
            }
            else
            {
                SortNeighbors<Int128>(graph, v, run);
            }
        });

        return new CircularIndex(graph, scan);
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
