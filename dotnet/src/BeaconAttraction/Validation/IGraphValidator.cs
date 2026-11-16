namespace BeaconAttraction.Validation;

/// <summary>
/// The geometric checks of MODEL.md §2 M2: coincident positions and vertices inside edges.
/// Behind an interface so that a spatial index can replace the linear scan later.
/// Every decision is made by exact integer tests.
/// </summary>
internal interface IGraphValidator
{
    /// <summary>Violations of adding a vertex at <paramref name="position"/>, with id <paramref name="newVertex"/>.</summary>
    void CheckAddVertex(GeometricGraph graph, ReadOnlySpan<Int128> position, int newVertex, List<Violation> violations);

    /// <summary>Violations of adding the edge <c>u–v</c> (self-loops and existing edges are handled by the graph).</summary>
    void CheckAddEdge(GeometricGraph graph, int u, int v, List<Violation> violations);

    /// <summary>Violations of moving <paramref name="vertex"/> to <paramref name="position"/>.</summary>
    void CheckMoveVertex(GeometricGraph graph, int vertex, ReadOnlySpan<Int128> position, List<Violation> violations);
}
