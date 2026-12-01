namespace BeaconAttraction;

/// <summary>
/// What every geometric graph offers, undirected (<see cref="IGeometricGraph"/>) or directed
/// (<see cref="IDirectedGeometricGraph"/>), mutable or frozen: its vertices, and the attraction
/// and kernel queries. Vertices are identified by their ids <c>0, 1, 2, …</c>.
/// </summary>
/// <remarks>
/// An object moves only along its vertex's edges, or along the arcs that leave it in a
/// directed graph. A component is a connected component; in a directed graph, a weakly
/// connected one (its vertices are connected when the arcs are taken either way).
/// </remarks>
public interface IAttractionGraph
{
    /// <summary>The dimension of every vertex position.</summary>
    int Dimension { get; }

    /// <summary>The fixed number of decimals <c>k</c> of every coordinate.</summary>
    int Decimals { get; }

    /// <summary>The number of vertices.</summary>
    int VertexCount { get; }

    /// <summary>The coordinates of a vertex, in original units.</summary>
    IReadOnlyList<decimal> Coordinates(int vertex);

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
    /// The components of the graph (MODEL.md §6), weakly connected in a directed graph: numbered
    /// from 0 in the order of their smallest vertex, each with its vertices ascending. A frozen
    /// graph gives the table it keeps, in <c>O(1)</c>; a mutable graph finds them on each call,
    /// in <c>O(V + E)</c>, and later changes leave its table as it was.
    /// </summary>
    ComponentTable Components();

    /// <summary>
    /// The vertex kernel of the graph (MODEL.md §6): the vertices that attract every vertex, ascending.
    /// Empty when no vertex can be reached from every vertex, as when the graph is disconnected.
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
    /// The vertex kernel of the component containing <paramref name="vertex"/> (MODEL.md §6):
    /// the vertices of that component that attract all of it, ascending.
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

    /// <summary>
    /// A minimum cover (MODEL.md §6, "Cover"): the fewest beacons that together attract every
    /// vertex, ascending. Finding one is NP-hard, so this is meant for small graphs: it computes
    /// the attracted set of every vertex of each component without a kernel vertex (quadratic in
    /// the component's size), then searches. Large graphs need <see cref="GreedyCover"/>.
    /// </summary>
    /// <param name="timeLimit">
    /// <see langword="null"/> (the default) searches until the cover is proven minimum. With a
    /// limit, the search stops once that much time has passed since the call began and returns
    /// the best cover found, with a lower bound; <see cref="BeaconAttraction.Cover.IsOptimal"/>
    /// tells whether it is minimum. The attracted sets are always computed in full first, so a
    /// call can take longer than the limit. <see cref="TimeSpan.Zero"/> skips the search.
    /// </param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options cover the components in
    /// parallel, and compute each one's attracted sets in parallel; the thread limit holds for the
    /// whole call. The reductions and each part's search are sequential. The cover is the same
    /// either way, when the search has no time limit.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeLimit"/> is negative.</exception>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    Cover MinimumCover(TimeSpan? timeLimit = null, ParallelOptions? parallel = null);

    /// <summary>
    /// A greedy cover (MODEL.md §9, "Greedy cover algorithm"): beacons that together attract
    /// every vertex, ascending, for graphs too large for <see cref="MinimumCover"/>. A component
    /// of at most 256 vertices gets a minimum cover, as from <see cref="MinimumCover"/>. A larger
    /// one with a kernel vertex gets its smallest one; any other, a greedy over a pool of beacon
    /// trees, computed as it goes, that then loses its redundant beacons and swaps two or more
    /// of them for one tree of the pool. Its cost follows the trees computed, typically linear
    /// in the graph's size. A large component's cover is usually larger than a minimum one, and
    /// its share of <see cref="BeaconAttraction.Cover.LowerBound"/> is weak: two, or its
    /// vertices that no arc leaves if more.
    /// </summary>
    /// <param name="timeLimit">
    /// <see langword="null"/> (the default) searches each small component until its cover is
    /// proven minimum. With a limit, those searches stop once that much time has passed since
    /// the call began, and keep the best covers found; the greedy on the larger components
    /// always runs in full, so a call can take longer than the limit.
    /// </param>
    /// <param name="parallel">
    /// <see langword="null"/> (the default) runs sequentially. Options cover the components in
    /// parallel, and compute the trees of each round, or each small component's attracted
    /// sets, in parallel; the thread limit holds for the whole call. The cover is the same
    /// either way, when there is no time limit.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeLimit"/> is negative.</exception>
    /// <exception cref="OperationCanceledException">The token in <paramref name="parallel"/> was cancelled.</exception>
    Cover GreedyCover(TimeSpan? timeLimit = null, ParallelOptions? parallel = null);
}
