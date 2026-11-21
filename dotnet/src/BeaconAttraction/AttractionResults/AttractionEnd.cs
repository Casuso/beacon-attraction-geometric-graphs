namespace BeaconAttraction;

/// <summary>
/// Where an object stops (MODEL.md §6): the root of its attraction tree. It is one of
/// <see cref="BeaconEnd"/>, <see cref="DeadVertexEnd"/> and <see cref="DeadPointEnd"/>, and
/// ends compare by value, so two vertices are in the same tree exactly when their ends are
/// equal.
/// </summary>
public abstract record AttractionEnd
{
    private protected AttractionEnd()
    {
    }
}
