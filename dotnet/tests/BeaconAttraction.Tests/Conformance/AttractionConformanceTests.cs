using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>conformance/attraction: attracted sets, paths and attraction forests (MODEL.md §6).</summary>
[Trait("Category", "Conformance")]
public class AttractionConformanceTests
{
    private const string File = "attraction/attraction.json";

    /// <summary>Every case, on the mutable graph, its frozen copy, and its copy with every step precomputed.</summary>
    public static TheoryData<string, GraphForm> Cases()
    {
        using var doc = ConformanceFiles.Load(File);
        var names = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Select(c => c.GetProperty("name").GetString()!).ToList();
        return ConformanceGraphs.OnEveryForm(names);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Queries(string name, GraphForm form)
    {
        using var doc = ConformanceFiles.Load(File);
        var c = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == name);
        var graph = ConformanceGraphs.Build(c.GetProperty("graph"), form);

        foreach (var query in c.GetProperty("queries").EnumerateArray())
        {
            var b = query.GetProperty("beacon").GetInt32();
            var expected = query.GetProperty("expected");
            var forest = graph.AttractionForest(b);

            if (expected.TryGetProperty("attracted_vertices", out var attracted))
            {
                var set = attracted.EnumerateArray().Select(x => x.GetInt32()).ToHashSet();
                Assert.True(set.SetEquals(graph.AttractionBeaconTree(b).Vertices), $"beacon {b}: AttractionBeaconTree");
                Assert.True(set.SetEquals(forest.BuildTree(b).Vertices), $"beacon {b}: forest");
            }

            if (expected.TryGetProperty("paths", out var paths))
            {
                var v = 0;
                foreach (var path in paths.EnumerateArray())
                {
                    Assert.Equal(ExpectedPath(path), ActualPath(graph.AttractionPath(b, v)));
                    v++;
                }
            }

            if (expected.TryGetProperty("trees", out var trees))
            {
                // The beacon's tree first, then by smallest vertex (conformance/README.md). A
                // tree's smallest vertex is its first; building it from that vertex gives it.
                var want = trees.EnumerateArray().Select(ExpectedTree).ToList();
                var smallest = Enumerable.Range(0, forest.Nexts.Count).GroupBy(forest.EndOf).Select(g => g.Min())
                    .OrderBy(v => forest.EndOf(v) is BeaconEnd ? -1 : v).ToList();
                Assert.Equal(forest.Ends, smallest.Select(forest.EndOf));
                Assert.Equal(want, smallest.Select(v => ActualTree(forest.BuildTree(v))));

                // The tree of each vertex is the forest's tree that contains it.
                for (var v = 0; v < forest.Nexts.Count; v++)
                {
                    Assert.Equal(ActualTree(forest.BuildTree(v)), ActualTree(graph.AttractionTree(b, v)));
                }
            }
        }
    }

    // ---- canonical text: "v1 v2 … | end" for paths, "end | v→next …" for trees ----

    private static string ActualPath(AttractionPath path) =>
        string.Join(" ", path.Vertices) + " | " + End(path.End);

    private static string ExpectedPath(JsonElement path) =>
        string.Join(" ", path.GetProperty("vertices").EnumerateArray().Select(x => x.GetInt32())) + " | " + End(path.GetProperty("end"));

    private static string ActualTree(AttractionTree tree) =>
        End(tree.End) + " |" + string.Concat(tree.Vertices.Zip(tree.Nexts, (v, next) => $" {v}→{next}"));

    private static string ExpectedTree(JsonElement tree) =>
        End(tree.GetProperty("end")) + " |"
        + string.Concat(tree.GetProperty("vertices").EnumerateArray().Select(p => $" {p[0].GetInt32()}→{p[1].GetInt32()}"));

    private static string End(AttractionEnd end) => end switch
    {
        BeaconEnd e => $"beacon {e.Vertex}",
        DeadVertexEnd e => $"dead_vertex {e.Vertex} {(e.Reason == StuckReason.Tie ? "tie" : "no_descent")}",
        DeadPointEnd e => $"dead_point {e.Segment.U} {e.Segment.V} [{string.Join(", ", e.Point.Select(Text))}]",
        _ => throw new InvalidOperationException($"Not an end: {end}"),
    };

    private static string End(JsonElement end)
    {
        var kind = end.GetProperty("kind").GetString();
        return kind switch
        {
            "beacon" => $"beacon {end.GetProperty("vertex").GetInt32()}",
            "dead_vertex" => $"dead_vertex {end.GetProperty("vertex").GetInt32()} {end.GetProperty("reason").GetString()}",
            _ => $"dead_point {end.GetProperty("segment")[0].GetInt32()} {end.GetProperty("segment")[1].GetInt32()} "
                + $"[{string.Join(", ", end.GetProperty("point").EnumerateArray().Select(p => Text(Rational(p.GetString()!))))}]",
        };
    }

    // conformance/README.md: an exact rational is compared after rounding it like the decimal output.
    private static decimal Rational(string text)
    {
        var parts = text.Split('/');
        var numerator = BigInteger.Parse(parts[0], CultureInfo.InvariantCulture);
        var denominator = parts.Length == 2 ? BigInteger.Parse(parts[1], CultureInfo.InvariantCulture) : BigInteger.One;
        return Precision.Create(0).ToDecimal(numerator, denominator);
    }

    private static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
