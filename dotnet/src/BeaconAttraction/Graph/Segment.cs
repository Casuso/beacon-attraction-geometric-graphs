namespace BeaconAttraction;

/// <summary>
/// The straight segment between two vertices, where an edge lies, or one arc or two opposite
/// arcs. A segment has no direction, so it keeps the smaller id first: <c>new Segment(2, 1)</c>
/// is <c>Segment(1, 2)</c>. Validation (MODEL.md §2, M2) and dead points (MODEL.md §5) are
/// about segments, so violations and dead points name one.
/// </summary>
/// <param name="U">One endpoint.</param>
/// <param name="V">The other endpoint.</param>
public readonly record struct Segment(int U, int V)
{
    /// <summary>The smaller id of the two endpoints.</summary>
    public int U { get; } = int.Min(U, V);

    /// <summary>The larger id of the two endpoints.</summary>
    public int V { get; } = int.Max(U, V);
}
