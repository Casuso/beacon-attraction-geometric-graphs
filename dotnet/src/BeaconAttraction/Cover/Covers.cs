namespace BeaconAttraction;

/// <summary>
/// The covers of a graph (MODEL.md §6, "Cover"; §9): the entry points the graphs call. The
/// minimum cover is <see cref="MinimumCovers"/>'s, the greedy cover <see cref="GreedyCovers"/>'s.
/// </summary>
internal static class Covers
{
    /// <inheritdoc cref="MinimumCovers.MinimumCover"/>
    public static Cover MinimumCover(IGraphView graph, TimeSpan? timeLimit, ParallelOptions? parallel) =>
        MinimumCovers.MinimumCover(graph, timeLimit, parallel);

    /// <inheritdoc cref="GreedyCovers.GreedyCover"/>
    public static Cover GreedyCover(IGraphView graph, TimeSpan? timeLimit, ParallelOptions? parallel) =>
        GreedyCovers.GreedyCover(graph, timeLimit, parallel);
}
