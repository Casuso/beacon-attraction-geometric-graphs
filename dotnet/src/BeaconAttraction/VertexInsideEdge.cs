namespace BeaconAttraction;

/// <summary>A vertex would lie inside an edge it is not an endpoint of.</summary>
/// <param name="Vertex">The vertex.</param>
/// <param name="Edge">The edge.</param>
public sealed record VertexInsideEdge(int Vertex, Edge Edge) : Violation;
