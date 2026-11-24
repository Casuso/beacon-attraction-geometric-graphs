using System.Globalization;
using System.Text.Json;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>
/// Builds graphs from the conformance JSON format (conformance/README.md, "Graphs"): an
/// undirected graph lists <c>edges</c>, a directed one <c>arcs</c>.
/// </summary>
internal static class ConformanceGraphs
{
    /// <summary>Whether the graph is directed: it lists arcs instead of edges.</summary>
    public static bool IsDirected(JsonElement graph) => graph.TryGetProperty("arcs", out _);

    /// <summary>Builds a mutable graph, undirected or directed, adding the vertices and links in the listed order.</summary>
    public static IAttractionGraph Build(JsonElement graph) =>
        IsDirected(graph) ? BuildDirected(graph) : BuildUndirected(graph);

    /// <summary>Every case name, once on each form.</summary>
    public static TheoryData<string, GraphForm> OnEveryForm(IEnumerable<string> names) =>
        new(names.SelectMany(name => Enum.GetValues<GraphForm>().Select(form => (name, form))));

    /// <summary>The graph a query case runs on, in the given form.</summary>
    public static IAttractionGraph Build(JsonElement graph, GraphForm form) => Build(graph) switch
    {
        GeometricGraph g => form switch
        {
            GraphForm.Mutable => g,
            GraphForm.Frozen => g.ToFrozen(),
            _ => g.ToFrozen(NeighborIndexKind.Precomputed),
        },
        DirectedGeometricGraph d => form switch
        {
            GraphForm.Mutable => d,
            GraphForm.Frozen => d.ToFrozen(),
            _ => d.ToFrozen(NeighborIndexKind.Precomputed),
        },
        var other => throw new InvalidOperationException($"Not a mutable graph: {other}."),
    };

    /// <summary>A coordinate list of decimal strings.</summary>
    public static decimal[] Decimals(JsonElement coordinates) =>
        [.. coordinates.EnumerateArray().Select(c => decimal.Parse(c.GetString()!, CultureInfo.InvariantCulture))];

    private static GeometricGraph BuildUndirected(JsonElement graph)
    {
        var result = new GeometricGraph(Dimension(graph), graph.GetProperty("decimals").GetInt32());
        foreach (var v in graph.GetProperty("vertices").EnumerateArray())
        {
            result.AddVertex(Decimals(v));
        }

        foreach (var e in graph.GetProperty("edges").EnumerateArray())
        {
            result.AddEdge(e[0].GetInt32(), e[1].GetInt32());
        }

        return result;
    }

    private static DirectedGeometricGraph BuildDirected(JsonElement graph)
    {
        var result = new DirectedGeometricGraph(Dimension(graph), graph.GetProperty("decimals").GetInt32());
        foreach (var v in graph.GetProperty("vertices").EnumerateArray())
        {
            result.AddVertex(Decimals(v));
        }

        foreach (var a in graph.GetProperty("arcs").EnumerateArray())
        {
            result.AddArc(a[0].GetInt32(), a[1].GetInt32());
        }

        return result;
    }

    /// <summary>The length of each coordinate list; 2 for a graph with no vertices.</summary>
    private static int Dimension(JsonElement graph) =>
        graph.GetProperty("vertices").EnumerateArray().Select(v => v.GetArrayLength()).FirstOrDefault(2);
}
