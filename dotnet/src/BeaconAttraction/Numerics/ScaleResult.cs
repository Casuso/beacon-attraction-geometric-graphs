namespace BeaconAttraction.Numerics;

/// <summary>Outcome of scaling one input coordinate (MODEL.md §8.1, §8.2).</summary>
internal enum ScaleResult
{
    /// <summary>The coordinate was scaled exactly.</summary>
    Ok,

    /// <summary>The coordinate has more decimals than the graph's precision <c>k</c>.</summary>
    TooManyDecimals,

    /// <summary>The scaled coordinate exceeds <see cref="Precision.Limit"/> in absolute value.</summary>
    OverLimit,
}
