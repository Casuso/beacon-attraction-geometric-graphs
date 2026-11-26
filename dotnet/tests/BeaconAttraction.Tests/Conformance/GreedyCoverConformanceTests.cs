namespace BeaconAttraction.Tests.Conformance;

/// <summary>
/// conformance/covers/greedy-covers.json: the greedy cover's beacons and lower bound (MODEL.md
/// §9, "Greedy cover algorithm"). Every step of the algorithm is specified, random draws
/// included, so the beacons are fixed; the runner also checks that they attract every vertex.
/// </summary>
[Trait("Category", "Conformance")]
public class GreedyCoverConformanceTests
{
    private const string File = "covers/greedy-covers.json";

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
    public void GreedyCovers(string name, GraphForm form)
    {
        using var doc = ConformanceFiles.Load(File);
        var c = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == name);
        var graph = ConformanceGraphs.Build(c.GetProperty("graph"), form);
        var expected = c.GetProperty("expected");
        var beacons = expected.GetProperty("beacons").EnumerateArray().Select(b => b.GetInt32()).ToArray();
        var lowerBound = expected.GetProperty("lower_bound").GetInt32();

        var cover = graph.GreedyCover();

        Assert.Equal(beacons, cover.Beacons);
        Assert.Equal(lowerBound, cover.LowerBound);
        var attracted = cover.Beacons.SelectMany(b => graph.AttractionBeaconTree(b).Vertices).ToHashSet();
        Assert.Equal(graph.VertexCount, attracted.Count);
    }
}
