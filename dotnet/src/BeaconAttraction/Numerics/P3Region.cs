namespace BeaconAttraction.Numerics;

/// <summary>Where the interior points of an edge from <c>u</c> to <c>v</c> go (P3).</summary>
internal enum P3Region
{
    /// <summary><c>n ≤ 0</c>: they reach <c>u</c>.</summary>
    ReachU,

    /// <summary><c>0 &lt; n &lt; m</c>: they stop at the dead point inside the edge.</summary>
    Interior,

    /// <summary><c>n ≥ m</c>: they reach <c>v</c>.</summary>
    ReachV,
}
