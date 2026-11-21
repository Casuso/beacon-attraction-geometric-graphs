namespace BeaconAttraction;

/// <summary>
/// Read access to a geometric graph, shared by the mutable <see cref="GeometricGraph"/> and
/// its frozen copy. Vertices are identified by their ids <c>0, 1, 2, …</c>.
/// </summary>
public interface IGeometricGraph
{
    /// <summary>The dimension of every vertex position.</summary>
    int Dimension { get; }

    /// <summary>The fixed number of decimals <c>k</c> of every coordinate.</summary>
    int Decimals { get; }

    /// <summary>The number of vertices.</summary>
    int VertexCount { get; }

    /// <summary>The number of edges.</summary>
    int EdgeCount { get; }

    /// <summary>Every edge once, smaller vertex id first.</summary>
    IEnumerable<Edge> Edges { get; }

    /// <summary>The coordinates of a vertex, in original units.</summary>
    IReadOnlyList<decimal> Coordinates(int vertex);

    /// <summary>The neighbors of a vertex, in no particular order.</summary>
    IReadOnlyList<int> Neighbors(int vertex);

    /// <summary>Whether the edge <c>u–v</c> exists (in either order).</summary>
    bool HasEdge(int u, int v);

    /// <summary>
    /// Where an object starting at <paramref name="vertex"/> ends up under <paramref name="beacon"/>:
    /// the vertices it visits in travel order, and its end (MODEL.md §6). Computes only the
    /// steps along the path.
    /// </summary>
    AttractionPath AttractionPath(int beacon, int vertex);

    /// <summary>
    /// The attraction tree that <paramref name="vertex"/> belongs to under <paramref name="beacon"/>
    /// (MODEL.md §6): up to the vertex's end, then every vertex with that end. Computes the
    /// steps of that tree and its neighbors only.
    /// </summary>
    /// <param name="beacon">The beacon.</param>
    /// <param name="vertex">Any vertex of the tree.</param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options expand the tree's wide
    /// levels in parallel. The tree is the same either way.
    /// </param>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    AttractionTree AttractionTree(int beacon, int vertex, ParallelOptions? parallel = null);

    /// <summary>
    /// The vertices attracted by <paramref name="beacon"/>, as the tree whose end is the beacon
    /// (MODEL.md §6): its <see cref="AttractionTree.Vertices"/> are the attracted set. Computes
    /// the steps of that tree and its neighbors only.
    /// </summary>
    /// <param name="beacon">The beacon.</param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options expand the tree's wide
    /// levels in parallel. The tree is the same either way.
    /// </param>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    AttractionTree AttractionBeaconTree(int beacon, ParallelOptions? parallel = null);

    /// <summary>Every vertex in one attraction tree per end (MODEL.md §6). One steepest step per vertex.</summary>
    /// <param name="beacon">The beacon.</param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options compute the steps in
    /// parallel, when the graph is large enough to gain from it. The forest is the same either way.
    /// </param>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    AttractionForest AttractionForest(int beacon, ParallelOptions? parallel = null);

    /// <summary>
    /// The vertex kernel of the graph (MODEL.md §6): the vertices that attract every vertex, ascending.
    /// Empty when the graph is disconnected.
    /// </summary>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options test the candidates in
    /// parallel, when there are enough of them to gain from it. The result is the same either way.
    /// </param>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    IReadOnlyList<int> Kernel(ParallelOptions? parallel = null);

    /// <summary>Whether <paramref name="beacon"/> attracts every vertex of the graph.</summary>
    /// <param name="beacon">The candidate.</param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options test the witnesses in
    /// parallel once the candidate has passed the first ones. The answer is the same either way.
    /// </param>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    bool IsInKernel(int beacon, ParallelOptions? parallel = null);

    /// <summary>
    /// The vertex kernel of the connected component containing <paramref name="vertex"/>
    /// (MODEL.md §6): the vertices of that component that attract all of it, ascending.
    /// </summary>
    /// <param name="vertex">Any vertex of the component.</param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options test the candidates in
    /// parallel, when there are enough of them to gain from it. The result is the same either way.
    /// </param>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    IReadOnlyList<int> ComponentKernel(int vertex, ParallelOptions? parallel = null);

    /// <summary>Whether <paramref name="beacon"/> attracts every vertex of its own component.</summary>
    /// <param name="beacon">The candidate.</param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options test the witnesses in
    /// parallel once the candidate has passed the first ones. The answer is the same either way.
    /// </param>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    bool IsInComponentKernel(int beacon, ParallelOptions? parallel = null);
}
