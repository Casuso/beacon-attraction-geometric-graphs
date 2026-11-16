using System.Text.Json;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>conformance/validation: a valid graph plus one operation (MODEL.md §2, M2).</summary>
[Trait("Category", "Conformance")]
public class ValidationConformanceTests
{
    private const string File = "validation/validity.json";

    public static TheoryData<string> Cases()
    {
        using var doc = ConformanceFiles.Load(File);
        return new(doc.RootElement.GetProperty("cases").EnumerateArray()
            .Select(c => c.GetProperty("name").GetString()!));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Operation(string name)
    {
        using var doc = ConformanceFiles.Load(File);
        var c = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == name);
        var graph = ConformanceGraphs.Build(c.GetProperty("graph"));
        var before = Snapshot(graph);
        var expected = c.GetProperty("expected");

        var actual = new List<Violation>();
        bool? changed = null;
        try
        {
            changed = Apply(graph, c.GetProperty("operation"));
        }
        catch (GraphValidationException e)
        {
            actual.AddRange(e.Violations);
        }

        Assert.Equal(expected.GetProperty("accepted").GetBoolean(), actual.Count == 0);
        var expectedSet = expected.GetProperty("violations").EnumerateArray().Select(Canonical).ToHashSet();
        var actualSet = actual.Select(Canonical).ToHashSet();
        Assert.True(expectedSet.SetEquals(actualSet),
            $"expected [{string.Join(", ", expectedSet)}], got [{string.Join(", ", actualSet)}]");
        Assert.Equal(actual.Count, actualSet.Count);   // no violation reported twice

        if (expected.TryGetProperty("changed", out var expectedChanged))
        {
            Assert.Equal(expectedChanged.GetBoolean(), changed);
        }

        if (actual.Count > 0 || changed == false)
        {
            Assert.Equal(before, Snapshot(graph));    // nothing changes
        }
    }

    /// <summary>Applies the operation. For edge operations, returns whether the graph changed.</summary>
    private static bool? Apply(GeometricGraph graph, JsonElement operation)
    {
        var property = operation.EnumerateObject().Single();
        var arg = property.Value;
        switch (property.Name)
        {
            case "add_vertex":
                graph.AddVertex(ConformanceGraphs.Decimals(arg));
                return null;
            case "add_edge":
                return graph.AddEdge(arg[0].GetInt32(), arg[1].GetInt32());
            case "move_vertex":
                graph.MoveVertex(arg.GetProperty("vertex").GetInt32(), ConformanceGraphs.Decimals(arg.GetProperty("to")));
                return null;
            case "remove_edge":
                return graph.RemoveEdge(arg[0].GetInt32(), arg[1].GetInt32());
            default:
                throw new InvalidOperationException($"Unknown operation '{property.Name}'.");
        }
    }

    // vertex_inside_edge edges are compared without order.
    private static string Canonical(Violation v) => v switch
    {
        CoincidentVertices c => $"coincident_vertices {Math.Min(c.First, c.Second)} {Math.Max(c.First, c.Second)}",
        VertexInsideEdge i => $"vertex_inside_edge {i.Vertex} {i.Edge.Normalized().U} {i.Edge.Normalized().V}",
        PrecisionExceeded p => $"precision_exceeded {p.Vertex}",
        SelfLoop s => $"self_loop {s.Vertex} {s.Vertex}",
        _ => v.ToString(),
    };

    private static string Canonical(JsonElement v)
    {
        var kind = v.GetProperty("kind").GetString();
        return kind switch
        {
            "coincident_vertices" => $"{kind} {v.GetProperty("vertices")[0].GetInt32()} {v.GetProperty("vertices")[1].GetInt32()}",
            "vertex_inside_edge" => $"{kind} {v.GetProperty("vertex").GetInt32()} {new Edge(v.GetProperty("edge")[0].GetInt32(), v.GetProperty("edge")[1].GetInt32()).Normalized().U} {new Edge(v.GetProperty("edge")[0].GetInt32(), v.GetProperty("edge")[1].GetInt32()).Normalized().V}",
            "precision_exceeded" => $"{kind} {v.GetProperty("vertex").GetInt32()}",
            _ => $"{kind} {v.GetProperty("edge")[0].GetInt32()} {v.GetProperty("edge")[1].GetInt32()}",
        };
    }

    private static string Snapshot(GeometricGraph g) =>
        string.Join(" | ", Enumerable.Range(0, g.VertexCount).Select(v => string.Join(",", g.Coordinates(v))))
        + " # " + string.Join(" ", g.Edges.Select(e => $"{e.U}-{e.V}"));
}
