namespace BeaconAttraction;

/// <summary>
/// A set cover (MODEL.md §9): sets numbered <c>0</c> to <c>n − 1</c> over elements numbered
/// <c>0</c> to <c>n − 1</c>, every element in some set. The reductions come first: they choose
/// the sets that every minimum cover needs, and set aside the sets and elements that a minimum
/// cover can do without. What is left splits into independent parts, each searched on its own
/// (<see cref="CoverSearch"/>).
/// </summary>
/// <remarks>
/// None of the reductions changes the size of a minimum cover: the chosen sets together with a
/// minimum cover of each part make a minimum cover. For a component of the graph, set <c>i</c>
/// is the attracted set of its vertex <c>i</c> and element <c>i</c> is that vertex
/// (<see cref="MinimumCovers"/>), but nothing here depends on that.
/// </remarks>
internal sealed class SetCover
{
    /// <summary>The set cover before any reduction: every set is a candidate, and every element is still to cover.</summary>
    /// <param name="covered">The elements of each set.</param>
    public SetCover(BitSet[] covered)
    {
        var n = covered.Length;
        Covered = covered;
        CoveredBy = [.. Enumerable.Range(0, n).Select(_ => new BitSet(n))];
        for (var set = 0; set < n; set++)
        {
            foreach (var element in covered[set])
            {
                CoveredBy[element].Add(set);
            }
        }

        Candidates = BitSet.All(n);
        ToCover = BitSet.All(n);
    }

    /// <summary><c>Covered[set]</c>: the elements the set covers.</summary>
    public BitSet[] Covered { get; }

    /// <summary><c>CoveredBy[element]</c>: the sets that cover the element.</summary>
    public BitSet[] CoveredBy { get; }

    /// <summary>The sets a minimum cover can still use.</summary>
    public BitSet Candidates { get; }

    /// <summary>
    /// The elements still to cover. An element set aside by the reductions is not in it: any
    /// cover of the others covers it too.
    /// </summary>
    public BitSet ToCover { get; }

    /// <summary>The sets the reductions chose: every minimum cover of what is left needs them.</summary>
    public List<int> Chosen { get; } = [];

    /// <summary>
    /// Applies the three reductions until none changes anything: forced sets, dominated sets and
    /// dominated elements.
    /// </summary>
    public void Reduce(CancellationToken token)
    {
        var changed = true;
        while (changed)
        {
            token.ThrowIfCancellationRequested();
            changed = ChooseForcedSets();
            changed |= DropDominatedSets();
            changed |= DropDominatedElements();
        }
    }

    /// <summary>
    /// The elements still to cover, in groups that share no candidate set, each with the
    /// candidates that cover its elements. Covering each group with its own candidates covers
    /// them all, and the minimum covers of the groups add up.
    /// </summary>
    public List<(BitSet Elements, BitSet Sets)> Parts()
    {
        var n = Covered.Length;
        var parts = new List<(BitSet Elements, BitSet Sets)>();
        var left = ToCover.Copy();
        while (!left.IsEmpty)
        {
            // A search from one element, through the sets that cover it to the elements they cover.
            var elements = new BitSet(n);
            var sets = new BitSet(n);
            var start = left.First();
            left.Remove(start);
            elements.Add(start);
            var stack = new Stack<int>([start]);
            while (stack.TryPop(out var element))
            {
                foreach (var set in CoveredBy[element].Intersection(Candidates))
                {
                    if (!sets.Add(set))
                    {
                        continue;
                    }

                    foreach (var other in Covered[set].Intersection(left))
                    {
                        left.Remove(other);
                        elements.Add(other);
                        stack.Push(other);
                    }
                }
            }

            parts.Add((elements, sets));
        }

        return parts;
    }

    /// <summary>
    /// Chooses each set that is the only candidate covering an element still to cover: every
    /// cover needs it.
    /// </summary>
    private bool ChooseForcedSets()
    {
        var changed = false;
        foreach (var element in ToCover.ToArray())
        {
            if (!ToCover.Contains(element))
            {
                continue;   // covered by a set chosen in this pass
            }

            var sets = CoveredBy[element].Intersection(Candidates);
            if (sets.Count == 1)
            {
                Choose(sets.First());
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>
    /// Drops each candidate whose elements still to cover another candidate also covers: in any
    /// cover, the other can take its place, so some minimum cover does without it. Of two
    /// candidates that cover the same elements, the larger number is dropped.
    /// </summary>
    private bool DropDominatedSets()
    {
        var coveringCounts = new int[Covered.Length];
        foreach (var element in ToCover)
        {
            coveringCounts[element] = CoveredBy[element].CountIntersection(Candidates);
        }

        var changed = false;
        foreach (var set in Candidates.ToArray())
        {
            if (IsDominatedSet(set, coveringCounts))
            {
                Candidates.Remove(set);
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>Whether another candidate covers every element still to cover that <paramref name="set"/> covers.</summary>
    /// <param name="set">The candidate.</param>
    /// <param name="coveringCounts">
    /// The number of candidates that cover each element still to cover, counted at the start of
    /// the pass. It only guides the choice below, so it may be out of date.
    /// </param>
    private bool IsDominatedSet(int set, int[] coveringCounts)
    {
        var gain = Covered[set].Intersection(ToCover);
        if (gain.IsEmpty)
        {
            return true;   // it covers nothing still to cover
        }

        // A set that covers all of the gain covers each of its elements, so only the sets that
        // cover one of them need checking: any element would do, and the one with the fewest
        // leaves the fewest.
        var element = gain.MinBy(element => coveringCounts[element]);
        foreach (var other in CoveredBy[element].Intersection(Candidates))
        {
            if (other == set)
            {
                continue;
            }

            var otherGain = Covered[other].Intersection(ToCover);
            if (gain.IsSubsetOf(otherGain) && (otherGain.Count > gain.Count || other < set))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Sets aside each element still to cover whose candidate sets include all those of another
    /// such element: whatever covers the other covers it. Of two elements covered by the same
    /// sets, the larger number is set aside.
    /// </summary>
    private bool DropDominatedElements()
    {
        var gains = new int[Covered.Length];
        foreach (var set in Candidates)
        {
            gains[set] = Covered[set].CountIntersection(ToCover);
        }

        var changed = false;
        foreach (var element in ToCover.ToArray())
        {
            if (!ToCover.Contains(element))
            {
                continue;   // set aside in this pass
            }

            // An element covered by every set that covers this one is in each of those sets, so
            // only the elements of one need checking: any set would do, and the one with the
            // smallest gain (counted at the start of the pass) leaves the fewest.
            var sets = CoveredBy[element].Intersection(Candidates);
            var smallest = sets.MinBy(set => gains[set]);
            foreach (var other in Covered[smallest].Intersection(ToCover))
            {
                if (other == element)
                {
                    continue;
                }

                var otherSets = CoveredBy[other].Intersection(Candidates);
                if (sets.IsSubsetOf(otherSets) && (otherSets.Count > sets.Count || other > element))
                {
                    ToCover.Remove(other);
                    changed = true;
                }
            }
        }

        return changed;
    }

    /// <summary>Puts <paramref name="set"/> in the cover: its elements are covered.</summary>
    private void Choose(int set)
    {
        Chosen.Add(set);
        Candidates.Remove(set);
        ToCover.ExceptWith(Covered[set]);
    }
}
