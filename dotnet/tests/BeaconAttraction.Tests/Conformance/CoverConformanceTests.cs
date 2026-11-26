namespace BeaconAttraction.Tests.Conformance;

/// <summary>
/// conformance/covers: the size of a minimum cover (MODEL.md §6, "Cover"). A graph can have
/// several minimum covers, so only the size is fixed; the runner also checks that the
/// beacons attract every vertex.
/// </summary>
[Trait("Category", "Conformance")]
public class CoverConformanceTests
{
    private const string File = "covers/covers.json";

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
    public void Covers(string name, GraphForm form)
    {
        using var doc = ConformanceFiles.Load(File);
        var c = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == name);
        var graph = ConformanceGraphs.Build(c.GetProperty("graph"), form);
        var size = c.GetProperty("expected").GetProperty("cover_size").GetInt32();

        var cover = graph.MinimumCover();

        Assert.Equal(size, cover.Beacons.Count);
        Assert.True(cover.IsOptimal);
        var attracted = cover.Beacons.SelectMany(b => graph.AttractionBeaconTree(b).Vertices).ToHashSet();
        Assert.Equal(graph.VertexCount, attracted.Count);
    }
}
