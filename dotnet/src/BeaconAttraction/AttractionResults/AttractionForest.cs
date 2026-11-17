namespace BeaconAttraction;

/// <summary>Every vertex in exactly one attraction tree (MODEL.md §6).</summary>
public sealed class AttractionForest : AttractionResult
{
    internal AttractionForest(int beacon, AttractionTree[] trees)
        : base(beacon)
    {
        Trees = Array.AsReadOnly(trees);
    }

    /// <summary>One tree per end: the beacon's tree first; the others in no specified order.</summary>
    public IReadOnlyList<AttractionTree> Trees { get; }

    /// <summary>The beacon's tree: <c>Trees[0]</c>.</summary>
    public AttractionTree AttractedTree => Trees[0];
}
