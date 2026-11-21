namespace BeaconAttraction.Validation;

/// <summary>
/// Compares vertices by their positions in a graph. A hash set of vertex ids with this
/// comparer can be searched by position (a span of scaled coordinates) through
/// <see cref="HashSet{T}.GetAlternateLookup{TAlternate}"/>, so the set holds no copy of the
/// coordinates. A vertex's hash is that of its current position: it must leave the set
/// before it moves.
/// </summary>
internal sealed class PositionComparer(GeometricGraph graph) : IEqualityComparer<int>, IAlternateEqualityComparer<ReadOnlySpan<Int128>, int>
{
    public bool Equals(int u, int v) => graph.ScaledCoordinates(u).SequenceEqual(graph.ScaledCoordinates(v));

    public int GetHashCode(int vertex) => Hash(graph.ScaledCoordinates(vertex));

    public bool Equals(ReadOnlySpan<Int128> position, int vertex) => position.SequenceEqual(graph.ScaledCoordinates(vertex));

    public int GetHashCode(ReadOnlySpan<Int128> position) => Hash(position);

    /// <summary>Not supported: vertices are added to the set by id, never by position.</summary>
    public int Create(ReadOnlySpan<Int128> position) => throw new NotSupportedException("Vertices are added by id.");

    private static int Hash(ReadOnlySpan<Int128> position)
    {
        var hash = new HashCode();
        foreach (var coordinate in position)
        {
            hash.Add(coordinate);
        }

        return hash.ToHashCode();
    }
}
