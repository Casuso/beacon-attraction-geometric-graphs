namespace BeaconAttraction;

/// <summary>
/// An immutable copy of a <see cref="GeometricGraph"/>, made by
/// <see cref="GeometricGraph.ToFrozen"/>, with the same vertex ids. It is exactly as valid as
/// its source and is not checked again. Any number of threads can query it at once.
/// </summary>
/// <remarks>
/// Storage: coordinates in one flat array of scaled integers (<c>value · 10^k</c>). Neighbors
/// in compressed sparse row form: every vertex's neighbors back to back in one array, and
/// the offset where each vertex's run starts in another. In 2D each run is in angular order,
/// for the circular index. From 3D on, the run of each vertex with many neighbors is arranged
/// as its cone k-d tree (MODEL.md §7); the other runs keep the source's order.
/// </remarks>
public sealed class FrozenGeometricGraph : IGeometricGraph
{
    private readonly FrozenGraph _graph;

    /// <summary>A graph over <paramref name="graph"/>, which must be undirected.</summary>
    internal FrozenGeometricGraph(FrozenGraph graph) => _graph = graph;

    /// <inheritdoc/>
    public int Dimension => _graph.Dimension;

    /// <inheritdoc/>
    public int Decimals => _graph.Decimals;

    /// <inheritdoc/>
    public int VertexCount => _graph.VertexCount;

    /// <inheritdoc/>
    public int EdgeCount => _graph.ArcCount / 2;   // an edge is two arcs, one each way

    /// <inheritdoc/>
    public IEnumerable<Edge> Edges => _graph.EnumerateEdges();

    /// <summary>The engine that stores the copy and runs its queries.</summary>
    internal FrozenGraph Engine => _graph;

    /// <inheritdoc/>
    public IReadOnlyList<decimal> Coordinates(int vertex) => _graph.DecimalCoordinates(vertex);

    /// <inheritdoc/>
    public IReadOnlyList<int> Neighbors(int vertex) => _graph.OutNeighbors(vertex);

    /// <inheritdoc/>
    public bool HasEdge(int u, int v) => _graph.HasArc(u, v);

    /// <inheritdoc/>
    public AttractionPath AttractionPath(int beacon, int vertex) => _graph.AttractionPath(beacon, vertex);

    /// <inheritdoc/>
    public AttractionTree AttractionTree(int beacon, int vertex, ParallelOptions? parallel = null) =>
        _graph.AttractionTree(beacon, vertex, parallel);

    /// <inheritdoc/>
    public AttractionTree AttractionBeaconTree(int beacon, ParallelOptions? parallel = null) =>
        _graph.AttractionBeaconTree(beacon, parallel);

    /// <inheritdoc/>
    public AttractionForest AttractionForest(int beacon, ParallelOptions? parallel = null) =>
        _graph.AttractionForest(beacon, parallel);

    /// <inheritdoc/>
    public ComponentTable Components() => _graph.Components();

    /// <inheritdoc/>
    public IReadOnlyList<int> Kernel(ParallelOptions? parallel = null) => _graph.Kernel(parallel);

    /// <inheritdoc/>
    public bool IsInKernel(int beacon, ParallelOptions? parallel = null) => _graph.IsInKernel(beacon, parallel);

    /// <inheritdoc/>
    public IReadOnlyList<int> ComponentKernel(int vertex, ParallelOptions? parallel = null) =>
        _graph.ComponentKernel(vertex, parallel);

    /// <inheritdoc/>
    public bool IsInComponentKernel(int beacon, ParallelOptions? parallel = null) =>
        _graph.IsInComponentKernel(beacon, parallel);

    /// <inheritdoc/>
    public Cover MinimumCover(TimeSpan? timeLimit = null, ParallelOptions? parallel = null) =>
        _graph.MinimumCover(timeLimit, parallel);

    /// <inheritdoc/>
    public Cover GreedyCover(TimeSpan? timeLimit = null, ParallelOptions? parallel = null) =>
        _graph.GreedyCover(timeLimit, parallel);
}
