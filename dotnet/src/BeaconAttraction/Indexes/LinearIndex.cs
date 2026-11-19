namespace BeaconAttraction.Indexes;

/// <summary>No data: every step considers every neighbor. Any dimension, any neighbor order.</summary>
internal sealed class LinearIndex(IGraphView graph) : NeighborIndex(graph)
{
    public override NeighborSearch<T> CreateSearch<T>(int beacon) => new LinearSearch<T>(Graph, beacon);
}
