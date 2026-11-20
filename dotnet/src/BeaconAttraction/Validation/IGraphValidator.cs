namespace BeaconAttraction.Validation;

/// <summary>
/// The geometric checks of MODEL.md §2 M2: coincident positions and vertices inside edges.
/// One per graph, created with it; it checks each operation against that graph's current
/// state. Behind an interface so that a spatial index can replace the linear scan later.
/// Every decision is made by exact integer tests.
/// </summary>
internal interface IGraphValidator
{
    /// <summary>Violations of adding a vertex at <paramref name="position"/>, with id <paramref name="newVertex"/>.</summary>
    IReadOnlyList<Violation> CheckAddVertex(ReadOnlySpan<Int128> position, int newVertex);

    /// <summary>Violations of adding the edge <c>u–v</c> (self-loops and existing edges are handled by the graph).</summary>
    IReadOnlyList<Violation> CheckAddEdge(int u, int v);

    /// <summary>Violations of moving <paramref name="vertex"/> to <paramref name="position"/>.</summary>
    IReadOnlyList<Violation> CheckMoveVertex(int vertex, ReadOnlySpan<Int128> position);
}
