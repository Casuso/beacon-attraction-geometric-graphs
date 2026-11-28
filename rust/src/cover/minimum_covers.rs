//! The minimum cover of one component (MODEL.md §6, "Cover"; §9, "Cover algorithm"; C#'s
//! `MinimumCovers`).
//!
//! 1. One beacon covers the component exactly when it has a kernel vertex: the smallest one is
//!    taken.
//! 2. Otherwise every vertex's attracted set is computed (one beacon tree each), and the cover is
//!    a set cover ([`SetCover`]): set `i` is the attracted set of the component's vertex `i`, and
//!    element `i` is that vertex.
//! 3. The reductions choose the sets every minimum cover needs and set aside what a minimum cover
//!    can do without.
//! 4. What is left splits into independent parts, each searched by branch and bound
//!    ([`CoverSearch`]).

use std::time::Instant;

use super::bit_set::BitSet;
use super::cover_search::CoverSearch;
use super::results::Cover;
use super::set_cover::SetCover;
use crate::attraction::queries::beacon_tree;
use crate::graph::engines::GraphView;
use crate::kernel::kernels::smallest_kernel_vertex;
use crate::parallelism::parallel_loop;
use crate::parallelism::parallel_options::{Cancelled, NEVER_CANCELLED, ParallelOptions};

/// The minimum cover of one component, given by its vertices, ascending, or once `deadline`
/// passes the best cover found and a lower bound. The kernel test, the attracted sets and the
/// reductions always run in full; with `parallel`, the kernel test and the attracted sets run in
/// parallel, and its token cancels every stage. The greedy cover uses it for small components.
pub(crate) fn component_cover<V: GraphView>(
    view: &V,
    component: &[u32],
    deadline: Option<Instant>,
    parallel: Option<&ParallelOptions>,
) -> Result<Cover, Cancelled> {
    // One beacon covers the component exactly when it is a kernel vertex (MODEL.md §6, result 7).
    if let Some(kernel_vertex) = smallest_kernel_vertex(view, component, parallel)? {
        return Ok(Cover::new(vec![kernel_vertex], 1));
    }

    let mut set_cover = SetCover::new(attracted_sets(view, component, parallel)?);
    set_cover.reduce(parallel)?;
    let mut cover = set_cover.chosen.clone();
    let mut lower_bound = set_cover.chosen.len();
    for (elements, sets) in set_cover.parts() {
        let search = CoverSearch::new(&set_cover, elements, sets, deadline, parallel);
        let (part_cover, part_lower_bound) = search.run()?;
        cover.extend(part_cover);
        lower_bound += part_lower_bound;
    }

    // The component has no kernel vertex, so no single beacon covers it.
    let lower_bound = lower_bound.max(2);
    // Set i of the set cover is the attracted set of vertex component[i].
    Ok(Cover::new(
        cover.into_iter().map(|i| component[i]).collect(),
        lower_bound,
    ))
}

/// The attracted set of every vertex of `component`, in its numbering (vertex `component[i]` is
/// `i`): one beacon tree each, in parallel when asked. A beacon tree can cost as much as a kernel
/// candidate, so the loop goes parallel from as many items as the kernel's.
fn attracted_sets<V: GraphView>(
    view: &V,
    component: &[u32],
    parallel: Option<&ParallelOptions>,
) -> Result<Vec<BitSet>, Cancelled> {
    let attracted_set = |beacon: u32| {
        let tree = beacon_tree(view, beacon, None).expect(NEVER_CANCELLED);
        let mut set = BitSet::new(component.len());
        for &v in tree.vertices() {
            set.insert(index_in(component, v));
        }
        set
    };
    let kernel_loop = view.neighbor_index().thresholds().kernel_loop;
    parallel_loop::map(component.to_vec(), parallel, kernel_loop, attracted_set)
}

/// The place of `vertex` in `component`, whose vertices are ascending.
pub(crate) fn index_in(component: &[u32], vertex: u32) -> usize {
    component
        .binary_search(&vertex)
        .expect("attraction never leaves a component")
}
