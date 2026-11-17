namespace BeaconAttraction;

/// <summary>
/// The vertices with the same end, rooted at that end (MODEL.md §6). Navigate from
/// <see cref="Root"/> with <see cref="AttractionNode.Children"/>, and back with
/// <see cref="AttractionNode.Parent"/>.
/// </summary>
public sealed class AttractionTree : AttractionResult
{
    internal AttractionTree(int beacon, AttractionNode root, int count)
        : base(beacon)
    {
        Root = root;
        Count = count;
    }

    /// <summary>The end: a <see cref="BeaconNode"/>, <see cref="DeadVertexNode"/> or <see cref="DeadEdgeNode"/>.</summary>
    public AttractionNode Root { get; }

    /// <summary>The number of vertices in the tree.</summary>
    public int Count { get; }

    /// <summary>The vertices, breadth-first from the root, children in ascending id.</summary>
    public IEnumerable<int> Vertices
    {
        get
        {
            var queue = new Queue<AttractionNode>([Root]);
            while (queue.TryDequeue(out var node))
            {
                if (node is VertexNode v)
                {
                    yield return v.Vertex;
                }

                foreach (var child in node.Children)
                {
                    queue.Enqueue(child);
                }
            }
        }
    }
}
