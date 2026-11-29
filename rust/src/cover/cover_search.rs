//! A minimum cover of one part of a reduced set cover, by branch and bound (MODEL.md §9; C#'s
//! `CoverSearch`).

use std::cmp::Reverse;
use std::collections::HashMap;
use std::time::Instant;

use super::bit_set::BitSet;
use super::cover_cleanup::CoverCleanup;
use super::set_cover::SetCover;
use crate::parallelism::parallel_loop::check;
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// A minimum cover of one part of a reduced [`SetCover`], by branch and bound. Every cover holds
/// a set that covers each element, so the search takes the uncovered element covered by the
/// fewest sets and tries each of them in turn. A branch is cut when its sets and a lower bound
/// on those it still needs cannot beat the best cover found so far, which starts as the greedy
/// cover, pruned and swapped (`CoverCleanup`).
pub(crate) struct CoverSearch<'a> {
    covered: &'a [BitSet],
    covered_by: &'a [BitSet],
    /// The part's elements, all still to cover.
    elements: BitSet,
    /// The part's sets: the candidates that cover its elements.
    sets: BitSet,
    /// When the search stops, if ever.
    deadline: Option<Instant>,
    /// Its token, if any, cancels the search: checked at each node.
    parallel: Option<&'a ParallelOptions>,
    best: Vec<usize>,
    root_lower_bound: usize,
    time_is_up: bool,
}

impl<'a> CoverSearch<'a> {
    pub(crate) fn new(
        set_cover: &'a SetCover,
        elements: BitSet,
        sets: BitSet,
        deadline: Option<Instant>,
        parallel: Option<&'a ParallelOptions>,
    ) -> CoverSearch<'a> {
        CoverSearch {
            covered: &set_cover.covered,
            covered_by: &set_cover.covered_by,
            elements,
            sets,
            deadline,
            parallel,
            best: Vec::new(),
            root_lower_bound: 0,
            time_is_up: false,
        }
    }

    /// The best cover of the part found, and a lower bound on the size of its minimum cover: that
    /// size itself, unless the deadline stopped the search first.
    pub(crate) fn run(mut self) -> Result<(Vec<usize>, usize), Cancelled> {
        self.best = self.starting_cover()?;
        self.root_lower_bound = self.lower_bound(&self.elements, &self.sets);
        if self.best.len() > self.root_lower_bound {
            let (elements, sets) = (self.elements.clone(), self.sets.clone());
            self.search(&elements, &sets, &mut Vec::new())?;
        }
        if self.time_is_up {
            return Ok((self.best, self.root_lower_bound));
        }
        let size = self.best.len();
        Ok((self.best, size))
    }

    /// Searches the covers that add sets of `allowed` to `chosen`, keeping any that beats the best
    /// so far. `uncovered` are the part's elements that the chosen sets do not cover, and
    /// `allowed` the sets this branch may still add; neither is changed.
    fn search(
        &mut self,
        uncovered: &BitSet,
        allowed: &BitSet,
        chosen: &mut Vec<usize>,
    ) -> Result<(), Cancelled> {
        check(self.parallel)?;
        if self
            .deadline
            .is_some_and(|deadline| Instant::now() >= deadline)
        {
            self.time_is_up = true;
            return Ok(());
        }
        if uncovered.is_empty() {
            if chosen.len() < self.best.len() {
                self.best = chosen.clone();
            }
            return Ok(());
        }
        let element = uncovered
            .iter()
            .min_by_key(|&element| self.covered_by[element].count_intersection(allowed))
            .expect("an uncovered element");
        let options = self.covered_by[element].intersection(allowed);
        if options.is_empty() {
            return Ok(()); // this branch left out every set that covers the element
        }
        if chosen.len() + self.lower_bound(uncovered, allowed) >= self.best.len() {
            return Ok(()); // it cannot beat the best cover
        }

        // The sets that cover the most uncovered elements first (the sort is stable, so ties keep
        // ascending numbers). Each later branch leaves out the sets tried before it: the covers
        // with them were searched already.
        let mut options: Vec<usize> = options.iter().collect();
        options.sort_by_key(|&set| Reverse(self.covered[set].count_intersection(uncovered)));
        let mut remaining = allowed.clone();
        for set in options {
            remaining.remove(set);
            chosen.push(set);
            let still_uncovered = uncovered.difference(&self.covered[set]);
            self.search(&still_uncovered, &remaining, chosen)?;
            chosen.pop();
            if self.time_is_up || self.best.len() == self.root_lower_bound {
                return Ok(()); // out of time, or the best cover is proven minimum
            }
        }
        Ok(())
    }

    /// The first best cover of the search: the greedy cover, pruned and swapped, with the part's
    /// sets as the pool and its elements as the ones to cover. The fewer its sets, the more
    /// branches the search cuts.
    fn starting_cover(&self) -> Result<Vec<usize>, Cancelled> {
        let greedy = self.greedy();
        let pool: HashMap<usize, Vec<usize>> = self
            .sets
            .iter()
            .map(|set| {
                (
                    set,
                    self.covered[set]
                        .intersection(&self.elements)
                        .iter()
                        .collect(),
                )
            })
            .collect();
        CoverCleanup::new(&pool, self.elements.capacity(), self.parallel).run(&greedy)
    }

    /// The greedy cover of the part: repeatedly the set that covers the most uncovered elements,
    /// the smallest number on ties.
    fn greedy(&self) -> Vec<usize> {
        let mut uncovered = self.elements.clone();
        let mut cover = Vec::new();
        while !uncovered.is_empty() {
            // The first of the largest gains: the first of the smallest reversed ones.
            let set = self
                .sets
                .iter()
                .min_by_key(|&set| Reverse(self.covered[set].count_intersection(&uncovered)))
                .expect("a part has sets");
            cover.push(set);
            uncovered.except_with(&self.covered[set]);
        }
        cover
    }

    /// A lower bound on the number of sets of `allowed` that cover `uncovered`, the larger of
    /// two; each uncovered element must be in a set of `allowed`.
    ///
    /// - Volume: no set covers more uncovered elements than the one that covers the most, so at
    ///   least the uncovered elements divided by that number are needed, rounded up.
    /// - Packing: elements that share no set need a set each. They are packed greedily, the
    ///   elements covered by the fewest sets first.
    fn lower_bound(&self, uncovered: &BitSet, allowed: &BitSet) -> usize {
        let largest_gain = allowed
            .iter()
            .map(|set| self.covered[set].count_intersection(uncovered))
            .max()
            .expect("the uncovered elements have sets");
        let volume = uncovered.len().div_ceil(largest_gain);

        let mut by_choices: Vec<usize> = uncovered.iter().collect();
        by_choices.sort_by_key(|&element| self.covered_by[element].count_intersection(allowed));
        let mut packing = 0;
        let mut taken = BitSet::new(allowed.capacity()); // the sets that cover the elements packed so far
        for element in by_choices {
            let sets = self.covered_by[element].intersection(allowed);
            if !sets.overlaps(&taken) {
                packing += 1;
                taken.union_with(&sets);
            }
        }
        volume.max(packing)
    }
}
