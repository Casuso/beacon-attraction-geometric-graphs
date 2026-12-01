using System.Text.Json;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>conformance/components: the components, numbered by their smallest vertex (MODEL.md §6).</summary>
[Trait("Category", "Conformance")]
public class ComponentConformanceTests
{
    private const string File = "components/components.json";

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
    public void Components(string name, GraphForm form)
    {
        using var doc = ConformanceFiles.Load(File);
        var c = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == name);
        var graph = ConformanceGraphs.Build(c.GetProperty("graph"), form);
        var expected = c.GetProperty("expected").GetProperty("components").EnumerateArray()
            .Select(component => component.EnumerateArray().Select(x => x.GetInt32()).ToArray())
            .ToList();

        var table = graph.Components();

        Assert.Equal(expected.Count, table.ComponentCount);
        for (var componentNumber = 0; componentNumber < expected.Count; componentNumber++)
        {
            Assert.Equal(expected[componentNumber], table.ComponentVertices(componentNumber).ToArray());
            foreach (var v in expected[componentNumber])
            {
                Assert.Equal(componentNumber, table.ComponentNumber(v));
            }
        }
    }
}
