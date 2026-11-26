namespace BeaconAttraction;

/// <summary>
/// A set of beacons that together attract every vertex of the graph (MODEL.md §6, "Cover"),
/// with a proven lower bound on the size of a minimum cover. Without a time limit the cover
/// is always minimum.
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
    /// cover is minimum.
    /// </summary>
    public int LowerBound { get; }

    /// <summary>
    /// Whether the cover is proven minimum: it has <see cref="LowerBound"/> beacons. Always so
    /// when the search had no time limit.
    /// </summary>
    public bool IsOptimal => Beacons.Count == LowerBound;
}
