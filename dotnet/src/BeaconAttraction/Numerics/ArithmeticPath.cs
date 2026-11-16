using System.Numerics;

namespace BeaconAttraction.Numerics;

/// <summary>The integer type a query computes with (MODEL.md §8.2).</summary>
internal enum ArithmeticPath
{
    /// <summary>Every predicate of the query fits in <see cref="Int128"/> (checked arithmetic).</summary>
    Int128,

    /// <summary>Some predicate may exceed <see cref="Int128"/>: compute with <see cref="BigInteger"/>.</summary>
    BigInteger,
}
