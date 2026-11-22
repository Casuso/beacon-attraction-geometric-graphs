using System.Collections.ObjectModel;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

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
public sealed class FrozenGeometricGraph : IGeometricGraph, IGraphView
{
    private readonly Precision _precision;
    private readonly Int128[] _coords;

    // The neighbors of v are _neighbors[_start[v] .. _start[v + 1]].
    private readonly int[] _start;
    private readonly int[] _neighbors;

    // From the exact bounding box, so it never overestimates.
    private readonly ArithmeticPath _arithmetic;

    private readonly NeighborIndex _neighborIndex;

    // Every vertex, fewest edges first: the kernel tests' witness order, sorted once.
    private readonly int[] _verticesByDegree;

    /// <param name="source">The graph to copy.</param>
    /// <param name="scanDegree">
    /// The index's scan degree, or its default. Tests use 0, so every vertex is searched.
    /// </param>
    /// <param name="leafSize">The cone k-d tree's leaf size, or its default. Tests make it small to get deep trees.</param>
    /// <param name="index">Whether the steps are computed by the index chosen by dimension, or precomputed with it.</param>
    /// <param name="thresholds">The precomputed index's parallel thresholds, or its defaults. Benchmarks vary them.</param>
    /// <param name="parallel">If given, the index is built in parallel.</param>
    internal FrozenGeometricGraph(
        IGraphView source,
        int? scanDegree = null,
        int? leafSize = null,
        NeighborIndexKind index = NeighborIndexKind.Automatic,
        ParallelThresholds? thresholds = null,
        ParallelOptions? parallel = null)
    {
        Dimension = source.Dimension;
        _precision = source.Precision;

        var n = source.VertexCount;
        _coords = new Int128[n * Dimension];
        _start = new int[n + 1];
        for (var v = 0; v < n; v++)
        {
            source.ScaledCoordinates(v).CopyTo(_coords.AsSpan(v * Dimension, Dimension));
            _start[v + 1] = _start[v] + source.NeighborSpan(v).Length;
        }

        _neighbors = new int[_start[n]];
        for (var v = 0; v < n; v++)
        {
            source.NeighborSpan(v).CopyTo(_neighbors.AsSpan(_start[v]));
        }

        _arithmetic = ArithmeticBounds.Choose(ArithmeticBounds.BitLength(Width()), Dimension, reference: false);

        // The indexes search the neighbor array itself: Build reorders each vertex's run once.
        // Each index scans the vertices with few neighbors.
        NeighborIndex computed = Dimension switch
        {
            2 => CircularIndex.Build(this, _neighbors, _start, scanDegree, parallel),
            >= 3 => KDTreeIndex.Build(this, _neighbors, _start, scanDegree, leafSize, parallel),
            _ => new LinearIndex(this),
        };

        _verticesByDegree = this.SortByDegree([.. Enumerable.Range(0, n)]);

        // The precomputed index keeps every step of the computed one, which is then dropped.
        _neighborIndex = index switch
        {
            NeighborIndexKind.Automatic => computed,
            NeighborIndexKind.Precomputed => PrecomputedIndex.Build(this, computed, thresholds, parallel),
            _ => throw new ArgumentOutOfRangeException(nameof(index), index, "Unknown neighbor index kind."),
        };
    }

    /// <inheritdoc/>
    public int Dimension { get; }

    /// <inheritdoc/>
    public int Decimals => _precision.Decimals;

    /// <inheritdoc/>
    public int VertexCount => _start.Length - 1;

    /// <inheritdoc/>
    public int EdgeCount => _neighbors.Length / 2;   // each edge appears once per endpoint

    /// <inheritdoc/>
    public IEnumerable<Edge> Edges => this.EnumerateEdges();

    /// <summary>Reference mode (tests only): every query computes with <see cref="System.Numerics.BigInteger"/>.</summary>
    internal bool ReferenceMode { get; set; }

    Precision IGraphView.Precision => _precision;

    ArithmeticPath IGraphView.QueryArithmetic => ReferenceMode ? ArithmeticPath.BigInteger : _arithmetic;

    /// <inheritdoc/>
    public IReadOnlyList<decimal> Coordinates(int vertex) => this.DecimalCoordinates(vertex);

    /// <inheritdoc/>
    public IReadOnlyList<int> Neighbors(int vertex)
    {
        this.CheckVertex(vertex);
        return new ReadOnlyCollection<int>(new ArraySegment<int>(_neighbors, _start[vertex], Degree(vertex)));
    }

    /// <inheritdoc/>
    public bool HasEdge(int u, int v) => this.ContainsEdge(u, v);

    /// <inheritdoc/>
    public AttractionPath AttractionPath(int beacon, int vertex)
    {
        this.CheckVertex(beacon);
        this.CheckVertex(vertex);
        return Attraction.Path(this, beacon, vertex);
    }

    /// <inheritdoc/>
    public AttractionTree AttractionTree(int beacon, int vertex, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        this.CheckVertex(vertex);
        return Attraction.Tree(this, beacon, vertex, parallel);
    }

    /// <inheritdoc/>
    public AttractionTree AttractionBeaconTree(int beacon, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        return Attraction.BeaconTree(this, beacon, parallel);
    }

    /// <inheritdoc/>
    public AttractionForest AttractionForest(int beacon, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        return Attraction.Forest(this, beacon, parallel);
    }

    /// <inheritdoc/>
    public IReadOnlyList<int> Kernel(ParallelOptions? parallel = null) => Kernels.Kernel(this, parallel);

    /// <inheritdoc/>
    public bool IsInKernel(int beacon, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        return Kernels.IsInKernel(this, beacon, parallel);
    }

    /// <inheritdoc/>
    public IReadOnlyList<int> ComponentKernel(int vertex, ParallelOptions? parallel = null)
    {
        this.CheckVertex(vertex);
        return Kernels.ComponentKernel(this, vertex, parallel);
    }

    /// <inheritdoc/>
    public bool IsInComponentKernel(int beacon, ParallelOptions? parallel = null)
    {
        this.CheckVertex(beacon);
        return Kernels.IsInComponentKernel(this, beacon, parallel);
    }

    NeighborIndex IGraphView.NeighborIndex => _neighborIndex;

    ReadOnlyMemory<int> IGraphView.VerticesByDegree() => _verticesByDegree;

    ReadOnlySpan<int> IGraphView.NeighborSpan(int vertex) => NeighborSpan(vertex);

    ReadOnlySpan<Int128> IGraphView.ScaledCoordinates(int vertex) => _coords.AsSpan(vertex * Dimension, Dimension);

    private ReadOnlySpan<int> NeighborSpan(int vertex) => _neighbors.AsSpan(_start[vertex], Degree(vertex));

    private int Degree(int vertex) => _start[vertex + 1] - _start[vertex];

    /// <summary>The widest extent of the exact bounding box over the axes.</summary>
    private Int128 Width()
    {
        if (VertexCount == 0)
        {
            return 0;
        }

        Int128 largest = 0;
        for (var i = 0; i < Dimension; i++)
        {
            var lo = _coords[i];
            var hi = lo;
            for (var v = 1; v < VertexCount; v++)
            {
                var x = _coords[(v * Dimension) + i];
                lo = Int128.Min(lo, x);
                hi = Int128.Max(hi, x);
            }

            largest = Int128.Max(largest, hi - lo);
        }

        return largest;
    }

}
