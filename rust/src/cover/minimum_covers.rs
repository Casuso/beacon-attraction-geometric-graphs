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

/// The minimum cover of one component, given by its vertices, ascending, or once `deadline`
/// passes the best cover found and a lower bound. The kernel test, the attracted sets and the
/// reductions always run in full. The greedy cover uses it for small components.
pub(crate) fn component_cover<V: GraphView>(
    view: &V,
    component: &[u32],
    deadline: Option<Instant>,
) -> Cover {
    // One beacon covers the component exactly when it is a kernel vertex (MODEL.md §6, result 7).
    if let Some(kernel_vertex) = smallest_kernel_vertex(view, component) {
        return Cover::new(vec![kernel_vertex], 1);
    }

    let mut set_cover = SetCover::new(attracted_sets(view, component));
    set_cover.reduce();
    let mut cover = set_cover.chosen.clone();
    let mut lower_bound = set_cover.chosen.len();
    for (elements, sets) in set_cover.parts() {
        let (part_cover, part_lower_bound) =
            CoverSearch::new(&set_cover, elements, sets, deadline).run();
        cover.extend(part_cover);
        lower_bound += part_lower_bound;
    }

    // The component has no kernel vertex, so no single beacon covers it.
    let lower_bound = lower_bound.max(2);
    // Set i of the set cover is the attracted set of vertex component[i].
    Cover::new(
        cover.into_iter().map(|i| component[i]).collect(),
        lower_bound,
    )
}

/// The attracted set of every vertex of `component`, in its numbering (vertex `component[i]` is
/// `i`): one beacon tree each.
fn attracted_sets<V: GraphView>(view: &V, component: &[u32]) -> Vec<BitSet> {
    let attracted_set = |&beacon: &u32| {
        let mut set = BitSet::new(component.len());
        for v in beacon_tree(view, beacon).vertices() {
            set.insert(index_in(component, *v));
        }
        set
    };
    component.iter().map(attracted_set).collect()
}

/// The place of `vertex` in `component`, whose vertices are ascending.
pub(crate) fn index_in(component: &[u32], vertex: u32) -> usize {
    component
        .binary_search(&vertex)
        .expect("attraction never leaves a component")
}
