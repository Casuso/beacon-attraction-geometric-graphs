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
/// <item><b>Prune and swaps</b> (<see cref="CoverCleanup"/>): the chosen sets that the others
/// make redundant are removed, and a set of the pool that makes two or more sets of the cover
/// redundant replaces them, until no set of the pool does.</item>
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
    }

    /// <summary>The sets of the cover, ascending.</summary>
    public List<int> Run()
    {
        var chosen = ChooseGreedily();
        if (chosen.Count == 1)
        {
            return chosen;   // one set alone: nothing to prune, and nothing to swap it for
        }

        var cleanup = new CoverCleanup(_pool, _count, _token);
        return cleanup.Run(chosen);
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
}
