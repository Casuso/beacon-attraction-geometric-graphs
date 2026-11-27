namespace BeaconAttraction;

/// <summary>
/// A set of beacons that together attract every vertex of the graph (MODEL.md §6, "Cover"),
/// with a proven lower bound on the size of a minimum cover. Both
/// <see cref="IAttractionGraph.MinimumCover"/> and <see cref="IAttractionGraph.GreedyCover"/>
/// return one. <c>MinimumCover</c> without a time limit always returns a minimum cover.
/// </summary>
public sealed class Cover
{
    /// <param name="beacons">The beacons, in any order.</param>
    /// <param name="lowerBound">No cover has fewer beacons.</param>
    internal Cover(IEnumerable<int> beacons, int lowerBound)
    {
        Beacons = Array.AsReadOnly(beacons.Order().ToArray());
        LowerBound = lowerBound;
    }

    /// <summary>The beacons, ascending. Every vertex is attracted by at least one of them.</summary>
    public IReadOnlyList<int> Beacons { get; }

    /// <summary>
    /// No cover has fewer beacons than this. It is the number of <see cref="Beacons"/> when the
    /// cover is proven minimum.
    /// </summary>
    public int LowerBound { get; }

    /// <summary>
    /// Whether the cover is proven minimum: it has <see cref="LowerBound"/> beacons. Always so
    /// for <see cref="IAttractionGraph.MinimumCover"/> without a time limit; for a greedy cover,
    /// when its large components have one or two beacons each.
    /// </summary>
    public bool IsOptimal => Beacons.Count == LowerBound;
}
