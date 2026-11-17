namespace BeaconAttraction;

/// <summary>An operation was rejected because it would make the graph invalid. The graph is unchanged.</summary>
public sealed class GraphValidationException : ArgumentException
{
    /// <summary>Creates the exception for the given violations.</summary>
    public GraphValidationException(IReadOnlyList<Violation> violations)
        : base(Describe(violations))
    {
        Violations = violations;
    }

    /// <summary>Creates the exception with a message and no violations.</summary>
    public GraphValidationException()
        : this([])
    {
    }

    /// <summary>Creates the exception with a message and no violations.</summary>
    public GraphValidationException(string message)
        : base(message)
    {
        Violations = [];
    }

    /// <summary>Creates the exception with a message, an inner exception and no violations.</summary>
    public GraphValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Violations = [];
    }

    /// <summary>Every violation the operation would cause.</summary>
    public IReadOnlyList<Violation> Violations { get; }

    private static string Describe(IReadOnlyList<Violation> violations) =>
        violations.Count == 0
            ? "The operation would make the graph invalid."
            : "The operation would make the graph invalid: " + string.Join("; ", violations) + ".";
}
