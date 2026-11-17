namespace BeaconAttraction;

/// <summary>
/// A node of an attraction path or tree (MODEL.md §6), linked to its parent (toward the root,
/// the end) and to its children (away from it). The roots (ends) are <see cref="BeaconNode"/>,
/// <see cref="DeadVertexNode"/> and <see cref="DeadEdgeNode"/>; every other node is a plain
/// <see cref="VertexNode"/>. In a tree, a node's children are complete; in a path, each node
/// has at most one child, the next node toward the starting vertex. Nodes are compared by
/// reference.
/// </summary>
public abstract class AttractionNode
{
    private List<VertexNode>? _children;

    private protected AttractionNode()
    {
    }

    /// <summary>The parent, toward the root; <see langword="null"/> for the root.</summary>
    public AttractionNode? Parent { get; private set; }

    /// <summary>The children, away from the root, in ascending vertex id.</summary>
    public IReadOnlyList<VertexNode> Children => _children ?? [];

    /// <summary>Links <paramref name="child"/> under this node.</summary>
    internal void AddChild(VertexNode child)
    {
        (_children ??= []).Add(child);
        child.Parent = this;
    }

    /// <summary>Puts the children in ascending vertex id.</summary>
    internal void SortChildren() => _children?.Sort((a, b) => a.Vertex.CompareTo(b.Vertex));
}
