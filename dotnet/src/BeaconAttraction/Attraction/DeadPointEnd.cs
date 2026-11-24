using System.Globalization;

namespace BeaconAttraction;

/// <summary>
/// The object stops inside a segment, at a dead point (MODEL.md §5, P3). A dead point is
/// identified by its segment, so two are equal when their segments are. In a directed graph,
/// the two arcs of a segment share its dead point.
/// </summary>
/// <param name="Segment">The segment.</param>
/// <param name="Point">The dead point, rounded to the nearest <see cref="decimal"/>.</param>
public sealed record DeadPointEnd(Segment Segment, IReadOnlyList<decimal> Point) : AttractionEnd
{
    /// <inheritdoc/>
    public bool Equals(DeadPointEnd? other) => other is not null && Segment == other.Segment;

    /// <inheritdoc/>
    public override int GetHashCode() => Segment.GetHashCode();

    /// <inheritdoc/>
    public override string ToString() =>
        $"DeadPointEnd {{ Segment = {{{Segment.U}, {Segment.V}}}, Point = [{string.Join(", ", Point.Select(x => x.ToString(CultureInfo.InvariantCulture)))}] }}";
}
