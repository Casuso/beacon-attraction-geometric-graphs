//! The greedy cover of one component (MODEL.md §6, "Cover"; §9, "Greedy cover algorithm"; C#'s
//! `GreedyCovers`), for graphs too large for the minimum cover: it computes only some of its
//! beacon trees, chosen as it goes, so its cost follows the trees computed rather than the
//! square of the component's size.
//!
//! A component of at most [`EXACT_UP_TO`] vertices gets the exact cover, which tests its kernel
//! first. A larger one with a kernel vertex is covered by its smallest one, found by the same
//! early-exit test. Any other component is a set cover in its own numbering (vertex
//! `component[i]` is `i`), covered by [`GreedySetCover`]:
//!
//! - set `i` is the attracted set of vertex `i`, one beacon tree computed when the greedy asks
//!   for it, and element `i` is that vertex;
//! - the seeds are the vertices by out-degree, fewest first;
//! - the sets known to cover a vertex are those of the vertex itself and of its out-neighbors,
//!   which attract it (MODEL.md §6, result 8).

use std::time::Instant;

use super::greedy_set_cover::GreedySetCover;
use super::minimum_covers::{self, index_in};
use super::results::Cover;
use crate::attraction::queries::beacon_tree;
use crate::graph::engines::GraphView;
use crate::kernel::kernels::smallest_kernel_vertex;
use crate::parallelism::parallel_loop;
use crate::parallelism::parallel_options::{Cancelled, NEVER_CANCELLED, ParallelOptions};

/// The components of at most this many vertices get the exact cover (MODEL.md §9, step 1): at
/// that size its tree per vertex costs at most 65,536 tree vertices and its sets 16 KB, a few
/// times the greedy's trees, for a minimum cover.
pub(crate) const EXACT_UP_TO: usize = 256;

/// The cover of one component, given by its vertices, ascending. `deadline` stops only the
/// searches of the small components; the greedy always runs in full. With `parallel`, the kernel
/// test and each round's trees run in parallel, and its token cancels every stage.
pub(crate) fn component_cover<V: GraphView>(
    view: &V,
    component: &[u32],
    deadline: Option<Instant>,
    parallel: Option<&ParallelOptions>,
) -> Result<Cover, Cancelled> {
    if component.len() <= EXACT_UP_TO {
        return minimum_covers::component_cover(view, component, deadline, parallel);
    }
    // One beacon covers the component exactly when it is a kernel vertex (MODEL.md §6, result 7).
    // The early-exit test is cheap next to the trees the rounds would compute.
    if let Some(kernel_vertex) = smallest_kernel_vertex(view, component, parallel)? {
        return Ok(Cover::new(vec![kernel_vertex], 1));
    }

    // The vertices, as indices, fewest out-neighbors first (MODEL.md §9, step 3). The sort is
    // stable, so ties keep the ascending indices, which are the ascending ids.
    let mut seeds: Vec<usize> = (0..component.len()).collect();
    seeds.sort_by_key(|&i| view.out_neighbors(component[i]).len());

    // The beacons known to attract vertex component[i], as indices: itself and its out-neighbors
    // (MODEL.md §6, result 8).
    let known_attractors = |i: usize| {
        let neighbors = view
            .out_neighbors(component[i])
            .iter()
            .map(|&w| index_in(component, w));
        std::iter::once(i).chain(neighbors).collect()
    };
    // The attracted set of each of `beacons` (indices), as indices: one beacon tree each, in
    // parallel when asked. A round asks for about twenty trees (its seed, the seed's
    // out-neighbors and the random draws, less those computed before), fewer than the kernel
    // loop's threshold, but each is a whole tree, so the loop goes parallel from two.
    let attracted_sets = |beacons: &[usize]| {
        let attracted_set = |beacon: usize| -> Vec<usize> {
            let tree = beacon_tree(view, component[beacon], None).expect(NEVER_CANCELLED);
            tree.vertices()
                .iter()
                .map(|&v| index_in(component, v))
                .collect()
        };
        parallel_loop::map(beacons.to_vec(), parallel, 2, attracted_set)
    };

    let greedy = GreedySetCover::new(
        component.len(),
        seeds,
        known_attractors,
        attracted_sets,
        parallel,
    );
    let cover = greedy.run()?;
    // Set i of the set cover is the attracted set of vertex component[i].
    Ok(Cover::new(
        cover.into_iter().map(|i| component[i]).collect(),
        lower_bound(view, component),
    ))
}

/// No cover of the component, which has no kernel vertex, has fewer beacons than this: two, or
/// its vertices that no arc leaves, if more. Such a vertex is attracted only by itself (MODEL.md
/// §9, step 7).
fn lower_bound<V: GraphView>(view: &V, component: &[u32]) -> usize {
    let sinks = component
        .iter()
        .filter(|&&v| view.out_neighbors(v).is_empty())
        .count();
    sinks.max(2)
}
