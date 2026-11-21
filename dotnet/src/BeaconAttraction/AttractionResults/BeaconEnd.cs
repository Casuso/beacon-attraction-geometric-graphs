namespace BeaconAttraction;

/// <summary>The object reaches the beacon: the vertex is attracted.</summary>
/// <param name="Vertex">The beacon.</param>
public sealed record BeaconEnd(int Vertex) : AttractionEnd;
