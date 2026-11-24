namespace BeaconAttraction;

/// <summary>A coordinate has more decimals than the graph's precision.</summary>
/// <param name="Vertex">The vertex.</param>
public sealed record PrecisionExceeded(int Vertex) : Violation;
