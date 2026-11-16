using System.Collections.ObjectModel;

namespace BeaconAttraction;

/// <summary>A result of an attraction query for one beacon.</summary>
public abstract class AttractionResult
{
    private protected AttractionResult(int beacon) => Beacon = beacon;

    /// <summary>The beacon.</summary>
    public int Beacon { get; }
}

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

/// <summary>
/// The vertices with the same end, rooted at that end (MODEL.md §6). Read from the root:
/// <see cref="Children"/> goes away from the end, <see cref="Parent"/> toward it.
/// </summary>
public sealed class AttractionTree : AttractionResult
{
    private static readonly ReadOnlyCollection<VertexNode> _none = Array.AsReadOnly(Array.Empty<VertexNode>());

    private readonly AttractionLinks _links;
    private readonly int _index;
    private readonly int _rootVertex;      // -1 when the root is a dead edge
    private readonly int[] _tops;          // the children of a dead-edge root

    internal AttractionTree(int beacon, AttractionNode root, int count, AttractionLinks links, int index, int[] tops)
        : base(beacon)
    {
        Root = root;
        Count = count;
        _links = links;
        _index = index;
        _rootVertex = root is VertexNode v ? v.Vertex : -1;
        _tops = tops;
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
            var queue = new Queue<int>(_rootVertex >= 0 ? [_rootVertex] : _tops);
            while (queue.TryDequeue(out var v))
            {
                yield return v;
                foreach (var c in _links.Children[v])
                {
                    queue.Enqueue(c);
                }
            }
        }
    }

    /// <summary>The children of a node of this tree, in ascending id.</summary>
    /// <exception cref="ArgumentException">The node is not in this tree.</exception>
    public IReadOnlyList<VertexNode> Children(AttractionNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        int[] children;
        if (node is VertexNode v)
        {
            RequireMember(v.Vertex, nameof(node));
            children = _links.Children[v.Vertex];
        }
        else if (node.Equals(Root))
        {
            children = _tops;
        }
        else
        {
            throw new ArgumentException("The node is not in this tree.", nameof(node));
        }

        return children.Length == 0 ? _none : Array.AsReadOnly(Array.ConvertAll(children, c => new VertexNode(c)));
    }

    /// <summary>The parent of a vertex of this tree (toward the root), or <see langword="null"/> for the root.</summary>
    /// <exception cref="ArgumentException">The vertex is not in this tree.</exception>
    public AttractionNode? Parent(VertexNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        RequireMember(node.Vertex, nameof(node));
        if (node.Vertex == _rootVertex)
        {
            return null;
        }

        var parent = _links.Parent[node.Vertex];
        return parent < 0 || parent == _rootVertex ? Root : new VertexNode(parent);
    }

    private void RequireMember(int vertex, string name)
    {
        if (vertex < 0 || vertex >= _links.TreeOf.Length || _links.TreeOf[vertex] != _index)
        {
            throw new ArgumentException($"Vertex {vertex} is not in this tree.", name);
        }
    }
}

/// <summary>Every vertex in exactly one attraction tree (MODEL.md §6).</summary>
public sealed class AttractionForest : AttractionResult
{
    internal AttractionForest(int beacon, AttractionTree[] trees)
        : base(beacon)
    {
        Trees = Array.AsReadOnly(trees);
    }

    /// <summary>One tree per end: the beacon's tree first, then by smallest vertex id.</summary>
    public IReadOnlyList<AttractionTree> Trees { get; }

    /// <summary>The beacon's tree: <c>Trees[0]</c>.</summary>
    public AttractionTree AttractedTree => Trees[0];
}

/// <summary>The links of the trees of one query, shared by those trees (not by the graph).</summary>
internal sealed class AttractionLinks(int vertexCount)
{
    /// <summary>The tree of each vertex, or -1 when it is in no built tree.</summary>
    public int[] TreeOf { get; } = Enumerable.Repeat(-1, vertexCount).ToArray();

    /// <summary>The parent vertex, or -1 when the parent is the root node itself or the vertex is the root.</summary>
    public int[] Parent { get; } = Enumerable.Repeat(-1, vertexCount).ToArray();

    /// <summary>The children of each vertex, ascending.</summary>
    public int[][] Children { get; } = Enumerable.Repeat(Array.Empty<int>(), vertexCount).ToArray();
}
