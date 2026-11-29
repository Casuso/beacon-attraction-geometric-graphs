//! How a graph finds its steepest steps (MODEL.md §7; C#'s `NeighborIndex` and `NeighborSearch`).

use super::circular::{CircularIndex, CircularSearch};
use super::kd_tree::{KDTreeIndex, KDTreeSearch};
use super::linear_search::LinearSearch;
use super::precomputed::{PrecomputedIndex, PrecomputedSearch};
use super::step::Step;
use crate::graph::engines::GraphView;
use crate::numerics::integer::Integer;
use crate::parallelism::parallel_thresholds::ParallelThresholds;

/// The steepest step of each vertex toward one beacon: what the algorithms ask an index for. A
/// search may keep state between steps, so each thread uses its own.
pub(crate) trait NeighborSearch {
    /// The steepest step from vertex `u` toward the beacon.
    fn steepest(&mut self, u: u32) -> Step;
}

/// How a graph finds its steps: one per graph, creating a search per beacon. Every index gives
/// the same step (MODEL.md §7), so the results do not depend on which one a graph has.
#[derive(Clone, Debug)]
pub(crate) enum NeighborIndex {
    /// Every neighbor, every step: the mutable graphs' index, and a frozen copy's in 1D.
    Linear,
    /// 2D: the neighbors in angular order, binary-searched.
    Circular(CircularIndex),
    /// From 3D: the cone k-d tree.
    KDTree(KDTreeIndex),
    /// Every step of every vertex toward every beacon, computed once by one of the others.
    Precomputed(PrecomputedIndex),
}

impl NeighborIndex {
    /// The sizes from which the algorithms run in parallel with this index: its steps cost what
    /// the index makes them cost.
    pub(crate) fn thresholds(&self) -> ParallelThresholds {
        if let NeighborIndex::Precomputed(_) = self {
            return ParallelThresholds::PRECOMPUTED;
        }
        ParallelThresholds::COMPUTED
    }

    /// A search for the steps toward `beacon` in `view`, the graph this index belongs to, in the
    /// integer type `T`.
    pub(crate) fn search<'a, V: GraphView, T: Integer>(
        &'a self,
        view: &'a V,
        beacon: u32,
    ) -> Search<'a, V, T> {
        match self {
            NeighborIndex::Linear => Search::Linear(LinearSearch::new(view, beacon)),
            NeighborIndex::Circular(index) => {
                Search::Circular(CircularSearch::new(view, index, beacon))
            }
            NeighborIndex::KDTree(index) => Search::KDTree(KDTreeSearch::new(view, index, beacon)),
            NeighborIndex::Precomputed(index) => {
                Search::Precomputed(PrecomputedSearch::new(index, beacon))
            }
        }
    }
}

/// The search of a graph's index: each index's own, chosen when the graph was built, so the
/// algorithms run each one's compiled code with no dynamic dispatch.
pub(crate) enum Search<'a, V: GraphView, T: Integer> {
    Linear(LinearSearch<'a, V, T>),
    Circular(CircularSearch<'a, V, T>),
    KDTree(KDTreeSearch<'a, V, T>),
    Precomputed(PrecomputedSearch<'a>),
}

impl<V: GraphView, T: Integer> NeighborSearch for Search<'_, V, T> {
    fn steepest(&mut self, u: u32) -> Step {
        match self {
            Search::Linear(search) => search.steepest(u),
            Search::Circular(search) => search.steepest(u),
            Search::KDTree(search) => search.steepest(u),
            Search::Precomputed(search) => search.steepest(u),
        }
    }
}
