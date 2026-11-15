using System.Text.Json;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>Checks the conformance suite itself: every file loads and follows the format.</summary>
[Trait("Category", "Conformance")]
public class SuiteTests
{
    /// <summary>Every JSON file of the suite, one test case each.</summary>
    public static TheoryData<string> Files() => new(ConformanceFiles.All());

    [Fact]
    public void Suite_IsFound_AndHasFiles()
    {
        Assert.NotEmpty(ConformanceFiles.All());
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void File_HasTheExpectedTopLevel(string file)
    {
        using var doc = ConformanceFiles.Load(file);
        var top = doc.RootElement;

        Assert.Equal(ConformanceFiles.SpecVersion, top.GetProperty("spec_version").GetString());
        Assert.False(string.IsNullOrWhiteSpace(top.GetProperty("description").GetString()));

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var testCase in top.GetProperty("cases").EnumerateArray())
        {
            var name = testCase.GetProperty("name").GetString();
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.True(names.Add(name!), $"{file}: duplicate case name '{name}'");
            Assert.Equal(JsonValueKind.String, testCase.GetProperty("description").ValueKind);
        }

        Assert.NotEmpty(names);
    }
}
