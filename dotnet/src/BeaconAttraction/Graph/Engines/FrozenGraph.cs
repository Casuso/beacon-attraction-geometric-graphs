using System.Collections.ObjectModel;
using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction;

/// <summary>
/// The engine of the frozen graphs: <see cref="FrozenGeometricGraph"/> and
/// <see cref="FrozenDirectedGeometricGraph"/> keep their copy here and run their queries
/// here. It is an immutable copy of a mutable graph, with the same vertex ids, exactly as
/// valid as its source and not checked again. Any number of threads can query it at once.
/// </summary>
/// <remarks>
/// Storage: coordinates in one flat array of scaled integers (<c>value · 10^k</c>).
/// Out-neighbors in compressed sparse row form: every vertex's out-neighbors back to back in
/// one array, and the offset where each vertex's run starts in another. In-neighbors likewise
/// in two more arrays, except in an undirected graph, whose in-neighbors are its
/// out-neighbors (the same two arrays). In 2D each out-neighbor run is in angular order, for
/// the circular index. From 3D on, the run of each vertex with many out-neighbors is arranged
/// as its cone k-d tree (MODEL.md §7); the other runs keep the source's order. The components,
/// with the vertices reached by all of each, are packed the same way (<see cref="ComponentTable"/>).
/// </remarks>
internal sealed class FrozenGraph : IGraphView
{
    private readonly Precision _precision;
    private readonly Int128[] _coords;

    // The out-neighbors of v are _outNeighbors[_outStart[v] .. _outStart[v + 1]], and its
    // in-neighbors likewise. In an undirected graph the in-arrays are the out-arrays.
    private readonly int[] _outStart;
    private readonly int[] _outNeighbors;
    private readonly int[] _inStart;
    private readonly int[] _inNeighbors;

    // From the exact bounding box, so it never overestimates.
    private readonly ArithmeticPath _arithmetic;

    private readonly NeighborIndex _neighborIndex;

    // Every vertex, fewest out-neighbors first: the kernel tests' witness order, sorted once.
    private readonly int[] _verticesByOutDegree;

    // The components and the vertices reached by all of each, found once: the kernel queries
    // search none.
    private readonly ComponentTable _components;

    /// <param name="source">The graph to copy.</param>
    /// <param name="scanOutDegree">
    /// The index's scan out-degree, or its default. Tests use 0, so every vertex is searched.
    /// </param>
    /// <param name="leafSize">The cone k-d tree's leaf size, or its default. Tests make it small to get deep trees.</param>
    /// <param name="index">Whether the steps are computed by the index chosen by dimension, or precomputed with it.</param>
    /// <param name="thresholds">The precomputed index's parallel thresholds, or its defaults. Benchmarks vary them.</param>
    /// <param name="parallel">If given, the index is built in parallel.</param>
    public FrozenGraph(
        IGraphView source,
        int? scanOutDegree = null,
        int? leafSize = null,
        NeighborIndexKind index = NeighborIndexKind.Automatic,
        ParallelThresholds? thresholds = null,
        ParallelOptions? parallel = null)
    {
        Dimension = source.Dimension;
        Kind = source.Kind;
        _precision = source.Precision;

        var n = source.VertexCount;
        _coords = new Int128[n * Dimension];
        for (var v = 0; v < n; v++)
        {
            source.ScaledCoordinates(v).CopyTo(_coords.AsSpan(v * Dimension, Dimension));
        }

        (_outStart, _outNeighbors) = Compress(source, incoming: false);
        (_inStart, _inNeighbors) = Kind == GraphKind.Directed ? Compress(source, incoming: true) : (_outStart, _outNeighbors);

        _arithmetic = ArithmeticBounds.Choose(ArithmeticBounds.BitLength(Width()), Dimension, reference: false);

        // The indexes search the out-neighbor array itself: Build reorders each vertex's run
        // once. Each index scans the vertices with few out-neighbors.
        NeighborIndex computed = Dimension switch
        {
            2 => CircularIndex.Build(this, _outNeighbors, _outStart, scanOutDegree, parallel),
            >= 3 => KDTreeIndex.Build(this, _outNeighbors, _outStart, scanOutDegree, leafSize, parallel),
            _ => new LinearIndex(this),
        };

        _verticesByOutDegree = this.SortByOutDegree([.. Enumerable.Range(0, n)]);
        _components = new ComponentTable(this);

        // The precomputed index keeps every step of the computed one, which is then dropped.
        _neighborIndex = index switch
        {
            NeighborIndexKind.Automatic => computed,
            NeighborIndexKind.Precomputed => PrecomputedIndex.Build(this, computed, thresholds, parallel),
            _ => throw new ArgumentOutOfRangeException(nameof(index), index, "Unknown neighbor index kind."),
        };
    }

    public int Dimension { get; }

    public int Decimals => _precision.Decimals;

    public GraphKind Kind { get; }

    public int VertexCount => _outStart.Length - 1;

    /// <summary>The number of arcs: two per edge in an undirected graph.</summary>
    public int ArcCount => _outNeighbors.Length;

    /// <summary>Reference mode (tests only): every query computes with <see cref="System.Numerics.BigInteger"/>.</summary>
    public bool ReferenceMode { get; set; }

    public Precision Precision => _precision;

    public ArithmeticPath QueryArithmetic => ReferenceMode ? ArithmeticPath.BigInteger : _arithmetic;

    public NeighborIndex NeighborIndex => _neighborIndex;

    /// <summary>The out-neighbors of a vertex (its neighbors, when undirected), read-only.</summary>
    public IReadOnlyList<int> OutNeighbors(int vertex)
    {
        this.CheckVertex(vertex);
        return ReadOnlyRun(_outNeighbors, _outStart, vertex);
    }

    /// <summary>The in-neighbors of a vertex (its neighbors, when undirected), read-only.</summary>
    public IReadOnlyList<int> InNeighbors(int vertex)
    {
        this.CheckVertex(vertex);
        return ReadOnlyRun(_inNeighbors, _inStart, vertex);
    }

    /// <summary>Whether the arc <c>u→v</c> exists, the edge <c>u–v</c> in an undirected graph.</summary>
    public bool HasArc(int u, int v) => this.ContainsArc(u, v);

    public AttractionPath AttractionPath(int beacon, int vertex)
    {
        this.CheckVertex(beacon);
        this.CheckVertex(vertex);
        return Attraction.Path(this, beacon, vertex);
    }

    public AttractionTree AttractionTree(int beacon, int vertex, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        this.CheckVertex(vertex);
        return Attraction.Tree(this, beacon, vertex, parallel);
    }

    public AttractionTree AttractionBeaconTree(int beacon, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        return Attraction.BeaconTree(this, beacon, parallel);
    }

    public AttractionForest AttractionForest(int beacon, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        return Attraction.Forest(this, beacon, parallel);
    }

    public ComponentTable Components() => _components;

    public IReadOnlyList<int> Kernel(ParallelOptions? parallel) => Kernels.Kernel(this, parallel);

    public bool IsInKernel(int beacon, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        return Kernels.IsInKernel(this, beacon, parallel);
    }

    public IReadOnlyList<int> ComponentKernel(int vertex, ParallelOptions? parallel)
    {
        this.CheckVertex(vertex);
        return Kernels.ComponentKernel(this, vertex, parallel);
    }

    public bool IsInComponentKernel(int beacon, ParallelOptions? parallel)
    {
        this.CheckVertex(beacon);
        return Kernels.IsInComponentKernel(this, beacon, parallel);
    }

    public Cover MinimumCover(TimeSpan? timeLimit, ParallelOptions? parallel) =>
        Covers.MinimumCover(this, timeLimit, parallel);

    public Cover GreedyCover(TimeSpan? timeLimit, ParallelOptions? parallel) =>
        Covers.GreedyCover(this, timeLimit, parallel);

    public ReadOnlyMemory<int> VerticesByOutDegree() => _verticesByOutDegree;

    public ComponentTable KeptComponents => _components;

    public ReadOnlySpan<int> OutNeighborSpan(int vertex) =>
        _outNeighbors.AsSpan(_outStart[vertex], _outStart[vertex + 1] - _outStart[vertex]);

    public ReadOnlySpan<int> InNeighborSpan(int vertex) =>
        _inNeighbors.AsSpan(_inStart[vertex], _inStart[vertex + 1] - _inStart[vertex]);

    public ReadOnlySpan<Int128> ScaledCoordinates(int vertex) => _coords.AsSpan(vertex * Dimension, Dimension);

    /// <summary>The run of <paramref name="vertex"/> in compressed sparse row form, read-only (no copy).</summary>
    private static ReadOnlyCollection<int> ReadOnlyRun(int[] neighbors, int[] start, int vertex) =>
        new(new ArraySegment<int>(neighbors, start[vertex], start[vertex + 1] - start[vertex]));

    /// <summary>
    /// The out-neighbors of every vertex of <paramref name="source"/> (its in-neighbors when
    /// <paramref name="incoming"/>), in compressed sparse row form: the offset where each
    /// vertex's run starts, then their total; and the runs, back to back.
    /// </summary>
    private static (int[] Start, int[] Neighbors) Compress(IGraphView source, bool incoming)
    {
        var n = source.VertexCount;
        var start = new int[n + 1];
        for (var v = 0; v < n; v++)
        {
            start[v + 1] = start[v] + Run(v).Length;
        }

        var neighbors = new int[start[n]];
        for (var v = 0; v < n; v++)
        {
            Run(v).CopyTo(neighbors.AsSpan(start[v]));
        }

        return (start, neighbors);

        ReadOnlySpan<int> Run(int v) => incoming ? source.InNeighborSpan(v) : source.OutNeighborSpan(v);
    }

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
