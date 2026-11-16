using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
public sealed class GeometricGraph : IGeometricGraph
{
    private readonly Precision _precision;
    private readonly bool _validate;
    [SuppressMessage("Performance", "CA1859",
        Justification = "Replaceable by a spatial index later (TODO.md, faster validation).")]
    private readonly IGraphValidator _validator = LinearScanValidator.Instance;
    private readonly List<Int128> _coords = [];
    private readonly List<List<int>> _neighbors = [];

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
        _validate = validate;
        _min = new Int128[dimension];
        _max = new Int128[dimension];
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
    public IEnumerable<Edge> Edges
    {
        get
        {
            for (var u = 0; u < _neighbors.Count; u++)
            {
                foreach (var v in _neighbors[u])
                {
                    if (u < v)
                    {
                        yield return new Edge(u, v);
                    }
                }
            }
        }
    }

    /// <summary>Increases with every change; used to detect changes during a query.</summary>
    internal int Version { get; private set; }

    /// <summary>Adds a vertex and returns its id (0, 1, 2, …).</summary>
    /// <exception cref="GraphValidationException">The vertex would make the graph invalid.</exception>
    public int AddVertex(params ReadOnlySpan<decimal> coordinates) => AddVertexCore(coordinates);

    /// <inheritdoc cref="AddVertex(ReadOnlySpan{decimal})"/>
    public int AddVertex(params ReadOnlySpan<double> coordinates) => AddVertexCore(coordinates);

    /// <inheritdoc cref="AddVertex(ReadOnlySpan{decimal})"/>
    public int AddVertex(params ReadOnlySpan<float> coordinates) => AddVertexCore(coordinates);

    /// <inheritdoc cref="AddVertex(ReadOnlySpan{decimal})"/>
    public int AddVertex(params ReadOnlySpan<long> coordinates) => AddVertexCore(coordinates);

    /// <inheritdoc cref="AddVertex(ReadOnlySpan{decimal})"/>
    public int AddVertex(params ReadOnlySpan<int> coordinates) => AddVertexCore(coordinates);

    /// <summary>Moves a vertex to a new position.</summary>
    /// <exception cref="GraphValidationException">The move would make the graph invalid; the vertex stays where it was.</exception>
    public void MoveVertex(int vertex, params ReadOnlySpan<decimal> to) => MoveVertexCore(vertex, to);

    /// <inheritdoc cref="MoveVertex(int, ReadOnlySpan{decimal})"/>
    public void MoveVertex(int vertex, params ReadOnlySpan<double> to) => MoveVertexCore(vertex, to);

    /// <inheritdoc cref="MoveVertex(int, ReadOnlySpan{decimal})"/>
    public void MoveVertex(int vertex, params ReadOnlySpan<float> to) => MoveVertexCore(vertex, to);

    /// <inheritdoc cref="MoveVertex(int, ReadOnlySpan{decimal})"/>
    public void MoveVertex(int vertex, params ReadOnlySpan<long> to) => MoveVertexCore(vertex, to);

    /// <inheritdoc cref="MoveVertex(int, ReadOnlySpan{decimal})"/>
    public void MoveVertex(int vertex, params ReadOnlySpan<int> to) => MoveVertexCore(vertex, to);

    /// <summary>
    /// Adds the edge <c>u–v</c>. Returns <see langword="false"/> if it already exists (in
    /// either order); nothing changes then, as with <see cref="HashSet{T}.Add"/>.
    /// </summary>
    /// <exception cref="GraphValidationException">A self-loop, or an edge that would pass through another vertex.</exception>
    public bool AddEdge(int u, int v)
    {
        CheckVertex(u);
        CheckVertex(v);
        if (u == v)
        {
            throw new GraphValidationException([new SelfLoop(u)]);
        }

        if (HasEdge(u, v))
        {
            return false;
        }

        if (_validate)
        {
            var violations = new List<Violation>();
            _validator.CheckAddEdge(this, u, v, violations);
            if (violations.Count > 0)
            {
                throw new GraphValidationException(violations);
            }
        }

        _neighbors[u].Add(v);
        _neighbors[v].Add(u);
        EdgeCount++;
        Version++;
        return true;
    }

    /// <summary>Removes the edge <c>u–v</c>. Returns <see langword="false"/> if there was no such edge.</summary>
    public bool RemoveEdge(int u, int v)
    {
        CheckVertex(u);
        CheckVertex(v);
        if (!RemoveFrom(_neighbors[u], v))
        {
            return false;
        }

        RemoveFrom(_neighbors[v], u);
        EdgeCount--;
        Version++;
        return true;
    }

    /// <inheritdoc/>
    public IReadOnlyList<decimal> Coordinates(int vertex)
    {
        CheckVertex(vertex);
        var position = Position(vertex);
        var result = new decimal[Dimension];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = _precision.ToDecimal(position[i]);
        }

        return result;
    }

    /// <inheritdoc/>
    public IReadOnlyList<int> Neighbors(int vertex)
    {
        CheckVertex(vertex);
        return _neighbors[vertex].AsReadOnly();
    }

    /// <inheritdoc/>
    public bool HasEdge(int u, int v)
    {
        CheckVertex(u);
        CheckVertex(v);
        var (shorter, other) = _neighbors[u].Count <= _neighbors[v].Count ? (u, v) : (v, u);
        return _neighbors[shorter].Contains(other);
    }

    /// <summary>The scaled coordinates of a vertex (no copy).</summary>
    internal ReadOnlySpan<Int128> Position(int vertex) =>
        CollectionsMarshal.AsSpan(_coords).Slice(vertex * Dimension, Dimension);

    /// <summary>
    /// The arithmetic for validation tests (products of two differences), with the
    /// bounding box extended by <paramref name="extra"/> (a position not yet stored).
    /// </summary>
    internal ArithmeticPath DegreeTwoPath(ReadOnlySpan<Int128> extra)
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

        return ArithmeticBounds.ChooseDegreeTwo(ArithmeticBounds.BitLength(largest), Dimension);
    }

    private Int128[] Scale<T>(ReadOnlySpan<T> coordinates, int vertex)
        where T : struct, INumberBase<T>
    {
        if (coordinates.Length != Dimension)
        {
            throw new ArgumentException(
                $"Expected {Dimension} coordinates, got {coordinates.Length}.", nameof(coordinates));
        }

        var scaled = new Int128[Dimension];
        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = _precision.TryScale(coordinates[i], out var s) switch
            {
                ScaleResult.Ok => s,
                ScaleResult.TooManyDecimals => throw new GraphValidationException([new PrecisionExceeded(vertex)]),
                ScaleResult.OverLimit => throw new GraphValidationException([new CoordinateOutOfRange(vertex)]),
                _ => throw new ArgumentException("Coordinates must be finite numbers.", nameof(coordinates)),
            };
        }

        return scaled;
    }

    private int AddVertexCore<T>(ReadOnlySpan<T> coordinates)
        where T : struct, INumberBase<T>
    {
        var id = VertexCount;
        var position = Scale(coordinates, id);
        if (_validate)
        {
            var violations = new List<Violation>();
            _validator.CheckAddVertex(this, position, id, violations);
            if (violations.Count > 0)
            {
                throw new GraphValidationException(violations);
            }
        }

        _coords.AddRange(position);
        _neighbors.Add([]);
        Extend(position, first: id == 0);
        Version++;
        return id;
    }

    private void MoveVertexCore<T>(int vertex, ReadOnlySpan<T> to)
        where T : struct, INumberBase<T>
    {
        CheckVertex(vertex);
        var position = Scale(to, vertex);
        if (_validate)
        {
            var violations = new List<Violation>();
            _validator.CheckMoveVertex(this, vertex, position, violations);
            if (violations.Count > 0)
            {
                throw new GraphValidationException(violations);
            }
        }

        for (var i = 0; i < Dimension; i++)
        {
            _coords[(vertex * Dimension) + i] = position[i];
        }

        Extend(position, first: false);
        Version++;
    }

    private void Extend(ReadOnlySpan<Int128> position, bool first)
    {
        for (var i = 0; i < Dimension; i++)
        {
            _min[i] = first ? position[i] : Int128.Min(_min[i], position[i]);
            _max[i] = first ? position[i] : Int128.Max(_max[i], position[i]);
        }
    }

    private void CheckVertex(int vertex, [CallerArgumentExpression(nameof(vertex))] string? name = null)
    {
        if (vertex < 0 || vertex >= VertexCount)
        {
            throw new ArgumentOutOfRangeException(name, vertex, $"There is no vertex {vertex}; the graph has {VertexCount}.");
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
