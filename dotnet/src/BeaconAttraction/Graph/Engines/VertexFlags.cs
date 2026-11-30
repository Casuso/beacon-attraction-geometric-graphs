namespace BeaconAttraction;

/// <summary>
/// A set of vertices as one flag per vertex of the graph (<see cref="IVertexSet"/>): for a search
/// that may cover the whole graph, or for searches of every component of it, which share no
/// vertex.
/// </summary>
/// <param name="vertexCount">The number of vertices of the graph.</param>
internal readonly struct VertexFlags(int vertexCount) : IVertexSet
{
    private readonly bool[] _found = new bool[vertexCount];

    public bool Add(int vertex)
    {
        if (_found[vertex])
        {
            return false;
        }

        _found[vertex] = true;
        return true;
    }

    public bool Contains(int vertex) => _found[vertex];
}
