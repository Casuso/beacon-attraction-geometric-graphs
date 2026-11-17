namespace BeaconAttraction.AttractionCompute;

/// <summary>The outcome of one greedy step from a vertex (MODEL.md §4, §5).</summary>
internal enum StepKind : byte
{
    /// <summary>The vertex is the beacon (R7).</summary>
    AtBeacon,

    /// <summary>The object moves along the steepest edge and reaches <see cref="Step.Next"/>.</summary>
    Moves,

    /// <summary>Two steepest directions tie (R2).</summary>
    Tie,

    /// <summary>No direction decreases the distance (R3).</summary>
    NoDescent,

    /// <summary>The object leaves along the edge to <see cref="Step.Next"/> and stops inside it (P3).</summary>
    DeadPoint,
}
