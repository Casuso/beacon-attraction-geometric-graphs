//! The prune and the swaps of a set cover (MODEL.md §9, "Greedy cover algorithm", steps 5 and 6;
//! C#'s `CoverCleanup`).

use std::collections::HashMap;

use super::bit_set::BitSet;
use crate::parallelism::parallel_loop::check;
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// The prune and the swaps of a set cover: the sets that the others make redundant leave the
/// cover, last chosen first, and a set of the pool that makes two or more sets of the cover
/// redundant replaces them, until no set of the pool does. The greedy cover cleans up its rounds'
/// cover this way (`GreedySetCover`), and the exact search its starting cover (`CoverSearch`).
///
/// It keeps, for each element, the sets of the cover that cover it, and for each set of the
/// cover, how many elements it covers alone. A set is redundant when it covers none alone, and a
/// set of the pool can only replace the sets whose elements covered alone it holds, so most sets
/// of the pool are ruled out by reading those counts, without touching the cover.
pub(crate) struct CoverCleanup<'a> {
    /// The sets a cover may use, each with the elements it covers.
    pool: &'a HashMap<usize, Vec<usize>>,
    /// The sets of the cover.
    cover: BitSet,
    /// `covering_sets[element]`: the sets of the cover that cover the element.
    covering_sets: Vec<Vec<usize>>,
    /// `covered_alone[set]`, for a set of the cover: how many elements it covers that no other
    /// set of the cover covers. The set is redundant when there are none.
    covered_alone: Vec<usize>,
    /// Its token, if any, cancels the swaps: checked before each one is tried.
    parallel: Option<&'a ParallelOptions>,
}

impl<'a> CoverCleanup<'a> {
    /// The cleanup of covers made of the sets of `pool`; the sets and the elements are numbered
    /// below `count`. The token of `parallel`, if any, cancels it.
    pub(crate) fn new(
        pool: &'a HashMap<usize, Vec<usize>>,
        count: usize,
        parallel: Option<&'a ParallelOptions>,
    ) -> CoverCleanup<'a> {
        CoverCleanup {
            pool,
            cover: BitSet::new(count),
            covering_sets: vec![Vec::new(); count],
            covered_alone: vec![0; count],
            parallel,
        }
    }

    /// The cover `chosen`, sets of the pool in the order they were chosen, pruned and then
    /// swapped. Returns its sets, ascending.
    pub(crate) fn run(mut self, chosen: &[usize]) -> Result<Vec<usize>, Cancelled> {
        for &set in chosen {
            self.add_to_cover(set);
        }
        self.prune(chosen);
        self.swap()?;
        Ok(self.cover.iter().collect())
    }

    /// Removes each chosen set whose elements the other sets left all cover, from the last chosen
    /// to the first (MODEL.md §9, step 5).
    fn prune(&mut self, chosen: &[usize]) {
        for &set in chosen.iter().rev() {
            if self.is_redundant(set) {
                self.remove_from_cover(set);
            }
        }
    }

    /// Walks the pool by set number, trying to swap each set outside the cover for two or more
    /// sets of it, and walks it again until a walk swaps nothing (MODEL.md §9, step 6). Each swap
    /// makes the cover smaller, so the walks end.
    fn swap(&mut self) -> Result<(), Cancelled> {
        let mut pool: Vec<usize> = self.pool.keys().copied().collect();
        pool.sort_unstable();
        let mut swapped = true;
        while swapped {
            swapped = false;
            for &set in &pool {
                check(self.parallel)?;
                if !self.cover.contains(set) && self.try_swap(set) {
                    swapped = true;
                }
            }
        }
        Ok(())
    }

    /// Swaps `set`, outside the cover, for two or more sets of it, if it can: it joins the cover,
    /// and the sets it makes redundant leave it, by set number. Fewer than two leaving would not
    /// make the cover smaller, so then nothing changes. Returns whether the swap was made.
    ///
    /// MODEL.md walks every set of the cover that shares an element with `set`. This walk skips
    /// the sets that cannot become redundant, so the result is the same: no set of the cover is
    /// redundant before `set` joins (the prune and each swap see to that); once it joins, a set
    /// of the cover is redundant if `set` holds every element that the set covered alone
    /// ([`replaceable`](CoverCleanup::replaceable)); and a set leaving the cover never makes
    /// another one redundant. So only the replaceable sets are walked, and with fewer than two
    /// the cover is not touched.
    fn try_swap(&mut self, set: usize) -> bool {
        let replaceable = self.replaceable(set);
        if replaceable.len() < 2 {
            return false;
        }
        self.add_to_cover(set);
        let mut removed = Vec::new();
        for other in replaceable {
            if self.is_redundant(other) {
                self.remove_from_cover(other);
                removed.push(other);
            }
        }
        if removed.len() < 2 {
            for other in removed {
                self.add_to_cover(other);
            }
            self.remove_from_cover(set);
            return false;
        }
        true
    }

    /// The sets of the cover whose elements covered alone are all elements of `set`, ascending:
    /// those that `set` joining the cover makes redundant.
    fn replaceable(&self, set: usize) -> Vec<usize> {
        // For each set of the cover, how many of its elements covered alone `set` holds.
        let mut held: HashMap<usize, usize> = HashMap::new();
        for &element in &self.pool[&set] {
            if let [alone] = self.covering_sets[element][..] {
                *held.entry(alone).or_default() += 1;
            }
        }
        let mut replaceable: Vec<usize> = held
            .into_iter()
            .filter(|&(other, count)| count == self.covered_alone[other])
            .map(|(other, _)| other)
            .collect();
        replaceable.sort_unstable();
        replaceable
    }

    /// Whether every element of `set`, a set of the cover, is covered by another set of the
    /// cover too.
    fn is_redundant(&self, set: usize) -> bool {
        self.covered_alone[set] == 0
    }

    /// Adds `set` to the cover: an element that one set covered alone is now shared.
    fn add_to_cover(&mut self, set: usize) {
        self.cover.insert(set);
        for &element in &self.pool[&set] {
            let covering = &mut self.covering_sets[element];
            if let [alone] = covering[..] {
                self.covered_alone[alone] -= 1;
            }
            covering.push(set);
            if covering.len() == 1 {
                self.covered_alone[set] += 1;
            }
        }
    }

    /// Removes `set` from the cover: an element that it shared with one other set is now covered
    /// by that set alone.
    fn remove_from_cover(&mut self, set: usize) {
        self.cover.remove(set);
        for &element in &self.pool[&set] {
            let covering = &mut self.covering_sets[element];
            covering.retain(|&other| other != set);
            if let [alone] = covering[..] {
                self.covered_alone[alone] += 1;
            }
        }
        self.covered_alone[set] = 0;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn pool(sets: &[(usize, &[usize])]) -> HashMap<usize, Vec<usize>> {
        sets.iter()
            .map(|&(set, elements)| (set, elements.to_vec()))
            .collect()
    }

    #[test]
    fn the_prune_removes_the_last_chosen_redundant_set_first() {
        // Sets 0 and 1 cover what set 2 covers: the prune removes 2, the last chosen.
        let pool = pool(&[(0, &[0, 1]), (1, &[2, 3]), (2, &[1, 2])]);
        assert_eq!(
            CoverCleanup::new(&pool, 4, None).run(&[0, 1, 2]),
            Ok(vec![0, 1])
        );
    }

    #[test]
    fn a_set_that_replaces_two_is_swapped_in() {
        // The cover {0, 1} needs both, but set 2 alone covers everything.
        let pool = pool(&[(0, &[0, 1]), (1, &[2, 3]), (2, &[0, 1, 2, 3])]);
        assert_eq!(CoverCleanup::new(&pool, 4, None).run(&[0, 1]), Ok(vec![2]));
    }

    #[test]
    fn a_set_that_would_replace_only_one_is_not_swapped_in() {
        let pool = pool(&[(0, &[0, 1]), (1, &[2, 3]), (2, &[0, 1, 2])]);
        assert_eq!(
            CoverCleanup::new(&pool, 4, None).run(&[0, 1]),
            Ok(vec![0, 1])
        );
    }
}
