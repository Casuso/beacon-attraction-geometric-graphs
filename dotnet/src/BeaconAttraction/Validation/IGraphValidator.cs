namespace BeaconAttraction.Validation;

/// <summary>
/// The geometric checks of MODEL.md §2 M2: coincident positions and vertices inside segments.
/// One per graph, created with it; it checks each operation against that graph's current
/// state. It keeps structures of its own over the vertices' positions and the segments, so
/// the graph tells it when a vertex is added or moves, and when a segment is added or removed.
/// Behind an interface so that the way candidates are found can change. Every decision is
/// made by exact integer tests.
/// </summary>
/// <remarks>
/// A segment is where an edge lies, or one arc or two opposite arcs: it is checked and added
/// with its first link, and removed with its last.
/// </remarks>
internal interface IGraphValidator
{
    /// <summary>Violations of adding a vertex at <paramref name="position"/>, with id <paramref name="newVertex"/>.</summary>
    IReadOnlyList<Violation> CheckAddVertex(ReadOnlySpan<Int128> position, int newVertex);

    /// <summary>Violations of adding the segment <c>u–v</c> (self-loops and existing links are handled by the graph).</summary>
    IReadOnlyList<Violation> CheckAddSegment(int u, int v);

    /// <summary>Violations of moving <paramref name="vertex"/> to <paramref name="position"/>.</summary>
    IReadOnlyList<Violation> CheckMoveVertex(int vertex, ReadOnlySpan<Int128> position);

    /// <summary>The graph has stored a new vertex, at its position.</summary>
    void VertexAdded(int vertex);

    /// <summary>A vertex is about to move: the graph still holds its old position.</summary>
    void VertexMoving(int vertex);

    /// <summary>A vertex has moved: the graph holds its new position.</summary>
    void VertexMoved(int vertex);

    /// <summary>The graph has stored the first link on a new segment.</summary>
    void SegmentAdded(Segment segment);

    /// <summary>The graph has removed the last link on a segment.</summary>
    void SegmentRemoved(Segment segment);
}
