namespace BeaconAttraction;

/// <summary>An edge or an arc would join a vertex to itself.</summary>
/// <param name="Vertex">The vertex.</param>
public sealed record SelfLoop(int Vertex) : Violation;
