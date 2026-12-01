namespace BeaconAttraction;

/// <summary>
/// A mutable directed geometric graph: vertices as in a <see cref="GeometricGraph"/>, joined by
/// arcs instead of edges. At a vertex, an object can move only along the arcs that leave it,
/// and along an arc only toward its head. Every operation is checked when it is called; a
/// rejected operation throws and leaves the graph unchanged, so the graph is always valid
/// (unless validation was turned off).
/// </summary>
/// <remarks>
/// <para>
/// A two-way link is two arcs, <c>u→v</c> and <c>v→u</c>. A graph whose every link is two-way
/// behaves exactly as the undirected graph with those edges (<see cref="GeometricGraph.ToDirected"/>).
/// </para>
/// <para>
/// Validity is that of the segments (MODEL.md §2, M2): each arc lies on the segment between
/// its endpoints, and two opposite arcs lie on the same one. An arc is checked only when its
/// segment is new, so adding <c>v→u</c> next to <c>u→v</c> is never rejected.
/// </para>
/// <para>
/// Storage: as for <see cref="GeometricGraph"/>, with a list of out-neighbors and a list of
/// in-neighbors per vertex.
/// </para>
/// </remarks>
public sealed class DirectedGeometricGraph : IDirectedGeometricGraph
{
    private readonly MutableGraph _graph;

    /// <summary>Creates an empty graph.</summary>
    /// <param name="dimension">The dimension of every vertex position, at least 1.</param>
    /// <param name="decimals">The fixed number of decimals <c>k</c>, between 0 and 28.</param>
    /// <param name="validate">
    /// Whether to run the geometric checks (coincident positions, vertices inside arcs).
    /// Precision, size limits and self-loops are always checked.
    /// </param>
    public DirectedGeometricGraph(int dimension, int decimals, bool validate = true)
        : this(new MutableGraph(dimension, decimals, GraphKind.Directed, validate))
    {
    }

    /// <summary>A graph over <paramref name="graph"/>, which must be directed.</summary>
    internal DirectedGeometricGraph(MutableGraph graph) => _graph = graph;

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

    /// <summary>The engine that stores the graph and runs its queries.</summary>
    internal MutableGraph Engine => _graph;

    /// <summary>Adds a vertex and returns its id (0, 1, 2, …).</summary>
    /// <remarks>
    /// Integers convert to <see cref="decimal"/> implicitly: <c>AddVertex(4, 1)</c>. A
    /// <see cref="double"/> must be converted by the caller: <c>AddVertex((decimal)x, (decimal)y)</c>.
    /// </remarks>
    /// <exception cref="GraphValidationException">The vertex would make the graph invalid.</exception>
    public int AddVertex(params ReadOnlySpan<decimal> coordinates) => _graph.AddVertex(coordinates);

    /// <summary>Moves a vertex to a new position, with its arcs.</summary>
    /// <exception cref="GraphValidationException">The move would make the graph invalid; the vertex stays where it was.</exception>
    public void MoveVertex(int vertex, params ReadOnlySpan<decimal> to) => _graph.MoveVertex(vertex, to);

    /// <summary>
    /// Removes a vertex and its arcs. Every vertex above it takes the id one below its own, and
    /// every arc follows its vertices, so the ids stay <c>0</c> to <c>VertexCount − 1</c>
    /// (MODEL.md §2, "Removing a vertex"). An id kept from before may name another vertex after
    /// it, or none; results and frozen copies made before keep their numbering.
    /// </summary>
    /// <remarks>
    /// A costly operation: every id above the vertex stored in the graph changes, so it costs
    /// <c>O(V·d + E)</c>, where adding or removing an arc costs its degree. A graph that loses many
    /// vertices is cheaper built again without them. It is never rejected: removing a vertex
    /// cannot make the graph invalid.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vertex"/> is not a vertex of the graph.</exception>
    public void RemoveVertex(int vertex) => _graph.RemoveVertex(vertex);

    /// <summary>
    /// Adds the arc <c>u→v</c>. Returns <see langword="false"/> if it already exists; nothing
    /// changes then, as with <see cref="HashSet{T}.Add"/>. The arc <c>v→u</c> is another one.
    /// </summary>
    /// <exception cref="GraphValidationException">A self-loop, or an arc that would pass through another vertex.</exception>
    public bool AddArc(int u, int v) => _graph.AddArc(u, v);

    /// <summary>
    /// Removes the arc <c>u→v</c>. Returns <see langword="false"/> if there was no such arc. The
    /// arc <c>v→u</c>, if any, stays.
    /// </summary>
    public bool RemoveArc(int u, int v) => _graph.RemoveArc(u, v);

    /// <summary>
    /// An undirected copy of the graph, with the same vertex ids: each segment becomes an
    /// edge, whether one arc lies on it or two. The directions are lost, so
    /// <c>ToUndirected().ToDirected()</c> has both arcs of every segment. It is not checked
    /// again (its positions and segments are this graph's), and it validates its own changes
    /// when this graph does. Later changes to this graph do not affect it.
    /// </summary>
    public GeometricGraph ToUndirected() => new(_graph.ToUndirected());

    /// <summary>
    /// An immutable copy of the graph, with the same vertex ids. It is not checked again: it
    /// is exactly as valid as this graph. Later changes to this graph do not affect it.
    /// </summary>
    /// <param name="index">
    /// How the copy finds its steepest steps: <see cref="NeighborIndexKind.Automatic"/> (the
    /// default) computes each one when a query needs it; <see cref="NeighborIndexKind.Precomputed"/>
    /// computes them all now and keeps them, <c>4·V²</c> bytes. The results are the same.
    /// </param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) builds the copy sequentially. Options build its
    /// neighbor index (and the precomputed steps) in parallel, when the graph is large enough
    /// to gain from it. The copy is the same either way.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a defined value.</exception>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    public FrozenDirectedGeometricGraph ToFrozen(NeighborIndexKind index = NeighborIndexKind.Automatic, ParallelOptions? parallel = null) =>
        new(new FrozenGraph(_graph, index: index, parallel: parallel));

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
