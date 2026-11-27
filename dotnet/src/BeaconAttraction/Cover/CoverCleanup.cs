namespace BeaconAttraction;

/// <summary>
/// The prune and the swaps of a set cover (MODEL.md §9, "Greedy cover algorithm", steps 5 and
/// 6): the sets that the others make redundant leave the cover, last chosen first, and a set of
/// the pool that makes two or more sets of the cover redundant replaces them, until no set of
/// the pool does. The greedy cover cleans up its rounds' cover this way
/// (<see cref="GreedySetCover"/>), and the exact search its starting cover
/// (<see cref="CoverSearch"/>).
/// </summary>
/// <remarks>
/// It keeps, for each element, the sets of the cover that cover it, and for each set of the
/// cover, how many elements it covers alone. A set is redundant when it covers none alone, and
/// a set of the pool can only replace the sets whose elements covered alone it holds, so most
/// sets of the pool are ruled out by reading those counts, without touching the cover.
/// </remarks>
internal sealed class CoverCleanup
{
    private readonly IReadOnlyDictionary<int, int[]> _pool;
    private readonly CancellationToken _token;

    /// <summary>The sets of the cover.</summary>
    private readonly BitSet _cover;

    /// <summary>
    /// <c>_coveringSets[element]</c>: the sets of the cover that cover the element. Read through
    /// <see cref="CoveringSets"/>, which makes each list when first needed.
    /// </summary>
    private readonly List<int>?[] _coveringSets;

    /// <summary>
    /// <c>_coveredAlone[set]</c>, for a set of the cover: how many elements it covers that no
    /// other set of the cover covers. The set is redundant when there are none.
    /// </summary>
    private readonly int[] _coveredAlone;

    /// <param name="pool">
    /// The sets a cover may use, each with the elements it covers; the swaps walk them in
    /// ascending order.
    /// </param>
    /// <param name="count">The sets and the elements are numbered below this.</param>
    /// <param name="token">Cancels the swaps: they then throw.</param>
    public CoverCleanup(IReadOnlyDictionary<int, int[]> pool, int count, CancellationToken token)
    {
        _pool = pool;
        _token = token;
        _cover = new BitSet(count);
        _coveringSets = new List<int>?[count];
        _coveredAlone = new int[count];
    }

    /// <summary>
    /// The cover <paramref name="chosen"/>, sets of the pool in the order they were chosen,
    /// pruned and then swapped. Returns its sets, ascending.
    /// </summary>
    public List<int> Run(List<int> chosen)
    {
        foreach (var set in chosen)
        {
            AddToCover(set);
        }

        Prune(chosen);
        Swap();
        return [.. _cover];
    }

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
