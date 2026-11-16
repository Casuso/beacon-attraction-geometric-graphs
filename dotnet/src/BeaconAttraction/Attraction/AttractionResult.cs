namespace BeaconAttraction;

/// <summary>A result of an attraction query for one beacon.</summary>
public abstract class AttractionResult
{
    private protected AttractionResult(int beacon) => Beacon = beacon;

    /// <summary>The beacon.</summary>
    public int Beacon { get; }
}
