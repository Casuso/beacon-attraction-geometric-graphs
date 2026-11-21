namespace BeaconAttraction.Tests.Properties;

/// <summary>Attraction results as text, so two results compare with one equality.</summary>
internal static class TreeText
{
    /// <summary>The tree as text: its end, then each vertex with its next vertex, ascending.</summary>
    public static string Describe(AttractionTree tree) =>
        $"{tree.End}: {string.Join(" ", tree.Vertices.Zip(tree.Nexts, (v, next) => $"{v}→{next}"))}";

    /// <summary>The forest as text: its ends in order, then every vertex's next vertex and end index.</summary>
    public static string Describe(AttractionForest forest) =>
        $"{string.Join("; ", forest.Ends)}: "
        + string.Join(" ", Enumerable.Range(0, forest.Nexts.Count).Select(v => $"{v}→{forest.Nexts[v]}@{IndexOf(forest, forest.EndOf(v))}"));

    /// <summary>The path as text: its vertices in travel order, then its end.</summary>
    public static string Describe(AttractionPath path) => $"{string.Join(" ", path.Vertices)} | {path.End}";

    private static int IndexOf(AttractionForest forest, AttractionEnd end)
    {
        for (var i = 0; i < forest.Ends.Count; i++)
        {
            if (forest.Ends[i] == end)
            {
                return i;
            }
        }

        return -1;
    }
}
