using System.Globalization;
using System.Text.Json;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>Builds graphs from the conformance JSON format (conformance/README.md, "Graphs").</summary>
internal static class ConformanceGraphs
{
    /// <summary>Builds a graph, adding the vertices and edges in the listed order.</summary>
    public static GeometricGraph Build(JsonElement graph)
    {
        var vertices = graph.GetProperty("vertices").EnumerateArray().Select(Decimals).ToList();
        var dimension = vertices.Count > 0 ? vertices[0].Length : 2;
        var result = new GeometricGraph(dimension, graph.GetProperty("decimals").GetInt32());
        foreach (var v in vertices)
        {
            result.AddVertex(v);
        }

        foreach (var e in graph.GetProperty("edges").EnumerateArray())
        {
            result.AddEdge(e[0].GetInt32(), e[1].GetInt32());
        }

        return result;
    }

    /// <summary>Every case name, once on each form.</summary>
    public static TheoryData<string, GraphForm> OnEveryForm(IEnumerable<string> names) =>
        new(names.SelectMany(name => Enum.GetValues<GraphForm>().Select(form => (name, form))));

    /// <summary>The graph a query case runs on, in the given form.</summary>
    public static IGeometricGraph Build(JsonElement graph, GraphForm form)
    {
        var built = Build(graph);
        return form switch
        {
            GraphForm.Mutable => built,
            GraphForm.Frozen => built.ToFrozen(),
            _ => built.ToFrozen(NeighborIndexKind.Precomputed),
        };
    }

    /// <summary>A coordinate list of decimal strings.</summary>
    public static decimal[] Decimals(JsonElement coordinates) =>
        [.. coordinates.EnumerateArray().Select(c => decimal.Parse(c.GetString()!, CultureInfo.InvariantCulture))];
}
