namespace BeaconAttraction;

/// <summary>An end: the object reaches the beacon. It is the root of the beacon's tree.</summary>
public sealed class BeaconNode : VertexNode
{
    internal BeaconNode(int vertex)
        : base(vertex)
    {
    }

    /// <inheritdoc/>
    public override string ToString() => $"BeaconNode({Vertex})";
}
