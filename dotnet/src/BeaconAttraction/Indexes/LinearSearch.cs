using System.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>The steepest neighbor by considering every neighbor: <c>O(deg u)</c> per step.</summary>
internal sealed class LinearSearch<T>(IGraphView graph, int beacon) : GeometricSearch<T>(graph, beacon)
    where T : IBinaryInteger<T>
{
    /// <inheritdoc/>
    protected override void FindSteepest(int u)
    {
        foreach (var v in Graph.OutNeighborSpan(u))
        {
            Consider(v);
        }
    }
}
