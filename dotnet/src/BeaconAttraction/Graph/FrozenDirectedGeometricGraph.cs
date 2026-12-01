namespace BeaconAttraction;

/// <summary>
/// An immutable copy of a <see cref="DirectedGeometricGraph"/>, made by
/// <see cref="DirectedGeometricGraph.ToFrozen"/>, with the same vertex ids. It is exactly as
/// valid as its source and is not checked again. Any number of threads can query it at once.
/// </summary>
/// <remarks>
/// Storage: as for <see cref="FrozenGeometricGraph"/>, with the out-neighbors in the place of
/// the neighbors (in angular order in 2D, as a cone k-d tree from 3D on), and the
/// in-neighbors in two more arrays.
/// </remarks>
public sealed class FrozenDirectedGeometricGraph : IDirectedGeometricGraph
{
    private readonly FrozenGraph _graph;

    /// <summary>A graph over <paramref name="graph"/>, which must be directed.</summary>
    internal FrozenDirectedGeometricGraph(FrozenGraph graph) => _graph = graph;

    /// <inheritdoc/>
    public int Dimension => _graph.Dimension;

    /// <inheritdoc/>
    public int Decimals => _graph.Decimals;

    /// <inheritdoc/>
    public int VertexCount => _graph.VertexCount;

    /// <inheritdoc/>
    public int ArcCount => _graph.ArcCount;

    /// <inheritdoc/>
    public IEnumerable<Arc> Arcs => _graph.EnumerateArcs();

    /// <summary>The engine that stores the copy and runs its queries.</summary>
    internal FrozenGraph Engine => _graph;

    /// <inheritdoc/>
    public IReadOnlyList<decimal> Coordinates(int vertex) => _graph.DecimalCoordinates(vertex);

    /// <inheritdoc/>
    public IReadOnlyList<int> OutNeighbors(int vertex) => _graph.OutNeighbors(vertex);

    /// <inheritdoc/>
    public IReadOnlyList<int> InNeighbors(int vertex) => _graph.InNeighbors(vertex);

    /// <inheritdoc/>
    public bool HasArc(int u, int v) => _graph.HasArc(u, v);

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
