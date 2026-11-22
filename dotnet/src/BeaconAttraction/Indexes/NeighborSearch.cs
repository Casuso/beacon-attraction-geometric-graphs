using System.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>
/// The steepest step (MODEL.md §4, §5) from any vertex toward one beacon: what the algorithms
/// ask an index for. A <see cref="GeometricSearch{T}"/> computes each step from the
/// coordinates in the arithmetic <typeparamref name="T"/>; a <see cref="PrecomputedSearch{T}"/>
/// looks it up.
/// </summary>
/// <remarks>
/// Not thread-safe: a search may keep state between steps. Use one per thread (for example
/// through <c>Parallel.For</c>'s per-thread initializer).
/// </remarks>
internal abstract class NeighborSearch<T>(int beacon)
    where T : IBinaryInteger<T>
{
    /// <summary>The beacon this search steps toward.</summary>
    public int Beacon { get; } = beacon;

    /// <summary>The steepest step from vertex <paramref name="u"/> toward <see cref="Beacon"/>.</summary>
    public abstract Step Steepest(int u);
}
