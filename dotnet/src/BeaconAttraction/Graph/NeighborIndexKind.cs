namespace BeaconAttraction;

/// <summary>How a frozen graph finds its steepest steps (docs/CSHARP-API.md, "Precomputed steps").</summary>
public enum NeighborIndexKind
{
    /// <summary>
    /// Each step is computed when a query needs it, with the index chosen by dimension: the
    /// circular order in 2D, the cone k-d tree from 3D on, a scan in 1D.
    /// </summary>
    Automatic,

    /// <summary>
    /// Every step of every vertex toward every beacon is computed when the copy is built, and
    /// kept: <c>4·V²</c> bytes. Each step is then a lookup. The results are the same.
    /// </summary>
    Precomputed,
}
