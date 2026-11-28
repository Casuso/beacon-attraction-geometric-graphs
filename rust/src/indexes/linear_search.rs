//! The linear scan (MODEL.md §7): every neighbor, `O(deg u)` per step, in any dimension. The only
//! index of a mutable graph, which changes too often to keep a structure.

use super::geometric_search::GeometricSearch;
use super::neighbor_index::NeighborSearch;
use super::step::Step;
use crate::graph::engines::GraphView;
use crate::numerics::integer::Integer;

/// The steepest neighbor by considering every out-neighbor (C#'s `LinearSearch`).
pub(crate) struct LinearSearch<'a, V: GraphView, T: Integer> {
    search: GeometricSearch<'a, V, T>,
}

impl<'a, V: GraphView, T: Integer> LinearSearch<'a, V, T> {
    pub(crate) fn new(view: &'a V, beacon: u32) -> LinearSearch<'a, V, T> {
        LinearSearch {
            search: GeometricSearch::new(view, beacon),
        }
    }
}

impl<V: GraphView, T: Integer> NeighborSearch for LinearSearch<'_, V, T> {
    fn steepest(&mut self, u: u32) -> Step {
        let view = self.search.view();
        self.search.step(u, |search| {
            for &v in view.out_neighbors(u) {
                search.consider(v);
            }
        })
    }
}
