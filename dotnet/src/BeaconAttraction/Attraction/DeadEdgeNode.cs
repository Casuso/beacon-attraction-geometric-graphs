namespace BeaconAttraction;

/// <summary>
/// An end: the object stops inside an edge, at a dead point (MODEL.md §5, P3). The edge has
/// the smaller vertex id first; its children are the endpoints that slide into it (in a
/// path, the one the object left).
/// </summary>
public sealed class DeadEdgeNode : AttractionNode
{
    internal DeadEdgeNode(Edge edge, IReadOnlyList<decimal> point)
    {
        Edge = edge;
        Point = point;
    }

    /// <summary>The edge, smaller id first.</summary>
    public Edge Edge { get; }

    /// <summary>The dead point, rounded to the nearest <see cref="decimal"/>.</summary>
    public IReadOnlyList<decimal> Point { get; }

    /// <inheritdoc/>
    public override string ToString() => $"DeadEdgeNode({{{Edge.U},{Edge.V}}}, [{string.Join(", ", Point)}])";
}
