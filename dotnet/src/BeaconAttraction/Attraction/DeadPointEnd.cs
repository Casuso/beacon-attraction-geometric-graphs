using System.Globalization;

namespace BeaconAttraction;

/// <summary>
/// The object stops inside an edge, at a dead point (MODEL.md §5, P3). A dead point is
/// identified by its edge, so two are equal when their edges are.
/// </summary>
/// <param name="Edge">The edge, smaller id first.</param>
/// <param name="Point">The dead point, rounded to the nearest <see cref="decimal"/>.</param>
public sealed record DeadPointEnd(Edge Edge, IReadOnlyList<decimal> Point) : AttractionEnd
{
    /// <inheritdoc/>
    public bool Equals(DeadPointEnd? other) => other is not null && Edge == other.Edge;

    /// <inheritdoc/>
    public override int GetHashCode() => Edge.GetHashCode();

    /// <inheritdoc/>
    public override string ToString() =>
        $"DeadPointEnd {{ Edge = {{{Edge.U}, {Edge.V}}}, Point = [{string.Join(", ", Point.Select(x => x.ToString(CultureInfo.InvariantCulture)))}] }}";
}
