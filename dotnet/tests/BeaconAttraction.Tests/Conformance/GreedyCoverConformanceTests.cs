namespace BeaconAttraction.Tests.Conformance;

/// <summary>
/// conformance/covers/greedy-covers.json: the greedy cover's size and lower bound, without a
/// time limit (MODEL.md §9, "Greedy cover algorithm"). A component of at most 256 vertices can
/// get any of its minimum covers, so only the size is fixed; the runner also checks that the
/// beacons attract every vertex.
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
        var size = expected.GetProperty("cover_size").GetInt32();
        var lowerBound = expected.GetProperty("lower_bound").GetInt32();

        var cover = graph.GreedyCover();

        Assert.Equal(size, cover.Beacons.Count);
        Assert.Equal(lowerBound, cover.LowerBound);
        var attracted = cover.Beacons.SelectMany(b => graph.AttractionBeaconTree(b).Vertices).ToHashSet();
        Assert.Equal(graph.VertexCount, attracted.Count);
    }
}
