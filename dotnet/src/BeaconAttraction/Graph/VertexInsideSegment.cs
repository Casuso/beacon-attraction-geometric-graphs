namespace BeaconAttraction;

/// <summary>A vertex would lie inside a segment it is not an endpoint of: that of an edge, or of an arc.</summary>
/// <param name="Vertex">The vertex.</param>
/// <param name="Segment">The segment.</param>
public sealed record VertexInsideSegment(int Vertex, Segment Segment) : Violation;
