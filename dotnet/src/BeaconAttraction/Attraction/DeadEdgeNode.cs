using System.Text;

namespace BeaconAttraction;

/// <summary>
/// An end: the object stops inside an edge, at a dead point (MODEL.md §5, P3). The edge has
/// the smaller vertex id first; in a path, the vertex that follows this node is the one the
/// object left.
/// </summary>
/// <param name="Edge">The edge, smaller id first.</param>
/// <param name="Point">The dead point, rounded to the nearest <see cref="decimal"/>.</param>
public sealed record DeadEdgeNode(Edge Edge, IReadOnlyList<decimal> Point) : AttractionNode
{
    /// <summary>Equal when the edges are equal and the points are equal coordinate by coordinate.</summary>
    public bool Equals(DeadEdgeNode? other) =>
        other is not null && Edge == other.Edge && Point.SequenceEqual(other.Point);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Edge);
        foreach (var x in Point)
        {
            hash.Add(x);
        }

        return hash.ToHashCode();
    }

    /// <summary>Prints the point's coordinates, not the list type.</summary>
    protected override bool PrintMembers(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append("Edge = ").Append(Edge).Append(", Point = [").AppendJoin(", ", Point).Append(']');
        return true;
    }
}
