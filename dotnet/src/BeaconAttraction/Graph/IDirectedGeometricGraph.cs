namespace BeaconAttraction;

/// <summary>
/// Read access to a directed geometric graph, shared by the mutable
/// <see cref="DirectedGeometricGraph"/> and its frozen copy: the queries of
/// <see cref="IAttractionGraph"/>, and the arcs.
/// </summary>
public interface IDirectedGeometricGraph : IAttractionGraph
{
    /// <summary>The number of arcs. A two-way link counts twice, one arc each way.</summary>
    int ArcCount { get; }

    /// <summary>Every arc once, in order of the vertex it leaves.</summary>
    IEnumerable<Arc> Arcs { get; }

    /// <summary>The vertices the arcs of a vertex lead to, in no particular order: where an object there can move.</summary>
    IReadOnlyList<int> OutNeighbors(int vertex);

    /// <summary>The vertices with an arc into a vertex, in no particular order.</summary>
    IReadOnlyList<int> InNeighbors(int vertex);

    /// <summary>Whether the arc <c>u→v</c> exists. The arc <c>v→u</c> is another one.</summary>
    bool HasArc(int u, int v);
}
