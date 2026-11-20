using System.Text;

namespace BeaconAttraction.Tests.Properties;

/// <summary>Attraction results as text, so two results compare with one equality.</summary>
internal static class TreeText
{
    /// <summary>The tree as text: its root, then each child with its subtree.</summary>
    public static string Describe(AttractionTree tree)
    {
        var text = new StringBuilder(tree.Root.ToString());
        void Walk(AttractionNode node)
        {
            foreach (var child in node.Children)
            {
                text.Append(" (").Append(child.Vertex);
                Walk(child);
                text.Append(')');
            }
        }

        Walk(tree.Root);
        return text.ToString();
    }
}
