//! The circular order (MODEL.md §7; C#'s `CircularIndex` and `CircularSearch`): in 2D, each
//! vertex's neighbors in angular order around it, so a step binary-searches them, `O(log deg u)`.

use std::cmp::Ordering;

use super::geometric_search::GeometricSearch;
use super::neighbor_index::NeighborSearch;
use super::step::Step;
use crate::graph::engines::GraphView;
use crate::numerics::integer::Integer;
use crate::numerics::predicates::angular_order;
use crate::numerics::vector_math::direction;

/// The out-degree up to which scanning beats the binary search, measured in `i128`
/// (`benches/neighbor_search.rs`; docs/RUST-API.md, "Neighbor indexes"): at 5 neighbors the scan
/// is 12% faster, at 6 the search 3%. C#'s is 4.
pub(crate) const DEFAULT_SCAN_OUT_DEGREE: usize = 5;

/// 2D: each vertex's neighbors in angular order around it (MODEL.md §7). The order is the frozen
/// graph's own neighbor list, sorted once by [`sort_in_angular_order`]. A vertex with at most
/// `scan_out_degree` out-neighbors is scanned instead: below that, the scan is faster.
#[derive(Clone, Debug)]
pub(crate) struct CircularIndex {
    pub(crate) scan_out_degree: usize,
}

/// Sorts the neighbors of `u` at `pu`, in place, in angular order around it, counterclockwise
/// from the positive x axis. `position(v)` is where neighbor `v` is. The order is exact, in the
/// integer type `T`, which the angular order's bound always allows when the graph's queries do
/// (MODEL.md §8.2).
pub(crate) fn sort_in_angular_order<'a, T: Integer>(
    pu: &[i128],
    neighbors: &mut [u32],
    position: impl Fn(u32) -> &'a [i128],
) {
    let mut by_direction: Vec<(Vec<T>, u32)> = neighbors
        .iter()
        .map(|&v| {
            let mut uv = vec![T::zero(); 2];
            direction(pu, position(v), &mut uv);
            (uv, v)
        })
        .collect();
    by_direction.sort_by(|(uv, _), (uw, _)| angular_order(uv, uw));
    for (neighbor, (_, v)) in neighbors.iter_mut().zip(by_direction) {
        *neighbor = v;
    }
}

/// The steepest neighbor by binary search in angular order (MODEL.md §7): only the two neighbors
/// around `ub` can be the steepest, so only they are considered.
pub(crate) struct CircularSearch<'a, V: GraphView, T: Integer> {
    search: GeometricSearch<'a, V, T>,
    scan_out_degree: usize,
    /// `uv`, for the neighbor the binary search probes.
    uv: Vec<T>,
}

impl<'a, V: GraphView, T: Integer> CircularSearch<'a, V, T> {
    pub(crate) fn new(view: &'a V, index: &CircularIndex, beacon: u32) -> CircularSearch<'a, V, T> {
        CircularSearch {
            search: GeometricSearch::new(view, beacon),
            scan_out_degree: index.scan_out_degree,
            uv: vec![T::zero(); 2],
        }
    }
}

impl<V: GraphView, T: Integer> NeighborSearch for CircularSearch<'_, V, T> {
    fn steepest(&mut self, u: u32) -> Step {
        let view = self.search.view();
        let scan_out_degree = self.scan_out_degree;
        let uv = &mut self.uv;
        self.search.step(u, |search| {
            let neighbors = view.out_neighbors(u);
            if neighbors.len() <= scan_out_degree {
                for &v in neighbors {
                    search.consider(v); // few neighbors: the linear scan is faster
                }
                return;
            }

            // The first neighbor not before ub, and the one before it. Past the last neighbor the
            // order wraps around to the first, so ub always has two neighbors around it.
            let pu = view.position(u);
            let first_not_before = neighbors.partition_point(|&v| {
                direction(pu, view.position(v), uv);
                angular_order(uv, search.ub()) == Ordering::Less
            });
            let after = first_not_before % neighbors.len();
            let before = (after + neighbors.len() - 1) % neighbors.len();
            search.consider(neighbors[after]);
            search.consider(neighbors[before]);
        })
    }
}
