namespace BeaconAttraction;

/// <summary>
/// A reason why an operation would make the graph invalid (MODEL.md §2, M2). A vertex being
/// added is referred to by the id it would get.
/// </summary>
public abstract record Violation;

/// <summary>Two vertices would share a position.</summary>
/// <param name="First">The smaller vertex id.</param>
/// <param name="Second">The larger vertex id.</param>
public sealed record CoincidentVertices(int First, int Second) : Violation;

/// <summary>A vertex would lie inside an edge it is not an endpoint of.</summary>
/// <param name="Vertex">The vertex.</param>
/// <param name="Edge">The edge.</param>
public sealed record VertexInsideEdge(int Vertex, Edge Edge) : Violation;

/// <summary>A coordinate has more decimals than the graph's precision.</summary>
/// <param name="Vertex">The vertex.</param>
public sealed record PrecisionExceeded(int Vertex) : Violation;

/// <summary>A coordinate is too large: its scaled value would exceed <c>2^126 − 1</c> (MODEL.md §8.2).</summary>
/// <param name="Vertex">The vertex.</param>
public sealed record CoordinateOutOfRange(int Vertex) : Violation;

/// <summary>An edge would join a vertex to itself.</summary>
/// <param name="Vertex">The vertex.</param>
public sealed record SelfLoop(int Vertex) : Violation;

/// <summary>The edge already exists.</summary>
/// <param name="Edge">The edge, as named in the operation.</param>
public sealed record DuplicateEdge(Edge Edge) : Violation;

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
