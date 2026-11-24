namespace BeaconAttraction.Indexes;

/// <summary>The outcome of one steepest step from a vertex (MODEL.md §4, §5).</summary>
internal enum StepKind : byte
{
    /// <summary>The vertex is the beacon (R7).</summary>
    AtBeacon,

    /// <summary>The object reaches <see cref="Step.Next"/>, its steepest neighbor.</summary>
    Moves,

    /// <summary>Two steepest directions tie (R2).</summary>
    Tie,

    /// <summary>No direction decreases the distance (R3).</summary>
    NoDescent,

    /// <summary>The object leaves toward <see cref="Step.Next"/> and stops inside their segment (P3).</summary>
    DeadPoint,
}
