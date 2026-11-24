namespace BeaconAttraction;

/// <summary>
/// A reason why an operation would make the graph invalid (MODEL.md §2, M2). A vertex being
/// added is referred to by the id it would get.
/// </summary>
public abstract record Violation
{
    private protected Violation()
    {
    }
}
