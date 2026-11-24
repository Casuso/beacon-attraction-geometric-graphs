using System.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction.Indexes;

/// <summary>
/// How a graph finds the steepest neighbor (MODEL.md §7). One per graph: built once,
/// immutable, shared by every query and thread. It holds the index's data, if any; each
/// query creates its own searches from it. A vertex's neighbors here are its out-neighbors,
/// where a step from it can go (all its neighbors in an undirected graph), and its degree
/// is their number.
/// </summary>
/// <remarks>
/// An index comes in two classes: this one, with what all threads share, and a
/// <see cref="NeighborSearch{T}"/>, with what one thread changes while it searches.
/// </remarks>
internal abstract class NeighborIndex(IGraphView graph)
{
    /// <summary>The graph this index was built for.</summary>
    protected IGraphView Graph { get; } = graph;

    /// <summary>The sizes from which the algorithms run in parallel with this index's steps.</summary>
    public virtual ParallelThresholds Thresholds => ParallelThresholds.Computed;

    /// <summary>
    /// A search toward <paramref name="beacon"/> that computes with <typeparamref name="T"/>,
    /// for one thread.
    /// </summary>
    public abstract NeighborSearch<T> CreateSearch<T>(int beacon)
        where T : IBinaryInteger<T>;
}
