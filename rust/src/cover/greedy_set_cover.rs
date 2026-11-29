//! A greedy set cover that computes only some of its sets (MODEL.md §9, "Greedy cover
//! algorithm"; C#'s `GreedySetCover`).

use std::cmp::Reverse;
use std::collections::{BinaryHeap, HashMap};

use super::bit_set::BitSet;
use super::cover_cleanup::CoverCleanup;
use super::split_mix_64::SplitMix64;
use crate::parallelism::parallel_loop::check;
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// The sets drawn at random in each round: `k` in MODEL.md §9.
pub(crate) const RANDOM_SETS_PER_ROUND: usize = 16;

/// A greedy set cover that computes only some of its sets, chosen as it goes: sets and elements
/// numbered `0` to `n − 1`. The sets computed so far are the **pool**.
///
/// 1. **Rounds.** Each round takes the first uncovered element of a given order, the seed. It
///    adds to the pool the sets known to cover the seed and [`RANDOM_SETS_PER_ROUND`] sets drawn
///    at random, and chooses the pool's set that covers the most uncovered elements.
/// 2. **Prune and swaps** (`CoverCleanup`): the chosen sets that the others make redundant are
///    removed, and a set of the pool that makes two or more sets of the cover redundant replaces
///    them, until no set of the pool does.
///
/// For a component of the graph, set `i` is the attracted set of its vertex `i`, element `i` is
/// that vertex, the order is by out-degree, and the sets known to cover an element are those of
/// the vertex itself and of its out-neighbors (`greedy_covers`), but nothing here depends on
/// that. The pool's sets are kept to the end, since the swaps need them: they are most of the
/// memory the cover takes.
pub(crate) struct GreedySetCover<'a, KnownToCover, ComputeSets> {
    /// `n`: the number of sets, and of elements.
    count: usize,
    /// Every element, in the order the rounds take their seeds.
    order: Vec<usize>,
    /// Some sets known to cover an element, at least one, which the round of a seed adds to the
    /// pool. Each round covers at least one element because of them.
    sets_known_to_cover: KnownToCover,
    /// The elements of each of the given sets, aligned with them. It is called once per round,
    /// with the sets the round adds to the pool, so it can compute them in parallel.
    compute_sets: ComputeSets,
    /// Its token, if any, cancels the cover: checked at each round and each swap.
    parallel: Option<&'a ParallelOptions>,
    random: SplitMix64,
    /// The pool: the elements of every set computed so far.
    pool: HashMap<usize, Vec<usize>>,
}

impl<'a, KnownToCover, ComputeSets> GreedySetCover<'a, KnownToCover, ComputeSets>
where
    KnownToCover: Fn(usize) -> Vec<usize>,
    ComputeSets: FnMut(&[usize]) -> Result<Vec<Vec<usize>>, Cancelled>,
{
    pub(crate) fn new(
        count: usize,
        order: Vec<usize>,
        sets_known_to_cover: KnownToCover,
        compute_sets: ComputeSets,
        parallel: Option<&'a ParallelOptions>,
    ) -> GreedySetCover<'a, KnownToCover, ComputeSets> {
        GreedySetCover {
            count,
            order,
            sets_known_to_cover,
            compute_sets,
            parallel,
            random: SplitMix64::new(0),
            pool: HashMap::new(),
        }
    }

    /// The sets of the cover, ascending.
    pub(crate) fn run(mut self) -> Result<Vec<usize>, Cancelled> {
        let chosen = self.choose_greedily()?;
        if chosen.len() == 1 {
            return Ok(chosen); // one set alone: nothing to prune, and nothing to swap it for
        }
        CoverCleanup::new(&self.pool, self.count, self.parallel).run(&chosen)
    }

    /// The rounds, until every element is covered (MODEL.md §9, step 4). Returns the sets chosen,
    /// in the order chosen.
    fn choose_greedily(&mut self) -> Result<Vec<usize>, Cancelled> {
        let mut uncovered = BitSet::all(self.count);
        let mut uncovered_count = self.count;
        // The pool's sets that may still cover an uncovered element, by their gain when last
        // counted (the uncovered elements they cover): the largest gain first, then the smallest
        // set number. Gains only shrink as elements get covered, so a counted gain is never below
        // the set's gain now.
        let mut by_gain: BinaryHeap<(usize, Reverse<usize>)> = BinaryHeap::new();
        let mut chosen = Vec::new();
        let mut next = 0; // where the seed is in the order: every element before it is covered

        while uncovered_count > 0 {
            check(self.parallel)?;
            while !uncovered.contains(self.order[next]) {
                next += 1;
            }
            let seed = self.order[next];
            let mut candidates = (self.sets_known_to_cover)(seed);
            for _ in 0..RANDOM_SETS_PER_ROUND {
                candidates.push(self.random.next_below(self.count));
            }
            for set in self.add_to_pool(&candidates)? {
                let gain = self.gain(set, &uncovered);
                if gain > 0 {
                    by_gain.push((gain, Reverse(set)));
                }
            }

            let best = self.take_best(&mut by_gain, &uncovered);
            chosen.push(best);
            for &element in &self.pool[&best] {
                if uncovered.remove(element) {
                    uncovered_count -= 1;
                }
            }
            // A seed still uncovered is the first uncovered element again: the next round's seed.
        }
        Ok(chosen)
    }

    /// Computes the sets of `candidates` that are not in the pool yet, all in one call, and adds
    /// them to it. Returns them, in the order they first appear.
    fn add_to_pool(&mut self, candidates: &[usize]) -> Result<Vec<usize>, Cancelled> {
        let mut missing: Vec<usize> = Vec::new();
        for &set in candidates {
            if !self.pool.contains_key(&set) && !missing.contains(&set) {
                missing.push(set);
            }
        }
        let computed = (self.compute_sets)(&missing)?;
        for (&set, elements) in missing.iter().zip(computed) {
            self.pool.insert(set, elements);
        }
        Ok(missing)
    }

    /// Takes out of `by_gain` the set that covers the most uncovered elements, the smallest number
    /// on ties. The first set in the queue is that set once its gain, counted again, is still the
    /// gain it was queued with: no other set covers more than its own queued gain. A set whose
    /// gain has shrunk goes back in with its gain now, unless it covers nothing uncovered any
    /// more: it never will again.
    fn take_best(
        &self,
        by_gain: &mut BinaryHeap<(usize, Reverse<usize>)>,
        uncovered: &BitSet,
    ) -> usize {
        while let Some((queued, Reverse(set))) = by_gain.pop() {
            let gain = self.gain(set, uncovered);
            if gain == queued {
                return set;
            }
            if gain > 0 {
                by_gain.push((gain, Reverse(set)));
            }
        }
        unreachable!("the seed is uncovered, and one of its known sets covers it")
    }

    /// How many uncovered elements `set` covers.
    fn gain(&self, set: usize, uncovered: &BitSet) -> usize {
        self.pool[&set]
            .iter()
            .filter(|&&element| uncovered.contains(element))
            .count()
    }
}
