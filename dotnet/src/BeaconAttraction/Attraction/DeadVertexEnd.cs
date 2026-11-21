namespace BeaconAttraction;

/// <summary>The object stops at a vertex (MODEL.md §4, R2 and R3).</summary>
/// <param name="Vertex">The vertex where it stops.</param>
/// <param name="Reason">Why it stops.</param>
public sealed record DeadVertexEnd(int Vertex, StuckReason Reason) : AttractionEnd;
