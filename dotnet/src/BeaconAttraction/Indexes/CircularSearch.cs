using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>
/// The steepest neighbor by binary search in angular order (MODEL.md §7): <c>O(log deg u)</c>
/// per step. Only the two neighbors around <c>ub</c> can be the steepest, so only they are
/// considered. A vertex with few out-neighbors is scanned instead (<see cref="CircularIndex.ScanOutDegree"/>).
/// </summary>
internal sealed class CircularSearch<T>(IGraphView graph, CircularIndex index, int beacon) : GeometricSearch<T>(graph, beacon)
    where T : IBinaryInteger<T>
{
    private readonly T[] _uv = new T[2];   // v − u, for the neighbor being probed

    /// <inheritdoc/>
    protected override void FindSteepest(int u)
    {
        var neighbors = Graph.OutNeighborSpan(u);
        if (neighbors.Length <= index.ScanOutDegree)
        {
            foreach (var v in neighbors)
            {
                Consider(v);   // few neighbors: the linear scan is faster
            }

            return;
        }

        if (neighbors.Length == 0)
        {
            return;
        }

        // The first neighbor not before ub, and the one before it. Past the last neighbor the
        // order wraps around to the first, so ub always has two neighbors around it (the same
        // one twice when u has a single neighbor).
        var after = FirstNotBefore(u, neighbors) % neighbors.Length;
        var before = (after + neighbors.Length - 1) % neighbors.Length;
        Consider(neighbors[after]);
        Consider(neighbors[before]);
    }

    /// <summary>
    /// The position of the first neighbor that does not come before <c>ub</c> in angular order,
    /// or the number of neighbors if they all do.
    /// </summary>
    private int FirstNotBefore(int u, ReadOnlySpan<int> neighbors)
    {
        var low = 0;
        var high = neighbors.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            Direction(u, neighbors[middle], _uv);
            if (Predicates.AngularOrder(_uv[0], _uv[1], UB[0], UB[1]) < 0)
            {
                low = middle + 1;   // it comes before ub: the answer is after it
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
