using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Validation (MODEL.md §2, "Validation") on a side × side king's grid at whole coordinates,
/// each point joined to its 8 neighbors, so no point lies inside an edge. The grid is built
/// with the vertices first, or grown vertex by vertex (each joined to its earlier neighbors),
/// and its center vertex is moved off the grid and back. Uses only the public API, so the
/// same file runs on any version of the library.
/// </summary>
[MemoryDiagnoser]
public class ValidationBenchmarks
{
    // A point's neighbors that come before it in row-major order: left, and the three above.
    private static readonly (int Column, int Row)[] _earlierNeighbors = [(-1, 0), (-1, -1), (0, -1), (1, -1)];

    private GeometricGraph _graph = null!;
    private int _center;

    [Params(30, 100)]
    public int Side { get; set; }

    [GlobalSetup(Target = nameof(MoveCenterAndBack))]
    public void SetupMove()
    {
        _graph = VerticesFirst(Side);
        _center = Id(Side / 2, Side / 2, Side);
    }

    [Benchmark]
    public int BuildVerticesFirst() => VerticesFirst(Side).EdgeCount;

    [Benchmark]
    public int BuildGrown() => Grown(Side).EdgeCount;

    /// <summary>Two moves: the center vertex off the grid, to (c + 0.3, c + 0.1), and back.</summary>
    [Benchmark]
    public int MoveCenterAndBack()
    {
        var c = Side / 2;
        _graph.MoveVertex(_center, c + 0.3m, c + 0.1m);
        _graph.MoveVertex(_center, c, c);
        return _graph.VertexCount;
    }

    private static GeometricGraph VerticesFirst(int side)
    {
        var g = new GeometricGraph(dimension: 2, decimals: 1);
        for (var row = 0; row < side; row++)
        {
            for (var column = 0; column < side; column++)
            {
                g.AddVertex(column, row);
            }
        }

        for (var row = 0; row < side; row++)
        {
            for (var column = 0; column < side; column++)
            {
                AddEdgesToEarlierNeighbors(g, column, row, side);
            }
        }

        return g;
    }

    private static GeometricGraph Grown(int side)
    {
        var g = new GeometricGraph(dimension: 2, decimals: 1);
        for (var row = 0; row < side; row++)
        {
            for (var column = 0; column < side; column++)
            {
                g.AddVertex(column, row);
                AddEdgesToEarlierNeighbors(g, column, row, side);
            }
        }

        return g;
    }

    private static void AddEdgesToEarlierNeighbors(GeometricGraph g, int column, int row, int side)
    {
        foreach (var (columnOffset, rowOffset) in _earlierNeighbors)
        {
            var neighborColumn = column + columnOffset;
            var neighborRow = row + rowOffset;
            if (neighborColumn >= 0 && neighborColumn < side && neighborRow >= 0)
            {
                g.AddEdge(Id(column, row, side), Id(neighborColumn, neighborRow, side));
            }
        }
    }

    private static int Id(int column, int row, int side) => (row * side) + column;
}
