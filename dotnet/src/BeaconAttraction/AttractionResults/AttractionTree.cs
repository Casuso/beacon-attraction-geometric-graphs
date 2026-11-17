namespace BeaconAttraction;

/// <summary>
/// The vertices with the same end, rooted at that end (MODEL.md §6). Navigate from
/// <see cref="Root"/> with <see cref="AttractionNode.Children"/>, and back with
/// <see cref="AttractionNode.Parent"/>.
/// </summary>
public sealed class AttractionTree : AttractionResult
{
    internal AttractionTree(int beacon, AttractionNode root)
        : base(beacon)
    {
        Root = root;
        VertexCount = Nodes.Count(n => n is VertexNode);
    }

    /// <summary>The end: a <see cref="BeaconNode"/>, <see cref="DeadVertexNode"/> or <see cref="DeadEdgeNode"/>.</summary>
    public AttractionNode Root { get; }

    /// <summary>
    /// The number of vertices in the tree (a <see cref="DeadEdgeNode"/> root is not a vertex).
    /// </summary>
    public int VertexCount { get; }

    /// <summary>
    /// Every node, breadth-first from <see cref="Root"/> (included), children in ascending id.
    /// For the vertex ids: <c>Nodes.OfType&lt;VertexNode&gt;().Select(n =&gt; n.Vertex)</c>.
    /// </summary>
    public IEnumerable<AttractionNode> Nodes
    {
        get
        {
            var queue = new Queue<AttractionNode>([Root]);
            while (queue.TryDequeue(out var node))
            {
                yield return node;
                foreach (var child in node.Children)
                {
                    queue.Enqueue(child);
                }
            }
        }
    }
}
