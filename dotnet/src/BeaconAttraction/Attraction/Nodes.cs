using System.Text;

namespace BeaconAttraction;

/// <summary>Why an object stops at a vertex (MODEL.md §4).</summary>
public enum StuckReason
{
    /// <summary>Two or more directions are equally steepest (R2).</summary>
    Tie,

    /// <summary>No direction decreases the distance to the beacon (R3).</summary>
    NoDescent,
}

/// <summary>
/// A node of an attraction path or tree (MODEL.md §6). A node is a value: it holds no links.
/// The roots (ends) are <see cref="BeaconNode"/>, <see cref="DeadVertexNode"/> and
/// <see cref="DeadEdgeNode"/>; every other node is a plain <see cref="VertexNode"/>.
/// </summary>
public abstract record AttractionNode;

/// <summary>A vertex the object passes through.</summary>
/// <param name="Vertex">The vertex id.</param>
public record VertexNode(int Vertex) : AttractionNode;

/// <summary>An end: the object reaches the beacon. It is the root of the beacon's tree.</summary>
/// <param name="Vertex">The beacon's vertex id.</param>
public sealed record BeaconNode(int Vertex) : VertexNode(Vertex);

/// <summary>An end: the object stops at this vertex.</summary>
/// <param name="Vertex">The vertex where it stops.</param>
/// <param name="Reason">Why it stops.</param>
public sealed record DeadVertexNode(int Vertex, StuckReason Reason) : VertexNode(Vertex);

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
