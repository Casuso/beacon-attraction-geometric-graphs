namespace BeaconAttraction;

/// <summary>A vertex the object passes through.</summary>
public class VertexNode : AttractionNode
{
    internal VertexNode(int vertex) => Vertex = vertex;

    /// <summary>The vertex id.</summary>
    public int Vertex { get; }

    /// <inheritdoc/>
    public override string ToString() => $"VertexNode({Vertex})";
}
