//! A set cover and its reductions (MODEL.md §9, "Cover algorithm"; C#'s `SetCover`).

use super::bit_set::BitSet;
use crate::parallelism::parallel_loop::check;
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// A set cover: sets numbered `0` to `n − 1` over elements numbered `0` to `n − 1`, every
/// element in some set. The reductions come first: they choose the sets that every minimum
/// cover needs, and set aside the sets and elements that a minimum cover can do without. What is
/// left splits into independent parts, each searched on its own (`CoverSearch`).
///
/// None of the reductions changes the size of a minimum cover: the chosen sets together with a
/// minimum cover of each part make a minimum cover. For a component of the graph, set `i` is the
/// attracted set of its vertex `i` and element `i` is that vertex (`minimum_covers`), but
/// nothing here depends on that.
#[derive(Clone, Debug)]
pub(crate) struct SetCover {
    /// `covered[set]`: the elements the set covers.
    pub(crate) covered: Vec<BitSet>,
    /// `covered_by[element]`: the sets that cover the element.
    pub(crate) covered_by: Vec<BitSet>,
    /// The sets a minimum cover can still use.
    pub(crate) candidates: BitSet,
    /// The elements still to cover. An element set aside by the reductions is not in it: any
    /// cover of the others covers it too.
    pub(crate) to_cover: BitSet,
    /// The sets the reductions chose: every minimum cover of what is left needs them.
    pub(crate) chosen: Vec<usize>,
}

impl SetCover {
    /// The set cover before any reduction, from the elements of each set: every set is a
    /// candidate, and every element is still to cover.
    pub(crate) fn new(covered: Vec<BitSet>) -> SetCover {
        let n = covered.len();
        let mut covered_by = vec![BitSet::new(n); n];
        for (set, elements) in covered.iter().enumerate() {
            for element in elements.iter() {
                covered_by[element].insert(set);
            }
        }
        SetCover {
            covered,
            covered_by,
            candidates: BitSet::all(n),
            to_cover: BitSet::all(n),
            chosen: Vec::new(),
        }
    }

    /// Applies the three reductions until none changes anything: forced sets, dominated sets and
    /// dominated elements. The token of `parallel`, if any, is checked before each pass.
    pub(crate) fn reduce(&mut self, parallel: Option<&ParallelOptions>) -> Result<(), Cancelled> {
        loop {
            check(parallel)?;
            let forced = self.choose_forced_sets();
            let dominated_sets = self.drop_dominated_sets();
            let dominated_elements = self.drop_dominated_elements();
            if !forced && !dominated_sets && !dominated_elements {
                return Ok(());
            }
        }
    }

    /// The elements still to cover, in groups that share no candidate set, each with the
    /// candidates that cover its elements. Covering each group with its own candidates covers
    /// them all, and the minimum covers of the groups add up.
    pub(crate) fn parts(&self) -> Vec<(BitSet, BitSet)> {
        let n = self.covered.len();
        let mut parts = Vec::new();
        let mut left = self.to_cover.clone();
        while let Some(start) = left.first() {
            // A search from one element, through the sets that cover it to the elements they
            // cover.
            let (mut elements, mut sets) = (BitSet::new(n), BitSet::new(n));
            left.remove(start);
            elements.insert(start);
            let mut stack = vec![start];
            while let Some(element) = stack.pop() {
                for set in self.covered_by[element]
                    .intersection(&self.candidates)
                    .iter()
                {
                    if !sets.insert(set) {
                        continue;
                    }
                    for other in self.covered[set].intersection(&left).iter() {
                        left.remove(other);
                        elements.insert(other);
                        stack.push(other);
                    }
                }
            }
            parts.push((elements, sets));
        }
        parts
    }

    /// Chooses each set that is the only candidate covering an element still to cover: every
    /// cover needs it.
    fn choose_forced_sets(&mut self) -> bool {
        let mut changed = false;
        let elements: Vec<usize> = self.to_cover.iter().collect();
        for element in elements {
            if !self.to_cover.contains(element) {
                continue; // covered by a set chosen in this pass
            }
            let sets = self.covered_by[element].intersection(&self.candidates);
            if sets.len() == 1 {
                self.choose(sets.first().expect("one set"));
                changed = true;
            }
        }
        changed
    }

    /// Drops each candidate whose elements still to cover another candidate also covers: in any
    /// cover, the other can take its place, so some minimum cover does without it. Of two
    /// candidates that cover the same elements, the larger number is dropped.
    fn drop_dominated_sets(&mut self) -> bool {
        let mut covering_counts = vec![0; self.covered.len()];
        for element in self.to_cover.iter() {
            covering_counts[element] =
                self.covered_by[element].count_intersection(&self.candidates);
        }
        let mut changed = false;
        let candidates: Vec<usize> = self.candidates.iter().collect();
        for set in candidates {
            if self.is_dominated_set(set, &covering_counts) {
                self.candidates.remove(set);
                changed = true;
            }
        }
        changed
    }

    /// Whether another candidate covers every element still to cover that `set` covers.
    /// `covering_counts` is the number of candidates that cover each element still to cover,
    /// counted at the start of the pass: it only guides the choice below, so it may be out of
    /// date.
    fn is_dominated_set(&self, set: usize, covering_counts: &[usize]) -> bool {
        let gain = self.covered[set].intersection(&self.to_cover);
        // A set that covers all of the gain covers each of its elements, so only the sets that
        // cover one of them need checking: any element would do, and the one with the fewest
        // leaves the fewest (the first of them, on ties).
        let Some(element) = gain.iter().min_by_key(|&element| covering_counts[element]) else {
            return true; // it covers nothing still to cover
        };
        let gain_count = gain.len();
        self.covered_by[element]
            .intersection(&self.candidates)
            .iter()
            .any(|other| {
                if other == set {
                    return false;
                }
                let other_gain = self.covered[other].intersection(&self.to_cover);
                gain.is_subset(&other_gain) && (other_gain.len() > gain_count || other < set)
            })
    }

    /// Sets aside each element still to cover whose candidate sets include all those of another
    /// such element: whatever covers the other covers it. Of two elements covered by the same
    /// sets, the larger number is set aside.
    fn drop_dominated_elements(&mut self) -> bool {
        let mut gains = vec![0; self.covered.len()];
        for set in self.candidates.iter() {
            gains[set] = self.covered[set].count_intersection(&self.to_cover);
        }
        let mut changed = false;
        let elements: Vec<usize> = self.to_cover.iter().collect();
        for element in elements {
            if !self.to_cover.contains(element) {
                continue; // set aside in this pass
            }
            // An element covered by every set that covers this one is in each of those sets, so
            // only the elements of one need checking: any set would do, and the one with the
            // smallest gain (counted at the start of the pass) leaves the fewest.
            let sets = self.covered_by[element].intersection(&self.candidates);
            let smallest = sets
                .iter()
                .min_by_key(|&set| gains[set])
                .expect("an element still to cover has a candidate");
            let others: Vec<usize> = self.covered[smallest]
                .intersection(&self.to_cover)
                .iter()
                .collect();
            for other in others {
                if other == element {
                    continue;
                }
                let other_sets = self.covered_by[other].intersection(&self.candidates);
                if sets.is_subset(&other_sets) && (other_sets.len() > sets.len() || other > element)
                {
                    self.to_cover.remove(other);
                    changed = true;
                }
            }
        }
        changed
    }

    /// Puts `set` in the cover: its elements are covered.
    fn choose(&mut self, set: usize) {
        self.chosen.push(set);
        self.candidates.remove(set);
        self.to_cover.except_with(&self.covered[set]);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn sets(n: usize, covered: &[&[usize]]) -> Vec<BitSet> {
        covered
            .iter()
            .map(|elements| {
                let mut set = BitSet::new(n);
                for &element in *elements {
                    set.insert(element);
                }
                set
            })
            .collect()
    }

    #[test]
    fn a_set_alone_covering_an_element_is_chosen() {
        // Element 2 is covered by set 2 alone, which covers everything.
        let mut cover = SetCover::new(sets(3, &[&[0], &[1], &[0, 1, 2]]));
        cover.reduce(None).unwrap();
        assert_eq!(cover.chosen, [2]);
        assert!(cover.to_cover.is_empty());
        assert!(cover.parts().is_empty());
    }

    #[test]
    fn what_is_left_splits_into_independent_parts() {
        // A cycle of four elements, each covered by two sets, and a second one apart: nothing
        // is forced or dominated, and each cycle is a part of its own.
        let covered: &[&[usize]] = &[
            &[0, 1],
            &[1, 2],
            &[2, 3],
            &[3, 0],
            &[4, 5],
            &[5, 6],
            &[6, 7],
            &[7, 4],
        ];
        let mut cover = SetCover::new(sets(8, covered));
        cover.reduce(None).unwrap();
        assert!(cover.chosen.is_empty());
        let parts = cover.parts();
        assert_eq!(parts.len(), 2);
        assert_eq!(parts[0].0.iter().collect::<Vec<_>>(), [0, 1, 2, 3]);
        assert_eq!(parts[1].1.iter().collect::<Vec<_>>(), [4, 5, 6, 7]);
    }
}
