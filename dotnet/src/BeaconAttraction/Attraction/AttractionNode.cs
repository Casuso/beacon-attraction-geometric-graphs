using System.Collections.ObjectModel;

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
    private static readonly ReadOnlyCollection<VertexNode> _none = Array.AsReadOnly(Array.Empty<VertexNode>());

    private List<VertexNode>? _children;
    private ReadOnlyCollection<VertexNode>? _childrenView;

    private protected AttractionNode()
    {
    }

    /// <summary>The parent, toward the root; <see langword="null"/> for the root.</summary>
    public AttractionNode? Parent { get; private set; }

    /// <summary>The children, away from the root, in ascending vertex id.</summary>
    public IReadOnlyList<VertexNode> Children => _childrenView ?? _none;

    /// <summary>Links <paramref name="child"/> under this node (children must be added in ascending id).</summary>
    internal void AddChild(VertexNode child)
    {
        if (_children is null)
        {
            _children = [];
            _childrenView = _children.AsReadOnly();
        }

        _children.Add(child);
        ((AttractionNode)child).Parent = this;
    }

    /// <summary>Puts the children in ascending vertex id.</summary>
    internal void SortChildren() => _children?.Sort((a, b) => a.Vertex.CompareTo(b.Vertex));
}
