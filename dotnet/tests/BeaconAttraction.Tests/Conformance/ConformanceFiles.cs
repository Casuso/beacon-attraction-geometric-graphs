using System.Text.Json;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>Locates the language-neutral conformance suite (the repository's conformance/ folder).</summary>
internal static class ConformanceFiles
{
    /// <summary>The spec version the C# implementation follows (docs/MODEL.md).</summary>
    public const string SpecVersion = "0.1";

    private static readonly Lazy<string> _root = new(FindRoot);

    /// <summary>Absolute path of the conformance/ folder.</summary>
    public static string Root => _root.Value;

    /// <summary>Every JSON file of the suite, as paths relative to <see cref="Root"/>.</summary>
    public static IEnumerable<string> All() =>
        Directory.EnumerateFiles(Root, "*.json", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(Root, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);

    /// <summary>Parses one file of the suite.</summary>
    public static JsonDocument Load(string relativePath) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, relativePath)));

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "conformance");
            if (File.Exists(Path.Combine(candidate, "README.md")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException(
            $"No conformance/ folder found above {AppContext.BaseDirectory}.");
    }
}
