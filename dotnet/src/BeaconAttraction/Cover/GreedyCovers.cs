using System.Diagnostics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction;

/// <summary>
/// A greedy cover of the graph (MODEL.md §6, "Cover"; §9, "Greedy cover algorithm"), for
/// graphs too large for <see cref="MinimumCovers"/>: the greedy covers of its components, put
/// together. Each component computes only some of its beacon trees, chosen as it goes, so its
/// cost follows the trees computed rather than the square of its size.
/// </summary>
/// <remarks>
/// A component of at most <see cref="ExactUpTo"/> vertices gets the exact cover of
/// <see cref="MinimumCovers"/>, which tests its kernel first. A larger one with a kernel vertex
/// is covered by its smallest one, found by the same early-exit test. Any other component is a
/// set cover in its own numbering (vertex <c>component[i]</c> is <c>i</c>), covered by
/// <see cref="GreedySetCover"/>:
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
    /// <summary>
    /// The components of at most this many vertices get the exact cover (MODEL.md §9, step 1):
    /// at that size its tree per vertex costs at most 65,536 tree vertices and its sets 16 KB,
    /// a few times the greedy's trees, for a minimum cover.
    /// </summary>
    public const int ExactUpTo = 256;

    /// <summary>The greedy cover, with its lower bound.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="timeLimit">
    /// How long after the call began the small components' searches stop;
    /// <see langword="null"/> for no limit. The greedy on the larger components always runs in
    /// full.
    /// </param>
    /// <param name="parallel">
    /// With these options, the components are covered in parallel, and within each one its
    /// kernel tests and its trees; the thread limit holds for all of them together. The token
    /// cancels any stage.
    /// </param>
    public static Cover GreedyCover(IGraphView graph, TimeSpan? timeLimit, ParallelOptions? parallel)
    {
        if (timeLimit < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeLimit), timeLimit, "The time limit cannot be negative.");
        }

        var start = Stopwatch.GetTimestamp();
        var limit = timeLimit ?? TimeSpan.MaxValue;
        var shared = ParallelLoop.WithSharedLimit(parallel);   // the loops below nest

        // Each component writes only its own cover. Their costs differ a lot, from an isolated
        // vertex to one that needs many rounds, so the loop goes parallel from two.
        var components = graph.Components();
        var covers = new Cover[components.ComponentCount];
        ParallelLoop.For(
            components.ComponentCount,
            shared,
            i => covers[i] = ComponentCover(graph, components.ComponentVertices(i), start, limit, shared),
            minParallelCount: 2);

        var beacons = covers.SelectMany(cover => cover.Beacons);
        var lowerBound = covers.Sum(cover => cover.LowerBound);
        return new Cover(beacons, lowerBound);
    }

    /// <summary>The cover of one component, given by its vertices, ascending.</summary>
    private static Cover ComponentCover(
        IGraphView graph, ReadOnlyMemory<int> component, long start, TimeSpan timeLimit, ParallelOptions? parallel)
    {
        if (component.Length <= ExactUpTo)
        {
            return MinimumCovers.ComponentCover(graph, component, start, timeLimit, parallel);
        }

        // One beacon covers the component exactly when it is a kernel vertex (MODEL.md §6,
        // result 7). The early-exit test is cheap next to the trees the rounds would compute.
        var kernelVertex = Kernels.SmallestKernelVertex(graph, component, parallel);
        if (kernelVertex >= 0)
        {
            return new Cover([kernelVertex], lowerBound: 1);
        }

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
        var beacons = cover.Select(i => component.Span[i]);
        return new Cover(beacons, LowerBound(graph, component));
    }

    /// <summary>
    /// The component's vertices, as indices, fewest out-neighbors first (MODEL.md §9, step 3).
    /// The sort is stable, so ties keep the ascending indices, which are the ascending ids.
    /// </summary>
    private static int[] Seeds(IGraphView graph, ReadOnlyMemory<int> component) =>
        [.. Enumerable.Range(0, component.Length).OrderBy(i => graph.OutNeighborSpan(component.Span[i]).Length)];

    /// <summary>
    /// The beacons known to attract the component's vertex <c>component[i]</c>, as indices:
    /// itself and its out-neighbors (MODEL.md §6, result 8).
    /// </summary>
    private static List<int> KnownAttractors(IGraphView graph, ReadOnlyMemory<int> component, int i)
    {
        var attractors = new List<int> { i };
        foreach (var w in graph.OutNeighborSpan(component.Span[i]))
        {
            attractors.Add(component.Span.BinarySearch(w));   // w's index: an arc stays within the component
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
    private static int[][] AttractedSets(IGraphView graph, ReadOnlyMemory<int> component, int[] beacons, ParallelOptions? parallel)
    {
        var attracted = new int[beacons.Length][];
        ParallelLoop.For(
            beacons.Length,
            parallel,
            i =>
            {
                var beacon = component.Span[beacons[i]];
                var tree = Attraction.BeaconTree(graph, beacon, parallel: null);
                var set = new int[tree.Vertices.Count];
                for (var j = 0; j < set.Length; j++)
                {
                    set[j] = component.Span.BinarySearch(tree.Vertices[j]);   // the vertex's index in the component
                }

                attracted[i] = set;
            },
            minParallelCount: 2);
        return attracted;
    }

    /// <summary>
    /// No cover of the component, which has no kernel vertex, has fewer beacons than this: two,
    /// or its vertices that no arc leaves, if more. Such a vertex is attracted only by itself
    /// (MODEL.md §9, step 7).
    /// </summary>
    private static int LowerBound(IGraphView graph, ReadOnlyMemory<int> component)
    {
        var sinks = 0;
        foreach (var v in component.Span)
        {
            if (graph.OutNeighborSpan(v).Length == 0)
            {
                sinks++;
            }
        }

        return Math.Max(2, sinks);
    }
}
