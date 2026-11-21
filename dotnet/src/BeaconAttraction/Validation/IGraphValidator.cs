namespace BeaconAttraction.Validation;

/// <summary>
/// The geometric checks of MODEL.md §2 M2: coincident positions and vertices inside edges.
/// One per graph, created with it; it checks each operation against that graph's current
/// state. It keeps structures of its own over the vertices' positions and the edges, so the
/// graph tells it when a vertex is added or moves, and when an edge is added or removed.
/// Behind an interface so that the way candidates are found can change. Every decision is
/// made by exact integer tests.
/// </summary>
internal interface IGraphValidator
{
    /// <summary>Violations of adding a vertex at <paramref name="position"/>, with id <paramref name="newVertex"/>.</summary>
    IReadOnlyList<Violation> CheckAddVertex(ReadOnlySpan<Int128> position, int newVertex);

    /// <summary>Violations of adding the edge <c>u–v</c> (self-loops and existing edges are handled by the graph).</summary>
    IReadOnlyList<Violation> CheckAddEdge(int u, int v);

    /// <summary>Violations of moving <paramref name="vertex"/> to <paramref name="position"/>.</summary>
    IReadOnlyList<Violation> CheckMoveVertex(int vertex, ReadOnlySpan<Int128> position);

    /// <summary>The graph has stored a new vertex, at its position.</summary>
    void VertexAdded(int vertex);

    /// <summary>A vertex is about to move: the graph still holds its old position.</summary>
    void VertexMoving(int vertex);

    /// <summary>A vertex has moved: the graph holds its new position.</summary>
    void VertexMoved(int vertex);

    /// <summary>The graph has stored a new edge, smaller vertex id first.</summary>
    void EdgeAdded(Edge edge);

    /// <summary>The graph has removed an edge, smaller vertex id first.</summary>
    void EdgeRemoved(Edge edge);
}
