using System.Diagnostics;
using System.Runtime.InteropServices;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Validation;

namespace BeaconAttraction;

/// <summary>
/// The engine of the mutable graphs: <see cref="GeometricGraph"/> and
/// <see cref="DirectedGeometricGraph"/> keep their vertices and links here and run their
/// queries here; they differ only in how they name the links (edges or arcs). Every
/// operation is checked when it is called; a rejected operation throws and leaves the graph
/// unchanged, so the graph is always valid (unless validation was turned off).
/// </summary>
/// <remarks>
/// <para>
/// Storage: a vertex is its id. Coordinates live in one flat list of scaled integers
/// (<c>value · 10^k</c>). Links are stored as arcs: one list of out-neighbors per vertex and
/// one of in-neighbors. An undirected graph has both arcs of every edge, so its in-neighbors
/// are its out-neighbors, and it keeps a single set of lists for both: adding the arc
/// <c>u→v</c> to it adds <c>v→u</c> too, which is the edge <c>u–v</c>.
/// </para>
/// <para>
/// Validity is that of the segments (MODEL.md §2, M2). The validator keeps the segments: an
/// edge, or the one or two arcs between two vertices. An arc is checked only when its segment
/// is new, and the segment goes when its last arc does.
/// </para>
/// </remarks>
internal sealed class MutableGraph : IGraphView
{
    private readonly Precision _precision;
    private readonly GraphValidator? _validator;   // null: the geometric checks are off
    private readonly List<Int128> _coords = [];
    private readonly List<List<int>> _outNeighbors = [];
    private readonly List<List<int>> _inNeighbors;   // _outNeighbors itself when undirected
    private readonly LinearIndex _neighborIndex;

    // Bounding box per axis. It only grows, so the bit length it gives is an upper bound.
    private readonly Int128[] _min;
    private readonly Int128[] _max;

    /// <summary>Creates an empty graph.</summary>
    /// <param name="dimension">The dimension of every vertex position, at least 1.</param>
    /// <param name="decimals">The fixed number of decimals <c>k</c>, between 0 and 28.</param>
    /// <param name="kind">Whether the links are edges (both ways) or arcs (one way).</param>
    /// <param name="validate">Whether to run the geometric checks.</param>
    public MutableGraph(int dimension, int decimals, GraphKind kind, bool validate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dimension, 1);
        Dimension = dimension;
        Kind = kind;
        _precision = Precision.Create(decimals);
        _min = new Int128[dimension];
        _max = new Int128[dimension];
        _inNeighbors = kind == GraphKind.Directed ? [] : _outNeighbors;
        _validator = validate ? new GraphValidator(this) : null;
        _neighborIndex = new LinearIndex(this);
    }

    public int Dimension { get; }

    public int Decimals => _precision.Decimals;

    public GraphKind Kind { get; }

    public int VertexCount => _outNeighbors.Count;

    /// <summary>The number of arcs: two per edge in an undirected graph.</summary>
    public int ArcCount { get; private set; }

    /// <summary>Increases with every change; used to detect changes during a query.</summary>
    public int Version { get; private set; }

    /// <summary>Reference mode (tests only): every query computes with <see cref="System.Numerics.BigInteger"/>.</summary>
    public bool ReferenceMode { get; set; }

    public Precision Precision => _precision;

    public ArithmeticPath QueryArithmetic =>
        ArithmeticBounds.Choose(ArithmeticBounds.BitLength(Width([])), Dimension, ReferenceMode);

    public NeighborIndex NeighborIndex => _neighborIndex;

    /// <summary>Adds a vertex and returns its id (0, 1, 2, …).</summary>
    /// <exception cref="GraphValidationException">The vertex would make the graph invalid.</exception>
    public int AddVertex(ReadOnlySpan<decimal> coordinates)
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
        _outNeighbors.Add([]);
        if (Kind == GraphKind.Directed)
        {
            _inNeighbors.Add([]);
        }

        Extend(position, first: id == 0);
        _validator?.VertexAdded(id);
        Version++;
        return id;
    }

    /// <summary>Moves a vertex to a new position.</summary>
    /// <exception cref="GraphValidationException">The move would make the graph invalid; the vertex stays where it was.</exception>
    public void MoveVertex(int vertex, ReadOnlySpan<decimal> to)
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
    /// Adds the arc <c>u→v</c>, the edge <c>u–v</c> in an undirected graph. Returns
    /// <see langword="false"/> if it already exists; nothing changes then.
    /// </summary>
    /// <exception cref="GraphValidationException">A self-loop, or a segment that would pass through another vertex.</exception>
    public bool AddArc(int u, int v)
    {
        this.CheckVertex(u);
        this.CheckVertex(v);
        if (u == v)
        {
            throw new GraphValidationException([new SelfLoop(u)]);
        }

        if (HasArc(u, v))
        {
            return false;
        }

        // The segment is new unless the opposite arc lies on it already. An undirected graph
        // never has that arc here: it is this one.
        var newSegment = Kind == GraphKind.Undirected || !HasArc(v, u);
        if (newSegment && _validator is not null)
        {
            var violations = _validator.CheckAddSegment(u, v);
            if (violations.Count > 0)
            {
                throw new GraphValidationException(violations);
            }
        }

        _outNeighbors[u].Add(v);
        _inNeighbors[v].Add(u);
        if (newSegment)
        {
            _validator?.SegmentAdded(new Segment(u, v));
        }

        ArcCount += Kind == GraphKind.Directed ? 1 : 2;
        Version++;
        return true;
    }

    /// <summary>
    /// Removes a vertex and its links; every vertex above it takes the id one below its own, and
    /// every link follows its vertices (MODEL.md §2, "Removing a vertex"). <c>O(V·d + E)</c>:
    /// every id above it stored in the graph changes.
    /// </summary>
    public void RemoveVertex(int vertex)
    {
        this.CheckVertex(vertex);

        // Its links first, as any removal of a link: the arc count and the validator's segments
        // follow. In an undirected graph the in-neighbor lists are the out-neighbor lists, so the
        // second loop finds none left.
        foreach (var v in _outNeighbors[vertex].ToArray())
        {
            RemoveArc(vertex, v);
        }

        foreach (var u in _inNeighbors[vertex].ToArray())
        {
            RemoveArc(u, vertex);
        }

        // Then the vertex itself: the vertices above it move down one place.
        _coords.RemoveRange(vertex * Dimension, Dimension);
        _outNeighbors.RemoveAt(vertex);
        if (Kind == GraphKind.Directed)
        {
            _inNeighbors.RemoveAt(vertex);
        }

        // The neighbor lists hold ids: those above the vertex take the id one below their own.
        Renumber(_outNeighbors, vertex);
        if (Kind == GraphKind.Directed)
        {
            Renumber(_inNeighbors, vertex);
        }

        _validator?.VertexRemoved(vertex);
        Version++;
    }

    /// <summary>
    /// Removes the arc <c>u→v</c>, the edge <c>u–v</c> in an undirected graph. Returns
    /// <see langword="false"/> if there was none.
    /// </summary>
    public bool RemoveArc(int u, int v)
    {
        this.CheckVertex(u);
        this.CheckVertex(v);
        if (!RemoveFrom(_outNeighbors[u], v))
        {
            return false;
        }

        RemoveFrom(_inNeighbors[v], u);

        // The segment goes with its last arc.
        if (Kind == GraphKind.Undirected || !HasArc(v, u))
        {
            _validator?.SegmentRemoved(new Segment(u, v));
        }

        ArcCount -= Kind == GraphKind.Directed ? 1 : 2;
        Version++;
        return true;
    }

    /// <summary>Whether the arc <c>u→v</c> exists, the edge <c>u–v</c> in an undirected graph.</summary>
    public bool HasArc(int u, int v) => this.ContainsArc(u, v);

    /// <summary>The out-neighbors of a vertex (its neighbors, when undirected), read-only.</summary>
    public IReadOnlyList<int> OutNeighbors(int vertex)
    {
        this.CheckVertex(vertex);
        return _outNeighbors[vertex].AsReadOnly();
    }

    /// <summary>The in-neighbors of a vertex (its neighbors, when undirected), read-only.</summary>
    public IReadOnlyList<int> InNeighbors(int vertex)
    {
        this.CheckVertex(vertex);
        return _inNeighbors[vertex].AsReadOnly();
    }

    /// <summary>
    /// The other endpoint of each segment at <paramref name="vertex"/>, once each: its
    /// neighbors, or in a directed graph, the vertices joined to it by an arc either way.
    /// </summary>
    public IEnumerable<int> SegmentNeighbors(int vertex)
    {
        if (Kind == GraphKind.Undirected)
        {
            return _outNeighbors[vertex];
        }

        var ends = new HashSet<int>(_outNeighbors[vertex]);
        ends.UnionWith(_inNeighbors[vertex]);
        return ends;
    }

    /// <summary>
    /// A directed copy of this undirected graph, with the same vertex ids: each edge becomes
    /// its two arcs, one each way. It has the same positions and segments, so nothing is
    /// checked again; its validator learns them as they are, and it validates the copy's own
    /// changes when this graph validates.
    /// </summary>
    public MutableGraph ToDirected()
    {
        Debug.Assert(Kind == GraphKind.Undirected, "Only an undirected graph has a directed copy.");
        var copy = CopyPositions(GraphKind.Directed);
        foreach (var neighbors in _outNeighbors)
        {
            // Each neighbor is at the head of one of the edge's arcs and at the tail of the other.
            copy._outNeighbors.Add([.. neighbors]);
            copy._inNeighbors.Add([.. neighbors]);
        }

        copy.ArcCount = ArcCount;
        copy.LearnAsValid();
        return copy;
    }

    /// <summary>
    /// An undirected copy of this directed graph, with the same vertex ids: each segment
    /// becomes an edge, whether one arc lies on it or two. The directions are lost, so a
    /// directed copy of the result has both arcs of every segment. It has the same positions
    /// and segments, so nothing is checked again; its validator learns them as they are, and
    /// it validates the copy's own changes when this graph validates.
    /// </summary>
    public MutableGraph ToUndirected()
    {
        Debug.Assert(Kind == GraphKind.Directed, "Only a directed graph has an undirected copy.");
        var copy = CopyPositions(GraphKind.Undirected);
        var listed = new HashSet<int>();
        for (var v = 0; v < VertexCount; v++)
        {
            // The other end of each segment at v, once: the out-neighbors, then the in-neighbors
            // with no arc back. So the undirected copy of a directed copy has the original lists.
            List<int> neighbors = [.. _outNeighbors[v]];
            listed.Clear();
            listed.UnionWith(neighbors);
            foreach (var u in _inNeighbors[v])
            {
                if (listed.Add(u))
                {
                    neighbors.Add(u);
                }
            }

            copy._outNeighbors.Add(neighbors);
            copy.ArcCount += neighbors.Count;
        }

        copy.LearnAsValid();
        return copy;
    }

    public AttractionPath AttractionPath(int beacon, int vertex)
    {
        this.CheckVertex(beacon);
        this.CheckVertex(vertex);
        return Unchanged(Version, Attraction.Path(this, beacon, vertex));
    }

    public AttractionTree AttractionTree(int beacon, int vertex, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        this.CheckVertex(vertex);
        return Unchanged(Version, Attraction.Tree(this, beacon, vertex, parallel));
    }

    public AttractionTree AttractionBeaconTree(int beacon, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        return Unchanged(Version, Attraction.BeaconTree(this, beacon, parallel));
    }

    public AttractionForest AttractionForest(int beacon, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        return Unchanged(Version, Attraction.Forest(this, beacon, parallel));
    }

    public ComponentTable Components() => Unchanged(Version, new ComponentTable(this));

    public IReadOnlyList<int> Kernel(ParallelOptions? parallel) => Unchanged(Version, Kernels.Kernel(this, parallel));

    public bool IsInKernel(int beacon, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        return Unchanged(Version, Kernels.IsInKernel(this, beacon, parallel));
    }

    public IReadOnlyList<int> ComponentKernel(int vertex, ParallelOptions? parallel)
    {
        this.CheckVertex(vertex);
        return Unchanged(Version, Kernels.ComponentKernel(this, vertex, parallel));
    }

    public bool IsInComponentKernel(int beacon, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        return Unchanged(Version, Kernels.IsInComponentKernel(this, beacon, parallel));
    }

    public Cover MinimumCover(TimeSpan? timeLimit, ParallelOptions? parallel) =>
        Unchanged(Version, Covers.MinimumCover(this, timeLimit, parallel));

    public Cover GreedyCover(TimeSpan? timeLimit, ParallelOptions? parallel) =>
        Unchanged(Version, Covers.GreedyCover(this, timeLimit, parallel));

    public ReadOnlyMemory<int> VerticesByOutDegree() => this.SortByOutDegree([.. Enumerable.Range(0, VertexCount)]);

    public ComponentTable? KeptComponents => null;

    public ReadOnlySpan<int> OutNeighborSpan(int vertex) => CollectionsMarshal.AsSpan(_outNeighbors[vertex]);

    public ReadOnlySpan<int> InNeighborSpan(int vertex) => CollectionsMarshal.AsSpan(_inNeighbors[vertex]);

    public ReadOnlySpan<Int128> ScaledCoordinates(int vertex) =>
        CollectionsMarshal.AsSpan(_coords).Slice(vertex * Dimension, Dimension);

    /// <summary>
    /// The arithmetic for validation tests (products of two differences), with the
    /// bounding box extended by <paramref name="extra"/> (a position not yet stored).
    /// </summary>
    public ArithmeticPath ValidationArithmetic(ReadOnlySpan<Int128> extra) =>
        ArithmeticBounds.ChooseDegreeTwo(ArithmeticBounds.BitLength(Width(extra)), Dimension);

    /// <summary>Lowers by one every id above <paramref name="removed"/> in <paramref name="lists"/>.</summary>
    private static void Renumber(List<List<int>> lists, int removed)
    {
        foreach (var list in lists)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] > removed)
                {
                    list[i]--;
                }
            }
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

    /// <summary>
    /// A graph of the given kind with this graph's coordinates and bounding box, which
    /// validates when this graph does. It has no vertices until the caller adds a list for
    /// each one.
    /// </summary>
    private MutableGraph CopyPositions(GraphKind kind)
    {
        var copy = new MutableGraph(Dimension, Decimals, kind, validate: _validator is not null);
        copy._coords.AddRange(_coords);
        _min.CopyTo(copy._min, 0);
        _max.CopyTo(copy._max, 0);
        return copy;
    }

    /// <summary>
    /// Tells this graph's validator, if it has one, the vertices and segments as they are,
    /// without checking them: a copy is exactly as valid as its source.
    /// </summary>
    private void LearnAsValid()
    {
        if (_validator is null)
        {
            return;
        }

        for (var v = 0; v < VertexCount; v++)
        {
            _validator.VertexAdded(v);
        }

        for (var u = 0; u < VertexCount; u++)
        {
            foreach (var v in SegmentNeighbors(u).Where(w => w > u))
            {
                _validator.SegmentAdded(new Segment(u, v));
            }
        }
    }
}
