namespace BeaconAttraction;

/// <summary>Two vertices would share a position.</summary>
/// <param name="First">The smaller vertex id.</param>
/// <param name="Second">The larger vertex id.</param>
public sealed record CoincidentVertices(int First, int Second) : Violation;
