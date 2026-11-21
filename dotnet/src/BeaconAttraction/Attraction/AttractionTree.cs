namespace BeaconAttraction;

/// <summary>
/// The vertices with the same end (MODEL.md §6), each with its next vertex: the tree is read
/// from any vertex up to its end. For a top-down walk, group the vertices by their next
/// vertex: <c>tree.Vertices.Zip(tree.Nexts).ToLookup(p =&gt; p.Second, p =&gt; p.First)</c> gives
/// each vertex's children, and the vertices directly under the end under key <c>-1</c>.
/// </summary>
public sealed class AttractionTree : AttractionResult
{
    private readonly int[] _vertices;
    private readonly int[] _nexts;

    /// <param name="beacon">The beacon.</param>
    /// <param name="end">The tree's end.</param>
    /// <param name="vertices">The tree's vertices, ascending.</param>
    /// <param name="nexts">The next vertex of each, aligned with <paramref name="vertices"/>.</param>
    internal AttractionTree(int beacon, AttractionEnd end, int[] vertices, int[] nexts)
        : base(beacon)
    {
        End = end;
        _vertices = vertices;
        _nexts = nexts;
        Vertices = Array.AsReadOnly(vertices);
        Nexts = Array.AsReadOnly(nexts);
    }

    /// <summary>The end every vertex of the tree reaches: the root.</summary>
    public AttractionEnd End { get; }

    /// <summary>The vertices of the tree, in ascending id.</summary>
    public IReadOnlyList<int> Vertices { get; }

    /// <summary>
    /// The next vertex of each vertex, by position: <c>Nexts[i]</c> is where <c>Vertices[i]</c>
    /// moves, or <c>-1</c> where its path ends (at the end's vertex, or into the dead point).
    /// </summary>
    public IReadOnlyList<int> Nexts { get; }

    /// <summary>Whether <paramref name="vertex"/> is in the tree. A binary search, <c>O(log k)</c>.</summary>
    public bool Contains(int vertex) => Array.BinarySearch(_vertices, vertex) >= 0;

    /// <summary>
    /// The next vertex of <paramref name="vertex"/>, which must be in the tree, or <c>-1</c>
    /// where its path ends. A binary search, <c>O(log k)</c>.
    /// </summary>
    public int Next(int vertex)
    {
        var i = Array.BinarySearch(_vertices, vertex);
        if (i < 0)
        {
            throw new ArgumentException($"Vertex {vertex} is not in the tree.", nameof(vertex));
        }

        return _nexts[i];
    }
}
