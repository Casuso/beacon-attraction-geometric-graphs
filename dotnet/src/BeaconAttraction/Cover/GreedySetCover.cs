using System.Diagnostics;

namespace BeaconAttraction;

/// <summary>
/// A greedy set cover that computes only some of its sets, chosen as it goes (MODEL.md §9,
/// "Greedy cover algorithm"): sets and elements numbered <c>0</c> to <c>n − 1</c>. The sets
/// computed so far are the <b>pool</b>.
/// <list type="number">
/// <item><b>Rounds.</b> Each round takes the first uncovered element of a given order, the
/// seed. It adds to the pool the sets known to cover the seed and
/// <see cref="RandomSetsPerRound"/> sets drawn at random, and chooses the pool's set that covers
/// the most uncovered elements.</item>
/// <item><b>Prune.</b> The chosen sets that the others make redundant are removed, from the last
/// chosen to the first.</item>
/// <item><b>Swaps.</b> A set of the pool that makes two or more sets of the cover redundant
/// replaces them, until no set of the pool does.</item>
/// </list>
/// </summary>
/// <remarks>
/// For a component of the graph, set <c>i</c> is the attracted set of its vertex <c>i</c>,
/// element <c>i</c> is that vertex, the order is by out-degree, and the sets known to cover an
/// element are those of the vertex itself and of its out-neighbors (<see cref="GreedyCovers"/>),
/// but nothing here depends on that. The pool's sets are kept to the end, since the swaps need
/// them: they are most of the memory the cover takes.
/// </remarks>
internal sealed class GreedySetCover
{
    /// <summary>The sets drawn at random in each round: <c>k</c> in MODEL.md §9.</summary>
    public const int RandomSetsPerRound = 16;

    /// <summary>The order of the greedy's choice: the larger gain first, then the smaller set number.</summary>
    private static readonly Comparer<(int Gain, int Set)> _largestGainFirst = Comparer<(int Gain, int Set)>.Create(
        (x, y) =>
        {
            if (x.Gain != y.Gain)
            {
                return y.Gain.CompareTo(x.Gain);
            }

            return x.Set.CompareTo(y.Set);
        });

    private readonly int _count;
    private readonly int[] _order;
    private readonly Func<int, IEnumerable<int>> _setsKnownToCover;
    private readonly Func<int[], int[][]> _computeSets;
    private readonly CancellationToken _token;
    private readonly SplitMix64 _random = new(0);

    /// <summary>The pool: the elements of every set computed so far.</summary>
    private readonly Dictionary<int, int[]> _pool = [];

    /// <summary>The sets of the cover, from the prune on.</summary>
    private readonly BitSet _cover;

    /// <summary>
    /// <c>_coveringSets[element]</c>: the sets of the cover that cover the element, from the prune
    /// on. Read through <see cref="CoveringSets"/>, which makes each list when first needed.
    /// </summary>
    private readonly List<int>?[] _coveringSets;

    /// <summary>
    /// <c>_coveredAlone[set]</c>, for a set of the cover: how many elements it covers that no
    /// other set of the cover covers. The set is redundant when there are none.
    /// </summary>
    private readonly int[] _coveredAlone;

    /// <param name="count">The number of sets, and of elements: <c>n</c>.</param>
    /// <param name="order">Every element, in the order the rounds take their seeds.</param>
    /// <param name="setsKnownToCover">
    /// Some sets known to cover an element, at least one, which the round of a seed adds to the
    /// pool. Each round covers at least one element because of them.
    /// </param>
    /// <param name="computeSets">
    /// The elements of each of the given sets, aligned with them. It is called once per round,
    /// with the sets the round adds to the pool, so it can compute them in parallel.
    /// </param>
    /// <param name="token">Cancels the cover: it then throws.</param>
    public GreedySetCover(
        int count,
        int[] order,
        Func<int, IEnumerable<int>> setsKnownToCover,
        Func<int[], int[][]> computeSets,
        CancellationToken token)
    {
        _count = count;
        _order = order;
        _setsKnownToCover = setsKnownToCover;
        _computeSets = computeSets;
        _token = token;
        _cover = new BitSet(count);
        _coveringSets = new List<int>?[count];
        _coveredAlone = new int[count];
    }

    /// <summary>The sets of the cover, ascending.</summary>
    public List<int> Run()
    {
        var chosen = ChooseGreedily();
        if (chosen.Count == 1)
        {
            return chosen;   // one set alone: nothing to prune, and nothing to swap it for
        }

        foreach (var set in chosen)
        {
            AddToCover(set);
        }

        Prune(chosen);
        Swap();
        return [.. _cover];
    }

    /// <summary>
    /// The rounds, until every element is covered (MODEL.md §9, step 4). Returns the sets
    /// chosen, in the order chosen.
    /// </summary>
    private List<int> ChooseGreedily()
    {
        var uncovered = BitSet.All(_count);
        var uncoveredCount = _count;

        // The pool's sets that may still cover an uncovered element, by their gain when last
        // counted (the uncovered elements they cover). Gains only shrink as elements get
        // covered, so a counted gain is never below the set's gain now.
        var byGain = new PriorityQueue<int, (int Gain, int Set)>(_largestGainFirst);

        var chosen = new List<int>();
        var next = 0;   // where the seed is in the order: every element before it is covered
        while (uncoveredCount > 0)
        {
            _token.ThrowIfCancellationRequested();
            while (!uncovered.Contains(_order[next]))
            {
                next++;
            }

            var seed = _order[next];
            var candidates = new List<int>(_setsKnownToCover(seed));
            for (var i = 0; i < RandomSetsPerRound; i++)
            {
                candidates.Add(_random.NextBelow(_count));
            }

            foreach (var set in AddToPool(candidates))
            {
                var gain = Gain(set, uncovered);
                if (gain > 0)
                {
                    byGain.Enqueue(set, (gain, set));
                }
            }

            var best = TakeBest(byGain, uncovered);
            chosen.Add(best);
            foreach (var element in _pool[best])
            {
                if (uncovered.Remove(element))
                {
                    uncoveredCount--;
                }
            }

            // A seed still uncovered is the first uncovered element again: the next round's seed.
        }

        return chosen;
    }

    /// <summary>
    /// Computes the sets of <paramref name="candidates"/> that are not in the pool yet, all in
    /// one call, and adds them to it. Returns them.
    /// </summary>
    private int[] AddToPool(List<int> candidates)
    {
        var missing = candidates.Where(set => !_pool.ContainsKey(set)).Distinct().ToArray();
        var computed = _computeSets(missing);
        for (var i = 0; i < missing.Length; i++)
        {
            _pool.Add(missing[i], computed[i]);
        }

        return missing;
    }

    /// <summary>
    /// Takes out of <paramref name="byGain"/> the set that covers the most uncovered elements,
    /// the smallest number on ties. The first set in the queue is that set once its gain,
    /// counted again, is still the gain it was queued with: no other set covers more than its
    /// own queued gain. A set whose gain has shrunk goes back in with its gain now, unless it
    /// covers nothing uncovered any more: it never will again.
    /// </summary>
    private int TakeBest(PriorityQueue<int, (int Gain, int Set)> byGain, BitSet uncovered)
    {
        while (byGain.TryDequeue(out var set, out var queued))
        {
            var gain = Gain(set, uncovered);
            if (gain == queued.Gain)
            {
                return set;
            }

            if (gain > 0)
            {
                byGain.Enqueue(set, (gain, set));
            }
        }

        throw new UnreachableException("The seed is uncovered, and one of its known sets covers it.");
    }

    /// <summary>How many uncovered elements <paramref name="set"/> covers.</summary>
    private int Gain(int set, BitSet uncovered) => _pool[set].Count(uncovered.Contains);

    /// <summary>
    /// Removes each chosen set whose elements the other sets left all cover, from the last
    /// chosen to the first (MODEL.md §9, step 5).
    /// </summary>
    private void Prune(List<int> chosen)
    {
        for (var i = chosen.Count - 1; i >= 0; i--)
        {
            if (IsRedundant(chosen[i]))
            {
                RemoveFromCover(chosen[i]);
            }
        }
    }

    /// <summary>
    /// Walks the pool by set number, trying to swap each set outside the cover for two or more
    /// sets of it, and walks it again until a walk swaps nothing (MODEL.md §9, step 6). Each
    /// swap makes the cover smaller, so the walks end.
    /// </summary>
    private void Swap()
    {
        var pool = _pool.Keys.Order().ToArray();
        var swapped = true;
        while (swapped)
        {
            swapped = false;
            foreach (var set in pool)
            {
                _token.ThrowIfCancellationRequested();
                if (!_cover.Contains(set) && TrySwap(set))
                {
                    swapped = true;
                }
            }
        }
    }

    /// <summary>
    /// Swaps <paramref name="set"/>, outside the cover, for two or more sets of it, if it can:
    /// it joins the cover, and the sets it makes redundant leave it, by set number. Fewer than
    /// two leaving would not make the cover smaller, so then nothing changes. Returns whether
    /// the swap was made.
    /// </summary>
    /// <remarks>
    /// MODEL.md walks every set of the cover that shares an element with
    /// <paramref name="set"/>. This walk skips the sets that cannot become redundant, so the
    /// result is the same:
    /// <list type="bullet">
    /// <item>no set of the cover is redundant before <paramref name="set"/> joins: the prune and
    /// each swap see to that;</item>
    /// <item>once it joins, a set of the cover is redundant if <paramref name="set"/> holds every
    /// element that the set covered alone (<see cref="Replaceable"/>);</item>
    /// <item>a set leaving the cover never makes another one redundant.</item>
    /// </list>
    /// So only the replaceable sets are walked, and with fewer than two the cover is not touched.
    /// </remarks>
    private bool TrySwap(int set)
    {
        var replaceable = Replaceable(set);
        if (replaceable.Count < 2)
        {
            return false;
        }

        AddToCover(set);
        var removed = new List<int>();
        foreach (var other in replaceable)
        {
            if (IsRedundant(other))
            {
                RemoveFromCover(other);
                removed.Add(other);
            }
        }

        if (removed.Count < 2)
        {
            foreach (var other in removed)
            {
                AddToCover(other);
            }

            RemoveFromCover(set);
            return false;
        }

        return true;
    }

    /// <summary>
    /// The sets of the cover whose elements covered alone are all elements of
    /// <paramref name="set"/>, ascending: those that <paramref name="set"/> joining the cover
    /// makes redundant.
    /// </summary>
    private List<int> Replaceable(int set)
    {
        var held = new Dictionary<int, int>();   // for each set of the cover, how many of its elements covered alone `set` holds
        foreach (var element in _pool[set])
        {
            var covering = CoveringSets(element);
            if (covering.Count == 1)
            {
                held[covering[0]] = held.GetValueOrDefault(covering[0]) + 1;
            }
        }

        return [.. held.Where(pair => pair.Value == _coveredAlone[pair.Key]).Select(pair => pair.Key).Order()];
    }

    /// <summary>Whether every element of <paramref name="set"/>, a set of the cover, is covered by another set of the cover too.</summary>
    private bool IsRedundant(int set) => _coveredAlone[set] == 0;

    /// <summary>Adds <paramref name="set"/> to the cover: an element that one set covered alone is now shared.</summary>
    private void AddToCover(int set)
    {
        _cover.Add(set);
        foreach (var element in _pool[set])
        {
            var covering = CoveringSets(element);
            if (covering.Count == 1)
            {
                _coveredAlone[covering[0]]--;
            }

            covering.Add(set);
            if (covering.Count == 1)
            {
                _coveredAlone[set]++;
            }
        }
    }

    /// <summary>Removes <paramref name="set"/> from the cover: an element that it shared with one other set is now covered by that set alone.</summary>
    private void RemoveFromCover(int set)
    {
        _cover.Remove(set);
        foreach (var element in _pool[set])
        {
            var covering = CoveringSets(element);
            covering.Remove(set);
            if (covering.Count == 1)
            {
                _coveredAlone[covering[0]]++;
            }
        }

        _coveredAlone[set] = 0;
    }

    /// <summary>The sets of the cover that cover <paramref name="element"/>.</summary>
    private List<int> CoveringSets(int element) => _coveringSets[element] ??= [];
}
