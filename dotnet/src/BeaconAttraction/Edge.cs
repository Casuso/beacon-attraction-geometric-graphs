namespace BeaconAttraction;

/// <summary>
/// An edge named by its two endpoints, as an ordered pair. The graph itself is undirected:
/// <c>(u, v)</c> and <c>(v, u)</c> name the same edge. The order matters only where a result
/// has a direction, such as the edge of a dead point in a path (the direction of travel).
/// </summary>
/// <param name="U">The first endpoint.</param>
/// <param name="V">The second endpoint.</param>
public readonly record struct Edge(int U, int V)
{
    /// <summary>The same edge with the smaller vertex id first.</summary>
    public Edge Normalized() => U <= V ? this : new Edge(V, U);
}
