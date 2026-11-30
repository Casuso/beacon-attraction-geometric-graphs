namespace BeaconAttraction;

/// <summary>
/// A set of vertices in a hash set (<see cref="IVertexSet"/>): for a search of one component of a
/// graph that may be much larger, since it costs only what it holds.
/// </summary>
internal readonly struct VertexHashSet() : IVertexSet
{
    private readonly HashSet<int> _found = [];

    public bool Add(int vertex) => _found.Add(vertex);

    public bool Contains(int vertex) => _found.Contains(vertex);
}
