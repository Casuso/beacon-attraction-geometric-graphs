namespace BeaconAttraction;

/// <summary>
/// An arc of a directed graph: a one-way link from <see cref="U"/> to <see cref="V"/>. An
/// object at <c>U</c> can move along it; an object at <c>V</c> cannot. <c>(u, v)</c> and
/// <c>(v, u)</c> are two different arcs, so a two-way link is two arcs. Both lie on the same
/// <see cref="Segment"/>.
/// </summary>
/// <param name="U">Where the arc starts (its tail).</param>
/// <param name="V">Where it ends (its head).</param>
public readonly record struct Arc(int U, int V)
{
    /// <summary>The segment the arc lies on, which the opposite arc shares.</summary>
    public Segment Segment => new(U, V);

    /// <summary>The endpoints only, as <c>Arc { U = 2, V = 1 }</c>, from <c>U</c> to <c>V</c>.</summary>
    public override string ToString() => $"Arc {{ U = {U}, V = {V} }}";
}
