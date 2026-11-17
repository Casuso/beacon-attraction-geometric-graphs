namespace BeaconAttraction;

/// <summary>Why an object stops at a vertex (MODEL.md §4).</summary>
public enum StuckReason
{
    /// <summary>Two or more directions are equally steepest (R2).</summary>
    Tie,

    /// <summary>No direction decreases the distance to the beacon (R3).</summary>
    NoDescent,
}
