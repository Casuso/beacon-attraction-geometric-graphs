namespace BeaconAttraction;

/// <summary>An end: the object stops at this vertex.</summary>
/// <param name="Vertex">The vertex where it stops.</param>
/// <param name="Reason">Why it stops.</param>
public sealed record DeadVertexNode(int Vertex, StuckReason Reason) : VertexNode(Vertex);
