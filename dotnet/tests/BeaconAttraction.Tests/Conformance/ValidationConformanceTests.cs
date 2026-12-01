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

        if (expected.TryGetProperty("graph", out var after))
        {
            Assert.Equal(Snapshot(ConformanceGraphs.Build(after)), Snapshot(graph));
        }
    }

    /// <summary>
    /// Applies the operation: edge operations on an undirected graph, arc operations on a
    /// directed one. For both, returns whether the graph changed.
    /// </summary>
    private static bool? Apply(IAttractionGraph graph, JsonElement operation)
    {
        var property = operation.EnumerateObject().Single();
        var arg = property.Value;
        switch (property.Name, graph)
        {
            case ("add_vertex", GeometricGraph g):
                g.AddVertex(ConformanceGraphs.Decimals(arg));
                return null;
            case ("add_vertex", DirectedGeometricGraph d):
                d.AddVertex(ConformanceGraphs.Decimals(arg));
                return null;
            case ("move_vertex", GeometricGraph g):
                g.MoveVertex(arg.GetProperty("vertex").GetInt32(), ConformanceGraphs.Decimals(arg.GetProperty("to")));
                return null;
            case ("move_vertex", DirectedGeometricGraph d):
                d.MoveVertex(arg.GetProperty("vertex").GetInt32(), ConformanceGraphs.Decimals(arg.GetProperty("to")));
                return null;
            case ("add_edge", GeometricGraph g):
                return g.AddEdge(arg[0].GetInt32(), arg[1].GetInt32());
            case ("remove_edge", GeometricGraph g):
                return g.RemoveEdge(arg[0].GetInt32(), arg[1].GetInt32());
            case ("add_arc", DirectedGeometricGraph d):
                return d.AddArc(arg[0].GetInt32(), arg[1].GetInt32());
            case ("remove_arc", DirectedGeometricGraph d):
                return d.RemoveArc(arg[0].GetInt32(), arg[1].GetInt32());
            case ("remove_vertex", GeometricGraph g):
                g.RemoveVertex(arg.GetInt32());
                return null;
            case ("remove_vertex", DirectedGeometricGraph d):
                d.RemoveVertex(arg.GetInt32());
                return null;
            default:
                throw new InvalidOperationException($"Unknown operation '{property.Name}' for this graph.");
        }
    }

    private static string Canonical(Violation v) => v switch
    {
        CoincidentVertices c => $"coincident_vertices {Math.Min(c.First, c.Second)} {Math.Max(c.First, c.Second)}",
        VertexInsideSegment i => $"vertex_inside_segment {i.Vertex} {i.Segment.U} {i.Segment.V}",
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
            "vertex_inside_segment" => $"{kind} {v.GetProperty("vertex").GetInt32()} {v.GetProperty("segment")[0].GetInt32()} {v.GetProperty("segment")[1].GetInt32()}",
            "precision_exceeded" => $"{kind} {v.GetProperty("vertex").GetInt32()}",
            _ => $"{kind} {v.GetProperty("edge")[0].GetInt32()} {v.GetProperty("edge")[1].GetInt32()}",
        };
    }

    /// <summary>The vertices' positions in order, then the links, sorted.</summary>
    private static string Snapshot(IAttractionGraph g) =>
        string.Join(" | ", Enumerable.Range(0, g.VertexCount).Select(v => string.Join(",", g.Coordinates(v))))
        + " # " + g switch
        {
            GeometricGraph u => string.Join(" ", u.Edges.Select(e => $"{e.U}-{e.V}").Order()),
            DirectedGeometricGraph d => string.Join(" ", d.Arcs.Select(a => $"{a.U}>{a.V}").Order()),
            _ => throw new InvalidOperationException($"Not a mutable graph: {g}."),
        };
}
