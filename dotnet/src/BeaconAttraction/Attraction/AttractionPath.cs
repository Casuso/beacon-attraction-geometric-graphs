namespace BeaconAttraction;

/// <summary>
/// Where an object starting at a vertex ends up, in travel order (MODEL.md §6): the vertices
/// it visits, then where it stops.
/// </summary>
public sealed class AttractionPath : AttractionResult
{
    internal AttractionPath(int beacon, int[] vertices, AttractionEnd end)
        : base(beacon)
    {
        Vertices = Array.AsReadOnly(vertices);
        End = end;
    }

    /// <summary>
    /// The vertices the object visits, in travel order: the starting vertex first, the last
    /// vertex it reaches last. <c>Vertices[i + 1]</c> is where <c>Vertices[i]</c> moves.
    /// </summary>
    public IReadOnlyList<int> Vertices { get; }

    /// <summary>
    /// Where the object stops, after the last vertex: a <see cref="BeaconEnd"/> or
    /// <see cref="DeadVertexEnd"/> at that vertex, or a <see cref="DeadPointEnd"/> on a segment
    /// from it.
    /// </summary>
    public AttractionEnd End { get; }
}
