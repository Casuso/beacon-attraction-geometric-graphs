using System.Text.Json;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>conformance/kernels: the vertex kernel of the graph and of each component (MODEL.md §6).</summary>
[Trait("Category", "Conformance")]
public class KernelConformanceTests
{
    private const string File = "kernels/kernels.json";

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
    public void Kernels(string name, GraphForm form)
    {
        using var doc = ConformanceFiles.Load(File);
        var c = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == name);
        var graph = ConformanceGraphs.Build(c.GetProperty("graph"), form);
        var expected = c.GetProperty("expected");

        if (expected.TryGetProperty("vertex_kernel", out var kernel))
        {
            var want = Ints(kernel);
            Assert.Equal(want, graph.Kernel());
            for (var b = 0; b < graph.VertexCount; b++)
            {
                Assert.Equal(want.Contains(b), graph.IsInKernel(b));
            }
        }

        if (expected.TryGetProperty("component_kernels", out var components))
        {
            foreach (var entry in components.EnumerateArray())
            {
                var component = Ints(entry.GetProperty("component"));
                var want = Ints(entry.GetProperty("kernel"));
                foreach (var v in component)
                {
                    Assert.Equal(want, graph.ComponentKernel(v));
                    Assert.Equal(want.Contains(v), graph.IsInComponentKernel(v));
                }
            }
        }
    }

    private static List<int> Ints(JsonElement array) => [.. array.EnumerateArray().Select(x => x.GetInt32())];
}
