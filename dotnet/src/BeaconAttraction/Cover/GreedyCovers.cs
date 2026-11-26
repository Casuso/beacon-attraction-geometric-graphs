using BeaconAttraction.Parallelism;

namespace BeaconAttraction;

/// <summary>
/// A greedy cover of the graph (MODEL.md §6, "Cover"; §9, "Greedy cover algorithm"), for
/// graphs too large for <see cref="MinimumCovers"/>: the greedy covers of its components, put
/// together. Each component computes only some of its beacon trees, chosen as it goes, so its
/// cost follows the trees computed rather than the square of its size.
/// </summary>
/// <remarks>
/// Each component is a set cover in its own numbering (vertex <c>component[i]</c> is
/// <c>i</c>), covered by <see cref="GreedySetCover"/>:
/// <list type="bullet">
/// <item>set <c>i</c> is the attracted set of vertex <c>i</c>, one beacon tree computed when the
/// greedy asks for it, and element <c>i</c> is that vertex;</item>
/// <item>the seeds are the vertices by out-degree, fewest first;</item>
/// <item>the sets known to cover a vertex are those of the vertex itself and of its
/// out-neighbors, which attract it (MODEL.md §6, result 8).</item>
/// </list>
/// </remarks>
internal static class GreedyCovers
{
    /// <summary>The greedy cover, with its lower bound.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="parallel">
    /// With these options, the components are covered in parallel, and within each one the trees
    /// of each round; the thread limit holds for all of them together. The token cancels any
    /// stage.
    /// </param>
    public static Cover GreedyCover(IGraphView graph, ParallelOptions? parallel)
    {
        var shared = ParallelLoop.WithSharedLimit(parallel);   // the loops below nest

        // Each component writes only its own cover. Their costs differ a lot, from an isolated
        // vertex to one that needs many rounds, so the loop goes parallel from two.
        var components = graph.Components().ToArray();
        var covers = new Cover[components.Length];
        ParallelLoop.For(
            components.Length,
            shared,
            i => covers[i] = ComponentCover(graph, components[i], shared),
            minParallelCount: 2);

        var beacons = covers.SelectMany(cover => cover.Beacons);
        var lowerBound = covers.Sum(cover => cover.LowerBound);
        return new Cover(beacons, lowerBound);
    }

    /// <summary>The cover of one component, given by its vertices, ascending.</summary>
    private static Cover ComponentCover(IGraphView graph, int[] component, ParallelOptions? parallel)
    {
        var token = parallel?.CancellationToken ?? CancellationToken.None;
        var seeds = Seeds(graph, component);
        var greedy = new GreedySetCover(
            component.Length,
            seeds,
            i => KnownAttractors(graph, component, i),
            sets => AttractedSets(graph, component, sets, parallel),
            token);
        var cover = greedy.Run();

        // Set i of the set cover is the attracted set of vertex component[i].
        var beacons = cover.Select(i => component[i]);
        return new Cover(beacons, LowerBound(graph, component));
    }

    /// <summary>
    /// The component's vertices, as indices, fewest out-neighbors first (MODEL.md §9, step 1).
    /// The sort is stable, so ties keep the ascending indices, which are the ascending ids.
    /// </summary>
    private static int[] Seeds(IGraphView graph, int[] component) =>
        [.. Enumerable.Range(0, component.Length).OrderBy(i => graph.OutNeighborSpan(component[i]).Length)];

    /// <summary>
    /// The beacons known to attract the component's vertex <c>component[i]</c>, as indices:
    /// itself and its out-neighbors (MODEL.md §6, result 8).
    /// </summary>
    private static List<int> KnownAttractors(IGraphView graph, int[] component, int i)
    {
        var attractors = new List<int> { i };
        foreach (var w in graph.OutNeighborSpan(component[i]))
        {
            attractors.Add(Array.BinarySearch(component, w));   // w's index: an arc stays within the component
        }

        return attractors;
    }

    /// <summary>
    /// The attracted set of each of <paramref name="beacons"/> (indices of the component), as
    /// ascending indices: one beacon tree each, in parallel when asked. A round asks for about
    /// twenty trees (its seed, the seed's out-neighbors and the random draws, less those
    /// computed before), fewer than the kernel loop's threshold. Each is a whole tree, so the
    /// loop goes parallel from two.
    /// </summary>
    private static int[][] AttractedSets(IGraphView graph, int[] component, int[] beacons, ParallelOptions? parallel)
    {
        var attracted = new int[beacons.Length][];
        ParallelLoop.For(
            beacons.Length,
            parallel,
            i =>
            {
                var beacon = component[beacons[i]];
                var tree = Attraction.BeaconTree(graph, beacon, parallel: null);
                var set = new int[tree.Vertices.Count];
                for (var j = 0; j < set.Length; j++)
                {
                    set[j] = Array.BinarySearch(component, tree.Vertices[j]);   // the vertex's index in the component
                }

                attracted[i] = set;
            },
            minParallelCount: 2);
        return attracted;
    }

    /// <summary>
    /// No cover of the component has fewer beacons than this: one, or its vertices that no arc
    /// leaves, if more. Such a vertex is attracted only by itself (MODEL.md §9, step 5).
    /// </summary>
    private static int LowerBound(IGraphView graph, int[] component)
    {
        var sinks = component.Count(v => graph.OutNeighborSpan(v).Length == 0);
        return Math.Max(1, sinks);
    }
}
