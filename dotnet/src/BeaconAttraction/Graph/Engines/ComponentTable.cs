namespace BeaconAttraction;

/// <summary>
/// The components of a graph (MODEL.md §6, "Components"): the number of each vertex's
/// component, and the vertices of each component. A component is a connected component, or in
/// a directed graph a weakly connected one (the arcs taken either way). A frozen graph finds
/// them once and keeps them (MODEL.md §9), with the vertices reached by all of each component,
/// those that every vertex of it reaches, for its kernel queries.
/// </summary>
/// <remarks>
/// <para>
/// The components are numbered from 0, in the order of their smallest vertex. Their vertices
/// are packed as the frozen graph packs its neighbors (compressed sparse row): every
/// component's vertices back to back in one array, each run ascending, and the offset where
/// each run starts in another. The vertices reached by all are packed the same way.
/// </para>
/// <para>
/// The table is read by component number: <see cref="ComponentNumber"/> gives a vertex's, and
/// <see cref="ComponentVertices"/> and <see cref="ReachedByAll"/> give a component's runs as
/// read-only views of the table's arrays, so reading copies nothing; a caller that needs its
/// own array copies the view. Two vertices are in the same component exactly when their
/// numbers are equal, and the graph is connected when it has one component.
/// </para>
/// <para>
/// <see cref="IAttractionGraph.Components"/> gives a frozen graph's own table, and builds a new
/// one from a mutable graph on each call, which later changes to the graph leave as it was.
/// </para>
/// <para>
/// In a directed graph, the vertices reached by all of a component are its sink part (its
/// strongly connected part that no arc leaves, MODEL.md §6, result 5) when it has just one, and
/// none when it has two or more, since nothing outside a sink part is reached from inside it.
/// In an undirected graph every vertex of a component reaches every other, so all its vertices
/// are reached by all: there those arrays are the vertex arrays, as a frozen undirected graph's
/// in-neighbor arrays are its out-neighbor arrays.
/// </para>
/// <para>
/// For example, the directed graph with the arcs <c>0→2</c>, <c>2→5</c>, <c>5→2</c>, <c>1→4</c>,
/// <c>6→3</c> and <c>6→7</c> has three components. The third has two sink parts, <c>{3}</c> and
/// <c>{7}</c>, so none of its vertices is reached by all:
/// <code>
/// componentOf  = [0, 1, 0, 2, 1, 0, 2, 2]
/// vertices     = [0, 2, 5,  1, 4,  3, 6, 7]    vertexStart       = [0, 3, 5, 8]
/// reachedByAll = [2, 5,  4]                    reachedByAllStart = [0, 2, 3, 3]
/// </code>
/// Vertex 6 is in component 2, whose vertices are <c>vertices[5..8]</c>, <c>[3, 6, 7]</c>,
/// and whose vertices reached by all are <c>reachedByAll[3..3]</c>, none.
/// </para>
/// </remarks>
public sealed class ComponentTable
{
    // Vertex v is in component _componentOf[v]. The vertices of component c are
    // _vertices[_vertexStart[c] .. _vertexStart[c + 1]], and those that every vertex of it
    // reaches are _reachedByAll[_reachedByAllStart[c] .. _reachedByAllStart[c + 1]].
    private readonly int[] _componentOf;
    private readonly int[] _vertexStart;
    private readonly int[] _vertices;
    private readonly int[] _reachedByAllStart;
    private readonly int[] _reachedByAll;

    /// <summary>
    /// Finds the components of <paramref name="graph"/> in <c>O(V + E)</c>: one graph search per
    /// component, and in a directed graph three more for the vertices reached by all of it.
    /// </summary>
    internal ComponentTable(IGraphView graph)
    {
        var n = graph.VertexCount;
        var directed = graph.Kind == GraphKind.Directed;

        // Number the components in the order of their smallest vertex: the search from each
        // vertex not found yet finds its whole component.
        _componentOf = new int[n];
        var found = new VertexFlags(n);
        var sizes = new List<int>();
        for (var v = 0; v < n; v++)
        {
            if (found.Contains(v))
            {
                continue;
            }

            var component = graph.AddReachable(v, forward: true, backward: directed, found);
            foreach (var u in component)
            {
                _componentOf[u] = sizes.Count;
            }

            sizes.Add(component.Count);
        }

        // Pack the vertices: each run's offset from the sizes of the runs before it, then every
        // vertex, in increasing order, at the next free place of its component's run, so each
        // run is ascending.
        _vertexStart = new int[sizes.Count + 1];
        for (var c = 0; c < sizes.Count; c++)
        {
            _vertexStart[c + 1] = _vertexStart[c] + sizes[c];
        }

        _vertices = new int[n];
        var next = _vertexStart[..^1];
        for (var v = 0; v < n; v++)
        {
            var c = _componentOf[v];
            _vertices[next[c]] = v;
            next[c]++;
        }

        (_reachedByAllStart, _reachedByAll) = directed ? FindReachedByAll(graph) : (_vertexStart, _vertices);
    }

    /// <summary>The number of components; they are numbered from 0 to this, exclusive.</summary>
    public int ComponentCount => _vertexStart.Length - 1;

    /// <summary>The number of the component of <paramref name="vertex"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vertex"/> is not a vertex of the graph.</exception>
    public int ComponentNumber(int vertex)
    {
        if (vertex < 0 || vertex >= _componentOf.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(vertex), vertex, $"There is no vertex {vertex}; the graph has {_componentOf.Length}.");
        }

        return _componentOf[vertex];
    }

    /// <summary>The vertices of component <paramref name="componentNumber"/>, ascending: a view, not a copy.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="componentNumber"/> is not a component's number.</exception>
    public ReadOnlyMemory<int> ComponentVertices(int componentNumber)
    {
        if (componentNumber < 0 || componentNumber >= ComponentCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(componentNumber), componentNumber, $"There is no component {componentNumber}; the graph has {ComponentCount}.");
        }

        return Run(_vertices, _vertexStart, componentNumber);
    }

    /// <summary>
    /// The vertices that every vertex of component <paramref name="componentNumber"/> reaches,
    /// ascending: a view, not a copy.
    /// </summary>
    internal ReadOnlyMemory<int> ReachedByAll(int componentNumber) => Run(_reachedByAll, _reachedByAllStart, componentNumber);

    /// <summary>
    /// Whether every vertex of its component reaches <paramref name="vertex"/>: a binary search
    /// of the component's run.
    /// </summary>
    internal bool IsReachedByAll(int vertex)
    {
        var componentNumber = _componentOf[vertex];
        var reachedByAll = ReachedByAll(componentNumber);
        return reachedByAll.Span.BinarySearch(vertex) >= 0;
    }

    /// <summary>The run of component <paramref name="componentNumber"/> in <paramref name="values"/>, whose runs start at <paramref name="start"/>.</summary>
    private static ReadOnlyMemory<int> Run(int[] values, int[] start, int componentNumber) =>
        values.AsMemory(start[componentNumber], start[componentNumber + 1] - start[componentNumber]);

    /// <summary>
    /// The vertices reached by all of every component of a directed graph, packed as its
    /// vertices are, each run found by <see cref="GraphViewExtensions.ReachedByAll{TSet}"/>. The
    /// components share no vertex, so three sets of flags serve the searches of all of them.
    /// </summary>
    private (int[] Start, int[] ReachedByAll) FindReachedByAll(IGraphView graph)
    {
        var found = new VertexFlags(graph.VertexCount);
        var reachingLast = new VertexFlags(graph.VertexCount);
        var reachedFromLast = new VertexFlags(graph.VertexCount);
        var start = new int[ComponentCount + 1];
        var packed = new List<int>();
        for (var c = 0; c < ComponentCount; c++)
        {
            var component = _vertices.AsSpan(_vertexStart[c], _vertexStart[c + 1] - _vertexStart[c]);
            var reachedByAll = graph.ReachedByAll(component, found, reachingLast, reachedFromLast);
            packed.AddRange(reachedByAll);
            start[c + 1] = packed.Count;
        }

        return (start, [.. packed]);
    }
}
