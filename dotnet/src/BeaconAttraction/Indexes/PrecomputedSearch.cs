using System.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>
/// The steps toward one beacon, looked up in its row of a <see cref="PrecomputedIndex"/>. It
/// computes nothing, so <typeparamref name="T"/> is unused: the arithmetic was paid when the
/// row was built.
/// </summary>
internal sealed class PrecomputedSearch<T>(int beacon, int[] row) : NeighborSearch<T>(beacon)
    where T : IBinaryInteger<T>
{
    public override Step Steepest(int u) => PrecomputedIndex.Decode(row[u]);
}
