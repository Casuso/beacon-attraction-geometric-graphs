namespace BeaconAttraction;

/// <summary>An end: the object reaches the beacon. It is the root of the beacon's tree.</summary>
/// <param name="Vertex">The beacon's vertex id.</param>
public sealed record BeaconNode(int Vertex) : VertexNode(Vertex);
