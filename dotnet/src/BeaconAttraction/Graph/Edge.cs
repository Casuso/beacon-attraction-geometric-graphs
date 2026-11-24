namespace BeaconAttraction;

/// <summary>
/// An edge of an undirected graph, named by its two endpoints. An edge has no direction:
/// <c>(u, v)</c> and <c>(v, u)</c> name the same edge, so it keeps the smaller id first, and
/// <c>new Edge(2, 1)</c> is <c>Edge(1, 2)</c>.
/// </summary>
/// <param name="U">One endpoint.</param>
/// <param name="V">The other endpoint.</param>
public readonly record struct Edge(int U, int V)
{
    /// <summary>The smaller id of the two endpoints.</summary>
    public int U { get; } = int.Min(U, V);

    /// <summary>The larger id of the two endpoints.</summary>
    public int V { get; } = int.Max(U, V);

    /// <summary>The segment the edge lies on.</summary>
    public Segment Segment => new(U, V);

    /// <summary>The endpoints only, as <c>Edge { U = 1, V = 2 }</c>: the segment is the same pair.</summary>
    public override string ToString() => $"Edge {{ U = {U}, V = {V} }}";
}
