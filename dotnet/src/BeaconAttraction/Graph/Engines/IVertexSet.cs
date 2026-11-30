namespace BeaconAttraction;

/// <summary>
/// The vertices a graph search has found (<see cref="GraphViewExtensions.AddReachable{TSet}"/>).
/// There are two kinds, for the two sizes a search can have:
/// <list type="bullet">
/// <item><see cref="VertexFlags"/>, one flag per vertex of the graph, for a search that may cover
/// the whole graph, or for searches of every component of it: it costs the graph's size once,
/// and each vertex one array access.</item>
/// <item><see cref="VertexHashSet"/>, a hash set, for a search of one component of a graph that
/// may be much larger: it costs only what it holds.</item>
/// </list>
/// </summary>
/// <remarks>
/// Both kinds are structs: the runtime compiles a generic search once for each struct it is
/// given, so the search calls <see cref="Add"/> and <see cref="Contains"/> directly, with no
/// interface call per vertex.
/// </remarks>
internal interface IVertexSet
{
    /// <summary>Adds <paramref name="vertex"/>. Returns <see langword="false"/> if it was found already.</summary>
    bool Add(int vertex);

    /// <summary>Whether <paramref name="vertex"/> has been found.</summary>
    bool Contains(int vertex);
}
