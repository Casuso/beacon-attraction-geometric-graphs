using System.Diagnostics;

namespace BeaconAttraction;

/// <summary>
/// A minimum cover of one part of a reduced <see cref="SetCover"/>, by branch and bound
/// (MODEL.md §9). Every cover holds a set that covers each element, so the search takes the
/// uncovered element covered by the fewest sets and tries each of them in turn. A branch is cut
/// when its sets and a lower bound on those it still needs cannot beat the best cover found so
/// far, which starts as the greedy cover, pruned and swapped (<see cref="CoverCleanup"/>).
/// </summary>
internal sealed class CoverSearch
{
    private readonly BitSet[] _covered;
    private readonly BitSet[] _coveredBy;
    private readonly BitSet _elements;
    private readonly BitSet _sets;
    private readonly long _start;
    private readonly TimeSpan _timeLimit;
    private readonly CancellationToken _token;

    private List<int> _best = [];
    private int _rootLowerBound;
    private bool _timeIsUp;

    /// <param name="setCover">The reduced set cover, for the elements of each set and the sets of each element.</param>
    /// <param name="elements">The part's elements, all still to cover.</param>
    /// <param name="sets">The part's sets: the candidates that cover its elements.</param>
    /// <param name="start">When the cover query began, as a <see cref="Stopwatch"/> timestamp.</param>
    /// <param name="timeLimit">How long after <paramref name="start"/> the search stops.</param>
    /// <param name="token">Cancels the search: it then throws.</param>
    public CoverSearch(
        SetCover setCover, BitSet elements, BitSet sets, long start, TimeSpan timeLimit, CancellationToken token)
    {
        _covered = setCover.Covered;
        _coveredBy = setCover.CoveredBy;
        _elements = elements;
        _sets = sets;
        _start = start;
        _timeLimit = timeLimit;
        _token = token;
    }

    /// <summary>
    /// The best cover of the part found, and a lower bound on the size of its minimum cover:
    /// that size itself, unless the time limit stopped the search first.
    /// </summary>
    public (List<int> Sets, int LowerBound) Run()
    {
        _best = StartingCover();
        _rootLowerBound = LowerBound(_elements, _sets);
        if (_best.Count > _rootLowerBound)
        {
            Search(_elements, _sets, []);
        }

        if (_timeIsUp)
        {
            return (_best, _rootLowerBound);
        }

        return (_best, _best.Count);
    }

    /// <summary>
    /// Searches the covers that add sets of <paramref name="allowed"/> to
    /// <paramref name="chosen"/>, keeping any that beats the best so far.
    /// </summary>
    /// <param name="uncovered">The part's elements that the chosen sets do not cover.</param>
    /// <param name="allowed">The sets this branch may still add. It is not changed.</param>
    /// <param name="chosen">The sets of this branch so far.</param>
    private void Search(BitSet uncovered, BitSet allowed, List<int> chosen)
    {
        _token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(_start) >= _timeLimit)
        {
            _timeIsUp = true;
            return;
        }

        if (uncovered.IsEmpty)
        {
            if (chosen.Count < _best.Count)
            {
                _best = [.. chosen];
            }

            return;
        }

        var element = uncovered.MinBy(element => _coveredBy[element].CountIntersection(allowed));
        var options = _coveredBy[element].Intersection(allowed);
        if (options.IsEmpty)
        {
            return;   // this branch left out every set that covers the element
        }

        if (chosen.Count + LowerBound(uncovered, allowed) >= _best.Count)
        {
            return;   // it cannot beat the best cover
        }

        // The sets that cover the most uncovered elements first (the sort is stable, so ties
        // keep ascending numbers). Each later branch leaves out the sets tried before it: the
        // covers with them were searched already.
        var remaining = allowed.Copy();
        foreach (var set in options.OrderByDescending(set => _covered[set].CountIntersection(uncovered)))
        {
            remaining.Remove(set);
            chosen.Add(set);
            var stillUncovered = uncovered.Difference(_covered[set]);
            Search(stillUncovered, remaining, chosen);
            chosen.RemoveAt(chosen.Count - 1);
            if (_timeIsUp || _best.Count == _rootLowerBound)
            {
                return;   // out of time, or the best cover is proven minimum
            }
        }
    }

    /// <summary>
    /// The first best cover of the search: the greedy cover, pruned and swapped, with the part's
    /// sets as the pool and its elements as the ones to cover. The fewer its sets, the more
    /// branches the search cuts.
    /// </summary>
    private List<int> StartingCover()
    {
        var greedy = Greedy();
        var pool = _sets.ToDictionary(set => set, set => _covered[set].Intersection(_elements).ToArray());
        var cleanup = new CoverCleanup(pool, _elements.Capacity, _token);
        return cleanup.Run(greedy);
    }

    /// <summary>
    /// The greedy cover of the part: repeatedly the set that covers the most uncovered elements,
    /// the smallest number on ties.
    /// </summary>
    private List<int> Greedy()
    {
        var uncovered = _elements.Copy();
        var cover = new List<int>();
        while (!uncovered.IsEmpty)
        {
            var set = _sets.MaxBy(set => _covered[set].CountIntersection(uncovered));   // the first maximum
            cover.Add(set);
            uncovered.ExceptWith(_covered[set]);
        }

        return cover;
    }

    /// <summary>
    /// A lower bound on the number of sets of <paramref name="allowed"/> that cover
    /// <paramref name="uncovered"/>, the larger of two. Each uncovered element must be in a set
    /// of <paramref name="allowed"/>.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Volume: no set covers more uncovered elements than the one that covers the most, so
    /// at least the uncovered elements divided by that number are needed, rounded up.</item>
    /// <item>Packing: elements that share no set need a set each. They are packed greedily, the
    /// elements covered by the fewest sets first.</item>
    /// </list>
    /// </remarks>
    private int LowerBound(BitSet uncovered, BitSet allowed)
    {
        var largestGain = allowed.Max(set => _covered[set].CountIntersection(uncovered));
        var volume = (uncovered.Count + largestGain - 1) / largestGain;

        var packing = 0;
        var taken = new BitSet(allowed.Capacity);   // the sets that cover the elements packed so far
        foreach (var element in uncovered.OrderBy(element => _coveredBy[element].CountIntersection(allowed)))
        {
            var sets = _coveredBy[element].Intersection(allowed);
            if (!sets.Overlaps(taken))
            {
                packing++;
                taken.UnionWith(sets);
            }
        }

        return Math.Max(volume, packing);
    }
}
