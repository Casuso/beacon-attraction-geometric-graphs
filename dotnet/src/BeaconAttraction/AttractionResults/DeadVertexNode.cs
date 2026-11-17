namespace BeaconAttraction;

/// <summary>An end: the object stops at this vertex.</summary>
public sealed class DeadVertexNode : VertexNode
{
    internal DeadVertexNode(int vertex, StuckReason reason)
        : base(vertex) => Reason = reason;

    /// <summary>Why it stops.</summary>
    public StuckReason Reason { get; }

    /// <inheritdoc/>
    public override string ToString() => $"DeadVertexNode({Vertex}, {Reason})";
}
