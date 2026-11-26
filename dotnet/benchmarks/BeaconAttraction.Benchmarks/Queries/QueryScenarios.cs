namespace BeaconAttraction.Benchmarks;

/// <summary>The scenarios the query benchmarks run on (scenarios/catalog.json).</summary>
internal static class QueryScenarios
{
    /// <summary>About 50,000 to 100,000 vertices: forests, trees, <c>ToFrozen</c> and greedy covers.</summary>
    public static string[] Large { get; } =
    [
        "king-grid-90k",
        "grid-3d-64k",
        "random-geometric-2d-100k",
        "random-geometric-2d-sparse-100k",
        "random-geometric-3d-50k",
        "cycle-100k",
        "directed-king-grid-90k",
        "directed-random-geometric-2d-100k",
    ];

    /// <summary>About 2,000 vertices: kernels, which cost up to V² steps.</summary>
    public static string[] Small { get; } =
    [
        "line-2k",
        "king-grid-2k",
        "random-geometric-2d-2k",
        "directed-random-geometric-2d-2k",
    ];
}
