using System.Runtime.InteropServices;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Validation;

namespace BeaconAttraction;

/// <summary>
/// A mutable geometric graph (MODEL.md §2). Every operation is checked when it is called;
/// a rejected operation throws and leaves the graph unchanged, so the graph is always valid
/// (unless validation was turned off).
/// </summary>
/// <remarks>
/// Storage: a vertex is its id. Coordinates live in one flat array of scaled integers
/// (<c>value · 10^k</c>), neighbors in one list per vertex.
/// </remarks>
public sealed class GeometricGraph : IGeometricGraph, IGraphView
{
    private readonly Precision _precision;
    private readonly GraphValidator? _validator;   // null: the geometric checks are off
    private readonly List<Int128> _coords = [];
    private readonly List<List<int>> _neighbors = [];
    private readonly LinearIndex _neighborIndex;

    // Bounding box per axis. It only grows, so the bit length it gives is an upper bound.
    private readonly Int128[] _min;
    private readonly Int128[] _max;

    /// <summary>Creates an empty graph.</summary>
    /// <param name="dimension">The dimension of every vertex position, at least 1.</param>
    /// <param name="decimals">The fixed number of decimals <c>k</c>, between 0 and 28.</param>
    /// <param name="validate">
    /// Whether to run the geometric checks (coincident positions, vertices inside edges).
    /// Precision, size limits and self-loops are always checked.
    /// </param>
    public GeometricGraph(int dimension, int decimals, bool validate = true)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dimension, 1);
        Dimension = dimension;
        _precision = Precision.Create(decimals);
        _min = new Int128[dimension];
        _max = new Int128[dimension];
        _validator = validate ? new GraphValidator(this) : null;
        _neighborIndex = new LinearIndex(this);
    }

    /// <inheritdoc/>
    public int Dimension { get; }

    /// <inheritdoc/>
    public int Decimals => _precision.Decimals;

    /// <inheritdoc/>
    public int VertexCount => _neighbors.Count;

    /// <inheritdoc/>
    public int EdgeCount { get; private set; }

    /// <inheritdoc/>
    public IEnumerable<Edge> Edges => this.EnumerateEdges();

    /// <summary>Increases with every change; used to detect changes during a query.</summary>
    internal int Version { get; private set; }

    /// <summary>Reference mode (tests only): every query computes with <see cref="System.Numerics.BigInteger"/>.</summary>
    internal bool ReferenceMode { get; set; }

    Precision IGraphView.Precision => _precision;

    ArithmeticPath IGraphView.QueryArithmetic =>
        ArithmeticBounds.Choose(ArithmeticBounds.BitLength(Width([])), Dimension, ReferenceMode);

    /// <summary>Adds a vertex and returns its id (0, 1, 2, …).</summary>
    /// <remarks>
    /// Integers convert to <see cref="decimal"/> implicitly: <c>AddVertex(4, 1)</c>. A
    /// <see cref="double"/> must be converted by the caller: <c>AddVertex((decimal)x, (decimal)y)</c>.
    /// </remarks>
    /// <exception cref="GraphValidationException">The vertex would make the graph invalid.</exception>
    public int AddVertex(params ReadOnlySpan<decimal> coordinates)
    {
        var id = VertexCount;
        var position = Scale(coordinates, id);
        if (_validator is not null)
        {
            var violations = _validator.CheckAddVertex(position, id);
            if (violations.Count > 0)
            {
                throw new GraphValidationException(violations);
            }
        }

        _coords.AddRange(position);
        _neighbors.Add([]);
        Extend(position, first: id == 0);
        _validator?.VertexAdded(id);
        Version++;
        return id;
    }

    /// <summary>Moves a vertex to a new position.</summary>
    /// <exception cref="GraphValidationException">The move would make the graph invalid; the vertex stays where it was.</exception>
    public void MoveVertex(int vertex, params ReadOnlySpan<decimal> to)
    {
        this.CheckVertex(vertex);
        var position = Scale(to, vertex);
        if (_validator is not null)
        {
            var violations = _validator.CheckMoveVertex(vertex, position);
            if (violations.Count > 0)
            {
                throw new GraphValidationException(violations);
            }
        }

        // The validator finds vertices by position, so it is told before and after the move.
        _validator?.VertexMoving(vertex);
        for (var i = 0; i < Dimension; i++)
        {
            _coords[(vertex * Dimension) + i] = position[i];
        }

        _validator?.VertexMoved(vertex);
        Extend(position, first: false);
        Version++;
    }

    /// <summary>
    /// Adds the edge <c>u–v</c>. Returns <see langword="false"/> if it already exists (in
    /// either order); nothing changes then, as with <see cref="HashSet{T}.Add"/>.
    /// </summary>
    /// <exception cref="GraphValidationException">A self-loop, or an edge that would pass through another vertex.</exception>
    public bool AddEdge(int u, int v)
    {
        this.CheckVertex(u);
        this.CheckVertex(v);
        if (u == v)
        {
            throw new GraphValidationException([new SelfLoop(u)]);
        }

        if (HasEdge(u, v))
        {
            return false;
        }

        if (_validator is not null)
        {
            var violations = _validator.CheckAddEdge(u, v);
            if (violations.Count > 0)
            {
                throw new GraphValidationException(violations);
            }
        }

        _neighbors[u].Add(v);
        _neighbors[v].Add(u);
        _validator?.EdgeAdded(new Edge(u, v).Normalized());
        EdgeCount++;
        Version++;
        return true;
    }

    /// <summary>Removes the edge <c>u–v</c>. Returns <see langword="false"/> if there was no such edge.</summary>
    public bool RemoveEdge(int u, int v)
    {
        this.CheckVertex(u);
        this.CheckVertex(v);
        if (!RemoveFrom(_neighbors[u], v))
        {
            return false;
        }

        RemoveFrom(_neighbors[v], u);
        _validator?.EdgeRemoved(new Edge(u, v).Normalized());
        EdgeCount--;
        Version++;
        return true;
    }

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
    public FrozenGeometricGraph ToFrozen(NeighborIndexKind index = NeighborIndexKind.Automatic, ParallelOptions? parallel = null) =>
        new(this, index: index, parallel: parallel);

    /// <inheritdoc/>
    public IReadOnlyList<decimal> Coordinates(int vertex) => this.DecimalCoordinates(vertex);

    /// <inheritdoc/>
    public IReadOnlyList<int> Neighbors(int vertex)
    {
        this.CheckVertex(vertex);
        return _neighbors[vertex].AsReadOnly();
    }

    /// <inheritdoc/>
    public AttractionPath AttractionPath(int beacon, int vertex)
    {
        this.CheckVertex(beacon);
        this.CheckVertex(vertex);
        return Unchanged(Version, Attraction.Path(this, beacon, vertex));
    }

    /// <inheritdoc/>
    public AttractionTree AttractionTree(int beacon, int vertex, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        this.CheckVertex(vertex);
        return Unchanged(Version, Attraction.Tree(this, beacon, vertex, parallel));
    }

    /// <inheritdoc/>
    public AttractionTree AttractionBeaconTree(int beacon, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        return Unchanged(Version, Attraction.BeaconTree(this, beacon, parallel));
    }

    /// <inheritdoc/>
    public AttractionForest AttractionForest(int beacon, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        return Unchanged(Version, Attraction.Forest(this, beacon, parallel));
    }

    /// <inheritdoc/>
    public IReadOnlyList<int> Kernel(ParallelOptions? parallel = null) => Unchanged(Version, Kernels.Kernel(this, parallel));

    /// <inheritdoc/>
    public bool IsInKernel(int beacon, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        return Unchanged(Version, Kernels.IsInKernel(this, beacon, parallel));
    }

    /// <inheritdoc/>
    public IReadOnlyList<int> ComponentKernel(int vertex, ParallelOptions? parallel = null)
    {
        this.CheckVertex(vertex);
        return Unchanged(Version, Kernels.ComponentKernel(this, vertex, parallel));
    }

    /// <inheritdoc/>
    public bool IsInComponentKernel(int beacon, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        return Unchanged(Version, Kernels.IsInComponentKernel(this, beacon, parallel));
    }

    /// <inheritdoc/>
    public bool HasEdge(int u, int v) => this.ContainsEdge(u, v);

    NeighborIndex IGraphView.NeighborIndex => _neighborIndex;

    ReadOnlyMemory<int> IGraphView.VerticesByDegree() => this.SortByDegree([.. Enumerable.Range(0, VertexCount)]);

    ReadOnlySpan<int> IGraphView.NeighborSpan(int vertex) => CollectionsMarshal.AsSpan(_neighbors[vertex]);

    ReadOnlySpan<Int128> IGraphView.ScaledCoordinates(int vertex) => ScaledCoordinates(vertex);

    /// <summary>The scaled coordinates of a vertex (no copy).</summary>
    internal ReadOnlySpan<Int128> ScaledCoordinates(int vertex) =>
        CollectionsMarshal.AsSpan(_coords).Slice(vertex * Dimension, Dimension);

    /// <summary>
    /// The arithmetic for validation tests (products of two differences), with the
    /// bounding box extended by <paramref name="extra"/> (a position not yet stored).
    /// </summary>
    internal ArithmeticPath ValidationArithmetic(ReadOnlySpan<Int128> extra) =>
        ArithmeticBounds.ChooseDegreeTwo(ArithmeticBounds.BitLength(Width(extra)), Dimension);

    /// <summary>
    /// The widest extent of the bounding box over the axes, extended by <paramref name="extra"/>
    /// (a position not yet stored). Every coordinate difference is at most this wide.
    /// </summary>
    private Int128 Width(ReadOnlySpan<Int128> extra)
    {
        Int128 largest = 0;
        for (var i = 0; i < Dimension; i++)
        {
            var lo = _min[i];
            var hi = _max[i];
            if (VertexCount == 0 && extra.Length > 0)
            {
                lo = hi = extra[i];
            }
            else if (extra.Length > 0)
            {
                lo = Int128.Min(lo, extra[i]);
                hi = Int128.Max(hi, extra[i]);
            }

            largest = Int128.Max(largest, hi - lo);
        }

        return largest;
    }

    private T Unchanged<T>(int version, T result) =>
        Version == version
            ? result
            : throw new InvalidOperationException("The graph was modified while the query ran.");

    private Int128[] Scale(ReadOnlySpan<decimal> coordinates, int vertex)
    {
        if (coordinates.Length != Dimension)
        {
            throw new ArgumentException(
                $"Expected {Dimension} coordinates, got {coordinates.Length}.", nameof(coordinates));
        }

        var scaled = new Int128[Dimension];
        for (var i = 0; i < scaled.Length; i++)
        {
            var result = _precision.TryScale(coordinates[i], out scaled[i]);
            if (result == ScaleResult.TooManyDecimals)
            {
                throw new GraphValidationException([new PrecisionExceeded(vertex)]);
            }

            if (result == ScaleResult.OverLimit)
            {
                throw new GraphValidationException([new CoordinateOutOfRange(vertex)]);
            }
        }

        return scaled;
    }

    private void Extend(ReadOnlySpan<Int128> position, bool first)
    {
        for (var i = 0; i < Dimension; i++)
        {
            _min[i] = first ? position[i] : Int128.Min(_min[i], position[i]);
            _max[i] = first ? position[i] : Int128.Max(_max[i], position[i]);
        }
    }


    private static bool RemoveFrom(List<int> list, int value)
    {
        var index = list.IndexOf(value);
        if (index < 0)
        {
            return false;
        }

        list[index] = list[^1];
        list.RemoveAt(list.Count - 1);
        return true;
    }
}
