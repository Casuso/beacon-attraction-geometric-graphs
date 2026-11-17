namespace BeaconAttraction;

/// <summary>
/// Where an object starting at a vertex ends up, read from the root like a branch of its
/// attraction tree (MODEL.md §6): a chain of linked nodes from the end to the vertex, each
/// with at most one child.
/// </summary>
public sealed class AttractionPath : AttractionResult
{
    internal AttractionPath(int beacon, AttractionNode root)
        : base(beacon) => Root = root;

    /// <summary>The end: the first node of the chain.</summary>
    public AttractionNode Root { get; }

    /// <summary>The chain, walked from <see cref="Root"/> through each node's only child to the starting vertex.</summary>
    public IEnumerable<AttractionNode> Nodes
    {
        get
        {
            for (AttractionNode? node = Root; node is not null; node = node.Children.Count > 0 ? node.Children[0] : null)
            {
                yield return node;
            }
        }
    }
}
