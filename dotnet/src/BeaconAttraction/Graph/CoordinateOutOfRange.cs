namespace BeaconAttraction;

/// <summary>A coordinate is too large: its scaled value would exceed <c>2^126 − 1</c> (MODEL.md §8.2).</summary>
/// <param name="Vertex">The vertex.</param>
public sealed record CoordinateOutOfRange(int Vertex) : Violation;
