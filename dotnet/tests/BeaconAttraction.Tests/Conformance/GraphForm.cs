namespace BeaconAttraction.Tests.Conformance;

/// <summary>The forms a conformance query case runs on.</summary>
public enum GraphForm
{
    /// <summary>The mutable graph.</summary>
    Mutable,

    /// <summary>Its frozen copy, which computes each step.</summary>
    Frozen,

    /// <summary>Its frozen copy with every step precomputed.</summary>
    Precomputed,
}
