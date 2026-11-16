namespace BeaconAttraction;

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
