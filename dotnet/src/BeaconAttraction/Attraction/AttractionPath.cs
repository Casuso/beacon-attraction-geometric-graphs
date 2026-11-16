namespace BeaconAttraction;

/// <summary>
/// Where an object starting at a vertex ends up, read from the root like a branch of its
/// attraction tree (MODEL.md §6): the end first, the vertex last.
/// </summary>
public sealed class AttractionPath : AttractionResult
{
    internal AttractionPath(int beacon, AttractionNode[] nodes)
        : base(beacon)
    {
        Nodes = Array.AsReadOnly(nodes);
    }

    /// <summary>The nodes, from the root (the end) to the starting vertex.</summary>
    public IReadOnlyList<AttractionNode> Nodes { get; }

    /// <summary>The end: <c>Nodes[0]</c>.</summary>
    public AttractionNode Root => Nodes[0];
}
