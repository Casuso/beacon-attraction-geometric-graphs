using BeaconAttraction.Numerics;

namespace BeaconAttraction;

/// <summary>What the attraction algorithms read from a graph (mutable or frozen).</summary>
internal interface IGraphView
{
    int Dimension { get; }

    int VertexCount { get; }

    Precision Precision { get; }

    /// <summary>The arithmetic for a query: from the coordinate differences (MODEL.md §8.2).</summary>
    ArithmeticPath QueryArithmetic { get; }

    /// <summary>The scaled coordinates of a vertex (no copy).</summary>
    ReadOnlySpan<Int128> Position(int vertex);

    /// <summary>The neighbors of a vertex (no copy).</summary>
    ReadOnlySpan<int> NeighborSpan(int vertex);
}
