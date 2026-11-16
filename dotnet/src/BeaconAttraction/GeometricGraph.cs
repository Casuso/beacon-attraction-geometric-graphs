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
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1859",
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
    /// Precision, size limits, self-loops and duplicate edges are always checked.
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
    public int AddVertex(params ReadOnlySpan<decimal> coordinates) =>
        AddScaled(Scale(coordinates, VertexCount));

    /// <inheritdoc cref="AddVertex(ReadOnlySpan{decimal})"/>
    public int AddVertex(params ReadOnlySpan<double> coordinates) =>
        AddScaled(Scale(coordinates, VertexCount));

    /// <inheritdoc cref="AddVertex(ReadOnlySpan{decimal})"/>
    public int AddVertex(params ReadOnlySpan<float> coordinates) =>
        AddScaled(Scale(coordinates, VertexCount));

    /// <inheritdoc cref="AddVertex(ReadOnlySpan{decimal})"/>
    public int AddVertex(params ReadOnlySpan<long> coordinates) =>
        AddScaled(Scale(coordinates, VertexCount));

    /// <inheritdoc cref="AddVertex(ReadOnlySpan{decimal})"/>
    public int AddVertex(params ReadOnlySpan<int> coordinates) =>
        AddScaled(Scale(coordinates, VertexCount));

    /// <summary>Moves a vertex to a new position.</summary>
    /// <exception cref="GraphValidationException">The move would make the graph invalid; the vertex stays where it was.</exception>
    public void MoveVertex(int vertex, params ReadOnlySpan<decimal> to)
    {
        CheckVertex(vertex);
        MoveScaled(vertex, Scale(to, vertex));
    }

    /// <inheritdoc cref="MoveVertex(int, ReadOnlySpan{decimal})"/>
    public void MoveVertex(int vertex, params ReadOnlySpan<double> to)
    {
        CheckVertex(vertex);
        MoveScaled(vertex, Scale(to, vertex));
    }

    /// <inheritdoc cref="MoveVertex(int, ReadOnlySpan{decimal})"/>
    public void MoveVertex(int vertex, params ReadOnlySpan<float> to)
    {
        CheckVertex(vertex);
        MoveScaled(vertex, Scale(to, vertex));
    }

    /// <inheritdoc cref="MoveVertex(int, ReadOnlySpan{decimal})"/>
    public void MoveVertex(int vertex, params ReadOnlySpan<long> to)
    {
        CheckVertex(vertex);
        MoveScaled(vertex, Scale(to, vertex));
    }

    /// <inheritdoc cref="MoveVertex(int, ReadOnlySpan{decimal})"/>
    public void MoveVertex(int vertex, params ReadOnlySpan<int> to)
    {
        CheckVertex(vertex);
        MoveScaled(vertex, Scale(to, vertex));
    }

    /// <summary>Adds the edge <c>u–v</c>.</summary>
    /// <exception cref="GraphValidationException">
    /// A self-loop, a duplicate edge, or an edge that would pass through another vertex.
    /// </exception>
    public void AddEdge(int u, int v)
    {
        CheckVertex(u);
        CheckVertex(v);
        if (u == v)
        {
            throw new GraphValidationException([new SelfLoop(u)]);
        }

        if (HasEdge(u, v))
        {
            throw new GraphValidationException([new DuplicateEdge(new Edge(u, v))]);
        }

        if (_validate)
        {
            var violations = new List<Violation>();
            _validator.CheckAddEdge(this, u, v, violations);
            ThrowIfAny(violations);
        }

        _neighbors[u].Add(v);
        _neighbors[v].Add(u);
        EdgeCount++;
        Version++;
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
            result[i] = ExactPoint.RationalToDecimal(position[i], _precision.Scale);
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
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_coords).Slice(vertex * Dimension, Dimension);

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

    private Int128[] Scale(ReadOnlySpan<decimal> coordinates, int vertex)
    {
        var scaled = NewPosition(coordinates.Length);
        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = Accept(_precision.TryScale(coordinates[i], out var s), s, vertex);
        }

        return scaled;
    }

    private Int128[] Scale(ReadOnlySpan<double> coordinates, int vertex)
    {
        var scaled = NewPosition(coordinates.Length);
        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = Accept(_precision.TryScale(coordinates[i], out var s), s, vertex);
        }

        return scaled;
    }

    private Int128[] Scale(ReadOnlySpan<float> coordinates, int vertex)
    {
        var scaled = NewPosition(coordinates.Length);
        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = Accept(_precision.TryScale(coordinates[i], out var s), s, vertex);
        }

        return scaled;
    }

    private Int128[] Scale(ReadOnlySpan<long> coordinates, int vertex)
    {
        var scaled = NewPosition(coordinates.Length);
        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = Accept(_precision.TryScale(coordinates[i], out var s), s, vertex);
        }

        return scaled;
    }

    private Int128[] Scale(ReadOnlySpan<int> coordinates, int vertex)
    {
        var scaled = NewPosition(coordinates.Length);
        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = Accept(_precision.TryScale(coordinates[i], out var s), s, vertex);
        }

        return scaled;
    }

    private Int128[] NewPosition(int count) =>
        count == Dimension
            ? new Int128[Dimension]
            : throw new ArgumentException($"Expected {Dimension} coordinates, got {count}.");

    private static Int128 Accept(ScaleResult result, Int128 scaled, int vertex) => result switch
    {
        ScaleResult.Ok => scaled,
        ScaleResult.TooManyDecimals => throw new GraphValidationException([new PrecisionExceeded(vertex)]),
        ScaleResult.OverLimit => throw new GraphValidationException([new CoordinateOutOfRange(vertex)]),
        _ => throw new ArgumentException("Coordinates must be finite numbers."),
    };

    private int AddScaled(Int128[] position)
    {
        var id = VertexCount;
        if (_validate)
        {
            var violations = new List<Violation>();
            _validator.CheckAddVertex(this, position, id, violations);
            ThrowIfAny(violations);
        }

        _coords.AddRange(position);
        _neighbors.Add([]);
        Extend(position, first: id == 0);
        Version++;
        return id;
    }

    private void MoveScaled(int vertex, Int128[] position)
    {
        if (_validate)
        {
            var violations = new List<Violation>();
            _validator.CheckMoveVertex(this, vertex, position, violations);
            ThrowIfAny(violations);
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

    private void CheckVertex(int vertex, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(vertex))] string? name = null)
    {
        if ((uint)vertex >= (uint)VertexCount)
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

    private static void ThrowIfAny(List<Violation> violations)
    {
        if (violations.Count > 0)
        {
            throw new GraphValidationException(violations);
        }
    }
}
