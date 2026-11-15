namespace BeaconAttraction;

/// <summary>
/// Read access to a geometric graph, shared by the mutable <see cref="GeometricGraph"/> and
/// its frozen copy. Vertices are identified by their ids <c>0, 1, 2, …</c>.
/// </summary>
public interface IGeometricGraph
{
    /// <summary>The dimension of every vertex position.</summary>
    int Dimension { get; }

    /// <summary>The fixed number of decimals <c>k</c> of every coordinate.</summary>
    int Decimals { get; }

    /// <summary>The number of vertices.</summary>
    int VertexCount { get; }

    /// <summary>The number of edges.</summary>
    int EdgeCount { get; }

    /// <summary>Every edge once, smaller vertex id first.</summary>
    IEnumerable<Edge> Edges { get; }

    /// <summary>The coordinates of a vertex, in original units.</summary>
    IReadOnlyList<decimal> Coordinates(int vertex);

    /// <summary>The neighbors of a vertex, in no particular order.</summary>
    IReadOnlyList<int> Neighbors(int vertex);

    /// <summary>Whether the edge <c>u–v</c> exists (in either order).</summary>
    bool HasEdge(int u, int v);
}
