namespace BeaconAttraction;

/// <summary>
/// Read access to an undirected geometric graph, shared by the mutable
/// <see cref="GeometricGraph"/> and its frozen copy: the queries of
/// <see cref="IAttractionGraph"/>, and the edges.
/// </summary>
public interface IGeometricGraph : IAttractionGraph
{
    /// <summary>The number of edges.</summary>
    int EdgeCount { get; }

    /// <summary>Every edge once, smaller vertex id first.</summary>
    IEnumerable<Edge> Edges { get; }

    /// <summary>The neighbors of a vertex, in no particular order.</summary>
    IReadOnlyList<int> Neighbors(int vertex);

    /// <summary>Whether the edge <c>u–v</c> exists (in either order).</summary>
    bool HasEdge(int u, int v);
}
