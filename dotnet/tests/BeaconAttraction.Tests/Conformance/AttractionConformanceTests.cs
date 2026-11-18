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

    /// <summary>Every case, on the mutable graph and on its frozen copy.</summary>
    public static TheoryData<string, bool> Cases()
    {
        using var doc = ConformanceFiles.Load(File);
        var names = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Select(c => c.GetProperty("name").GetString()!).ToList();
        return new(names.SelectMany(name => new[] { (name, false), (name, true) }));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Queries(string name, bool frozen)
    {
        using var doc = ConformanceFiles.Load(File);
        var c = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == name);
        var graph = ConformanceGraphs.Build(c.GetProperty("graph"), frozen);

        foreach (var query in c.GetProperty("queries").EnumerateArray())
        {
            var b = query.GetProperty("beacon").GetInt32();
            var expected = query.GetProperty("expected");
            var forest = graph.AttractionForest(b);

            if (expected.TryGetProperty("attracted_vertices", out var attracted))
            {
                var set = attracted.EnumerateArray().Select(x => x.GetInt32()).ToHashSet();
                Assert.True(set.SetEquals(Ids(graph.AttractionBeaconTree(b))), $"beacon {b}: AttractionBeaconTree");
                Assert.True(set.SetEquals(Ids(forest.BeaconTree)), $"beacon {b}: forest");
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
                // The beacon's tree first; the others in any order (conformance/README.md).
                var want = trees.EnumerateArray().Select(ExpectedTree).ToList();
                var got = forest.Trees.Select(ActualTree).ToList();
                Assert.Equal(want[0], got[0]);
                Assert.Equal(want.Skip(1).Order(StringComparer.Ordinal), got.Skip(1).Order(StringComparer.Ordinal));

                // The tree of each vertex is the forest's tree that contains it.
                foreach (var tree in forest.Trees)
                {
                    foreach (var v in Ids(tree))
                    {
                        Assert.Equal(ActualTree(tree), ActualTree(graph.AttractionTree(b, v)));
                    }
                }
            }
        }
    }

    // ---- canonical text: "end | v1 v2 …" for paths, "end (v (child …) …)" for trees ----

    private static string ActualPath(AttractionPath path)
    {
        Assert.All(path.Nodes.Skip(1), n => Assert.Equal(typeof(VertexNode), n.GetType()));
        return End(path.Root) + " |" + string.Concat(path.Nodes.Skip(1).Select(n => $" {((VertexNode)n).Vertex}"));
    }

    private static string ExpectedPath(JsonElement path) =>
        End(path.GetProperty("end")) + " |"
        + string.Concat(path.GetProperty("vertices").EnumerateArray().Select(x => $" {x.GetInt32()}"));

    private static string ActualTree(AttractionTree tree)
    {
        var text = new StringBuilder(End(tree.Root));
        void Walk(AttractionNode node)
        {
            foreach (var child in node.Children)
            {
                text.Append(" (").Append(child.Vertex);
                Walk(child);
                text.Append(')');
            }
        }

        Walk(tree.Root);
        return text.ToString();
    }

    private static string ExpectedTree(JsonElement tree)
    {
        var text = new StringBuilder(End(tree.GetProperty("end")));
        void Walk(JsonElement children)
        {
            foreach (var child in children.EnumerateArray())
            {
                text.Append(" (").Append(child.GetProperty("vertex").GetInt32());
                Walk(child.GetProperty("children"));
                text.Append(')');
            }
        }

        Walk(tree.GetProperty("children"));
        return text.ToString();
    }

    private static string End(AttractionNode node) => node switch
    {
        BeaconNode n => $"beacon {n.Vertex}",
        DeadVertexNode n => $"dead_vertex {n.Vertex} {(n.Reason == StuckReason.Tie ? "tie" : "no_descent")}",
        DeadEdgeNode n => $"dead_point {n.Edge.U} {n.Edge.V} [{string.Join(", ", n.Point.Select(Text))}]",
        _ => throw new InvalidOperationException($"Not an end: {node}"),
    };

    private static string End(JsonElement end)
    {
        var kind = end.GetProperty("kind").GetString();
        return kind switch
        {
            "beacon" => $"beacon {end.GetProperty("vertex").GetInt32()}",
            "dead_vertex" => $"dead_vertex {end.GetProperty("vertex").GetInt32()} {end.GetProperty("reason").GetString()}",
            _ => $"dead_point {end.GetProperty("edge")[0].GetInt32()} {end.GetProperty("edge")[1].GetInt32()} "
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

    private static IEnumerable<int> Ids(AttractionTree tree) => tree.Nodes.OfType<VertexNode>().Select(n => n.Vertex);
}
