using System.Collections;
using System.Numerics;

namespace BeaconAttraction;

/// <summary>
/// A set of the numbers <c>0</c> to <c>capacity − 1</c>, one bit per number in 64-bit words.
/// The set cover keeps its sets this way, as sets of elements, and its sets of sets too, so an
/// intersection or a count costs <c>capacity / 64</c> word operations. It enumerates its
/// numbers in ascending order.
/// </summary>
/// <remarks>
/// The sets that combine two sets read them word by word, so both must have the same
/// capacity. Enumerating reads the words as it goes: a set must not change while it is
/// enumerated.
/// </remarks>
internal sealed class BitSet : IEnumerable<int>
{
    private readonly ulong[] _words;

    /// <summary>An empty set of numbers below <paramref name="capacity"/>.</summary>
    public BitSet(int capacity)
        : this(capacity, new ulong[(capacity + 63) / 64])
    {
    }

    private BitSet(int capacity, ulong[] words)
    {
        Capacity = capacity;
        _words = words;
    }

    /// <summary>The numbers the set can hold are below this.</summary>
    public int Capacity { get; }

    /// <summary>How many numbers the set holds.</summary>
    public int Count => _words.Sum(BitOperations.PopCount);

    /// <summary>Whether the set holds no number.</summary>
    public bool IsEmpty => _words.All(word => word == 0);

    /// <summary>The set of every number below <paramref name="capacity"/>.</summary>
    public static BitSet All(int capacity)
    {
        var set = new BitSet(capacity);
        for (var number = 0; number < capacity; number++)
        {
            set.Add(number);
        }

        return set;
    }

    /// <summary>Whether <paramref name="number"/> is in the set.</summary>
    public bool Contains(int number) => (_words[number / 64] & Bit(number)) != 0;

    /// <summary>Adds <paramref name="number"/>. Returns <see langword="false"/> if it was already in the set.</summary>
    public bool Add(int number)
    {
        if (Contains(number))
        {
            return false;
        }

        _words[number / 64] |= Bit(number);
        return true;
    }

    /// <summary>Removes <paramref name="number"/>. Returns <see langword="false"/> if it was not in the set.</summary>
    public bool Remove(int number)
    {
        if (!Contains(number))
        {
            return false;
        }

        _words[number / 64] &= ~Bit(number);
        return true;
    }

    /// <summary>A copy of the set.</summary>
    public BitSet Copy() => new(Capacity, [.. _words]);

    /// <summary>A new set of the numbers in both this set and <paramref name="other"/>.</summary>
    public BitSet Intersection(BitSet other)
    {
        var words = new ulong[_words.Length];
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = _words[i] & other._words[i];
        }

        return new BitSet(Capacity, words);
    }

    /// <summary>A new set of the numbers in this set but not in <paramref name="other"/>.</summary>
    public BitSet Difference(BitSet other)
    {
        var words = new ulong[_words.Length];
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = _words[i] & ~other._words[i];
        }

        return new BitSet(Capacity, words);
    }

    /// <summary>Adds every number of <paramref name="other"/>.</summary>
    public void UnionWith(BitSet other)
    {
        for (var i = 0; i < _words.Length; i++)
        {
            _words[i] |= other._words[i];
        }
    }

    /// <summary>Removes every number of <paramref name="other"/>.</summary>
    public void ExceptWith(BitSet other)
    {
        for (var i = 0; i < _words.Length; i++)
        {
            _words[i] &= ~other._words[i];
        }
    }

    /// <summary>How many numbers are in both this set and <paramref name="other"/>, without building that set.</summary>
    public int CountIntersection(BitSet other)
    {
        var count = 0;
        for (var i = 0; i < _words.Length; i++)
        {
            count += BitOperations.PopCount(_words[i] & other._words[i]);
        }

        return count;
    }

    /// <summary>Whether this set and <paramref name="other"/> have a number in common.</summary>
    public bool Overlaps(BitSet other)
    {
        for (var i = 0; i < _words.Length; i++)
        {
            if ((_words[i] & other._words[i]) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether every number of this set is in <paramref name="other"/>.</summary>
    public bool IsSubsetOf(BitSet other)
    {
        for (var i = 0; i < _words.Length; i++)
        {
            if ((_words[i] & ~other._words[i]) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The numbers of the set, ascending.</summary>
    public IEnumerator<int> GetEnumerator()
    {
        for (var i = 0; i < _words.Length; i++)
        {
            var word = _words[i];
            while (word != 0)
            {
                yield return (i * 64) + BitOperations.TrailingZeroCount(word);
                word &= word - 1;   // clears the lowest bit set
            }
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The bit of <paramref name="number"/> within its word.</summary>
    private static ulong Bit(int number) => 1UL << (number % 64);
}
