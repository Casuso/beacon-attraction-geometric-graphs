using BeaconAttraction.Numerics;

namespace BeaconAttraction.Attraction;

/// <summary>One greedy step: what happens to an object at a vertex.</summary>
/// <param name="Kind">The outcome.</param>
/// <param name="Next">The chosen neighbor (for <see cref="StepKind.Moves"/> and <see cref="StepKind.DeadPoint"/>), or -1.</param>
internal readonly record struct Step(StepKind Kind, int Next)
{
    public static Step Of(StepKind kind) => new(kind, -1);
}
