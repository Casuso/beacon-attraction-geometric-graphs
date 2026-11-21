namespace BeaconAttraction;

/// <summary>
/// Every vertex's next vertex and end (MODEL.md §6): the attraction trees of one beacon,
/// covering every vertex once. The forest stores no trees; <see cref="BuildTree"/> builds one.
/// </summary>
public sealed class AttractionForest : AttractionResult
{
    private readonly AttractionEnd[] _ends;
    private readonly int[] _endIndex;
    private readonly int[] _nexts;

    /// <param name="beacon">The beacon.</param>
    /// <param name="ends">The ends, the beacon's first, then by their tree's smallest vertex.</param>
    /// <param name="endIndex">By vertex id: the index of the vertex's end in <paramref name="ends"/>.</param>
    /// <param name="nexts">By vertex id: the vertex it moves to, or -1.</param>
    internal AttractionForest(int beacon, AttractionEnd[] ends, int[] endIndex, int[] nexts)
        : base(beacon)
    {
        _ends = ends;
        _endIndex = endIndex;
        _nexts = nexts;
        Ends = Array.AsReadOnly(ends);
        Nexts = Array.AsReadOnly(nexts);
    }

    /// <summary>
    /// One end per tree: the beacon's first, then the others in the order of their tree's
    /// smallest vertex.
    /// </summary>
    public IReadOnlyList<AttractionEnd> Ends { get; }

    /// <summary>
    /// By vertex id: the vertex each one moves to, or <c>-1</c> where its path ends (at the
    /// end's vertex, or into the dead point).
    /// </summary>
    public IReadOnlyList<int> Nexts { get; }

    /// <summary>Where the path of <paramref name="vertex"/> ends, <c>O(1)</c>.</summary>
    public AttractionEnd EndOf(int vertex)
    {
        CheckVertex(vertex);
        return _ends[_endIndex[vertex]];
    }

    /// <summary>
    /// Builds the tree that contains <paramref name="vertex"/>, from the forest's arrays: a new
    /// tree on each call, <c>O(V)</c>. Keep the result if you need it more than once.
    /// </summary>
    public AttractionTree BuildTree(int vertex)
    {
        CheckVertex(vertex);
        var end = _endIndex[vertex];
        var vertices = new List<int>();
        var nexts = new List<int>();
        for (var u = 0; u < _nexts.Length; u++)   // ascending, so the tree's vertices come out sorted
        {
            if (_endIndex[u] == end)
            {
                vertices.Add(u);
                nexts.Add(_nexts[u]);
            }
        }

        return new AttractionTree(Beacon, _ends[end], [.. vertices], [.. nexts]);
    }

    private void CheckVertex(int vertex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(vertex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(vertex, _nexts.Length);
    }
}
