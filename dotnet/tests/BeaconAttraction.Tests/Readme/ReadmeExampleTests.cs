using System.Text.RegularExpressions;
using BeaconAttraction.Tests.Conformance;

namespace BeaconAttraction.Tests.Readme;

/// <summary>
/// The example of dotnet/README.md, which NuGet shows, runs as written: <see cref="Example"/> is
/// its code, word for word, and prints what the README says it prints.
/// </summary>
public class ReadmeExampleTests
{
    private static readonly string _dotnet = Path.Combine(ConformanceFiles.Root, "..", "dotnet");

    private static readonly string _readme =
        File.ReadAllText(Path.Combine(_dotnet, "README.md")).ReplaceLineEndings("\n");

    // This file, found from the repository rather than by [CallerFilePath]: a CI build
    // (ContinuousIntegrationBuild) maps the compiled source paths to /_/, which is not on disk.
    private static readonly string _thisFile =
        Path.Combine(_dotnet, "tests", "BeaconAttraction.Tests", "Readme", "ReadmeExampleTests.cs");

    [Fact]
    public void Example_IsTheReadmesCode()
    {
        var readmeCode = Block("csharp").Replace("using BeaconAttraction;\n\n", "", StringComparison.Ordinal);
        Assert.Equal(readmeCode, ExampleCode());
    }

    [Fact]
    public void Example_PrintsWhatTheReadmeShows()
    {
        var printed = new StringWriter();
        var console = Console.Out;
        Console.SetOut(printed);
        try
        {
            Example();
        }
        finally
        {
            Console.SetOut(console);
        }

        Assert.Equal(Block("text"), printed.ToString().ReplaceLineEndings("\n"));
    }

    private static void Example()
    {
        // README example: start
        var graph = new GeometricGraph(dimension: 2, decimals: 0);
        foreach (var (x, y) in new[] { (2, 4), (8, 4), (5, 1), (7, 6), (7, 5) })
        {
            graph.AddVertex(x, y);
        }

        foreach (var (u, v) in new[] { (0, 1), (0, 3), (1, 3), (1, 4), (2, 4) })
        {
            graph.AddEdge(u, v);
        }

        // The vertices beacon 0 attracts, and where the object at 4 stops.
        Console.WriteLine($"Attracted: {string.Join(", ", graph.AttractionBeaconTree(0).Vertices)}");
        Console.WriteLine($"The object at 4: {graph.AttractionPath(0, 4).End}");

        // No single beacon attracts every vertex, but two do, and no fewer can.
        Console.WriteLine($"Kernel: [{string.Join(", ", graph.Kernel())}]");
        var cover = graph.MinimumCover();
        Console.WriteLine($"Minimum cover: {string.Join(", ", cover.Beacons)}, optimal: {cover.IsOptimal}");
        // README example: end
    }

    /// <summary>The README's code block in <paramref name="language"/>; it has exactly one.</summary>
    private static string Block(string language)
    {
        var blocks = Regex.Matches(_readme, $"```{language}\n(.*?)```", RegexOptions.Singleline);
        Assert.Single(blocks);
        return blocks[0].Groups[1].Value;
    }

    /// <summary>The lines of <see cref="Example"/> between its markers, without the method's indentation.</summary>
    private static string ExampleCode()
    {
        var lines = File.ReadAllText(_thisFile).ReplaceLineEndings("\n").Split('\n');
        var start = Array.FindIndex(lines, line => line.Trim() == "// README example: start");
        var end = Array.FindIndex(lines, line => line.Trim() == "// README example: end");
        var code = lines[(start + 1)..end].Select(line => line.Length >= 8 ? line[8..] : line.TrimStart());
        return string.Join("\n", code) + "\n";
    }
}
