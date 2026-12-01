using System.Diagnostics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction;

/// <summary>
/// A minimum cover of the graph (MODEL.md §6, "Cover"; §9, "Cover algorithm"): the minimum
/// covers of its components, put together. Attraction never leaves a component, so they add
/// up, and the components can be covered in parallel.
/// </summary>
/// <remarks>
/// For each component:
/// <list type="number">
/// <item>One beacon covers it exactly when it has a kernel vertex: the smallest one is taken.</item>
/// <item>Otherwise every vertex's attracted set is computed (one beacon tree each), and the
/// cover is a set cover (<see cref="SetCover"/>): set <c>i</c> is the attracted set of the
/// component's vertex <c>i</c>, and element <c>i</c> is that vertex.</item>
/// <item>The reductions choose the sets every minimum cover needs and set aside what a minimum
/// cover can do without.</item>
/// <item>What is left splits into independent parts, each searched by branch and bound
/// (<see cref="CoverSearch"/>).</item>
/// </list>
/// </remarks>
internal static class MinimumCovers
{
    /// <summary>A minimum cover, or with a time limit the best cover found and a lower bound.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="timeLimit">
    /// How long after the call began the searches stop; <see langword="null"/> for no limit. The
    /// kernel tests, the attracted sets and the reductions always run in full.
    /// </param>
    /// <param name="parallel">
    /// With these options, the components are covered in parallel, and within each one its kernel
    /// tests and attracted sets; the thread limit holds for all of them together. The token
    /// cancels any stage.
    /// </param>
    public static Cover MinimumCover(IGraphView graph, TimeSpan? timeLimit, ParallelOptions? parallel)
    {
        if (timeLimit < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeLimit), timeLimit, "The time limit cannot be negative.");
        }

        var start = Stopwatch.GetTimestamp();
        var limit = timeLimit ?? TimeSpan.MaxValue;
        var shared = ParallelLoop.WithSharedLimit(parallel);   // the loops below nest

        // Each component writes only its own cover. Their costs differ a lot, from an isolated
        // vertex to a component that needs the search, so the loop goes parallel from two.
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

    /// <summary>
    /// The minimum cover of one component, given by its vertices, ascending, or with a time
    /// limit the best cover found and a lower bound. <see cref="GreedyCovers"/> uses it for
    /// small components.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="component">The component's vertices, ascending.</param>
    /// <param name="start">When the cover query began, as a <see cref="Stopwatch"/> timestamp.</param>
    /// <param name="timeLimit">How long after <paramref name="start"/> the searches stop.</param>
    /// <param name="parallel">Options for the kernel tests and the attracted sets.</param>
    public static Cover ComponentCover(
        IGraphView graph, ReadOnlyMemory<int> component, long start, TimeSpan timeLimit, ParallelOptions? parallel)
    {
        // One beacon covers the component exactly when it is a kernel vertex (MODEL.md §6, result 7).
        var kernelVertex = Kernels.SmallestKernelVertex(graph, component, parallel);
        if (kernelVertex >= 0)
        {
            return new Cover([kernelVertex], lowerBound: 1);
        }

        var token = parallel?.CancellationToken ?? CancellationToken.None;
        var attracted = AttractedSets(graph, component, parallel);
        var setCover = new SetCover(attracted);
        setCover.Reduce(token);

        var cover = new List<int>(setCover.Chosen);
        var lowerBound = setCover.Chosen.Count;
        foreach (var (partElements, partSets) in setCover.Parts())
        {
            var search = new CoverSearch(setCover, partElements, partSets, start, timeLimit, token);
            var (partCover, partLowerBound) = search.Run();
            cover.AddRange(partCover);
            lowerBound += partLowerBound;
        }

        // The component has no kernel vertex, so no single beacon covers it.
        lowerBound = Math.Max(lowerBound, 2);

        // Set i of the set cover is the attracted set of vertex component[i].
        var beacons = cover.Select(i => component.Span[i]);
        return new Cover(beacons, lowerBound);
    }

    /// <summary>
    /// The attracted set of every vertex of <paramref name="component"/>, in its numbering
    /// (vertex <c>component[i]</c> is <c>i</c>): one beacon tree each, in parallel when asked.
    /// A beacon tree can cost as much as a kernel candidate, so the loop goes parallel from as
    /// many items as the kernel's.
    /// </summary>
    private static BitSet[] AttractedSets(IGraphView graph, ReadOnlyMemory<int> component, ParallelOptions? parallel)
    {
        var attracted = new BitSet[component.Length];
        ParallelLoop.For(
            component.Length,
            parallel,
            i =>
            {
                var beacon = component.Span[i];
                var tree = Attraction.BeaconTree(graph, beacon, parallel: null);
                var set = new BitSet(component.Length);
                foreach (var v in tree.Vertices)
                {
                    var index = component.Span.BinarySearch(v);   // v's index in the component: component[index] is v
                    set.Add(index);
                }

                attracted[i] = set;
            },
            graph.NeighborIndex.Thresholds.KernelLoop);
        return attracted;
    }
}
