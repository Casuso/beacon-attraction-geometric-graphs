namespace BeaconAttraction;

/// <summary>Whether a graph's links are edges, used both ways, or arcs, used one way.</summary>
internal enum GraphKind
{
    /// <summary>The links are edges: an object can move along an edge from either end.</summary>
    Undirected,

    /// <summary>The links are arcs: an object can move along an arc only from its tail to its head.</summary>
    Directed,
}
