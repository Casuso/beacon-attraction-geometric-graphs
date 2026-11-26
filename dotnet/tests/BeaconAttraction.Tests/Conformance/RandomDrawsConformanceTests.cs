using System.Globalization;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>
/// conformance/covers/random-draws.json: the outputs of SplitMix64, the generator of the greedy
/// cover's random draws (MODEL.md §9, "Random draws"), from a given state.
/// </summary>
[Trait("Category", "Conformance")]
public class RandomDrawsConformanceTests
{
    private const string File = "covers/random-draws.json";

    public static TheoryData<string> Cases()
    {
        using var doc = ConformanceFiles.Load(File);
        return new(doc.RootElement.GetProperty("cases").EnumerateArray().Select(c => c.GetProperty("name").GetString()!));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Outputs(string name)
    {
        using var doc = ConformanceFiles.Load(File);
        var c = doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == name);
        var state = ulong.Parse(c.GetProperty("state").GetString()!, CultureInfo.InvariantCulture);
        var outputs = c.GetProperty("expected").GetProperty("outputs").EnumerateArray()
            .Select(output => ulong.Parse(output.GetString()!, CultureInfo.InvariantCulture));

        var generator = new SplitMix64(state);

        foreach (var output in outputs)
        {
            Assert.Equal(output, generator.Next());
        }
    }
}
