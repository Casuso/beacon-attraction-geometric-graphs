namespace BeaconAttraction;

/// <summary>
/// The SplitMix64 pseudo-random generator (Steele, Lea and Flood, 2014), as specified for the
/// random draws of the greedy cover (MODEL.md §9, "Random draws"). Every language computes the
/// same numbers from the same state, which <see cref="System.Random"/> does not promise.
/// </summary>
/// <param name="state">The starting state: 0 for each component of the greedy cover.</param>
internal sealed class SplitMix64(ulong state)
{
    private ulong _state = state;

    /// <summary>The next 64-bit output. The arithmetic wraps around, modulo 2⁶⁴.</summary>
    public ulong Next()
    {
        unchecked
        {
            _state += 0x9E3779B97F4A7C15;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }
    }

    /// <summary>A number from 0 to <paramref name="count"/> − 1: the next output modulo <paramref name="count"/>.</summary>
    public int NextBelow(int count) => (int)(Next() % (ulong)count);
}
