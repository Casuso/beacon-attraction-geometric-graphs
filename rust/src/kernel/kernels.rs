//! The vertex kernel of a graph and of a component (MODEL.md §6, §9; C#'s `Kernels`), by the
//! early-exit test: `b` is in the kernel when every other vertex (of the graph, or of its
//! component) has a steepest step that reaches its neighbor (MODEL.md §6, result 3). No tree is
//! built.
//!
//! A component is a connected component; in a directed graph, a weakly connected one (the arcs
//! taken either way), which attraction never leaves either. In a directed graph, a kernel vertex
//! must be reached from every vertex, which only the vertices of one strongly connected part can
//! be, so the kernels test only them (MODEL.md §6, result 5).

use std::borrow::Cow;
use std::collections::HashSet;

use super::witness_order::WitnessOrder;
use crate::graph::engines::{GraphKind, GraphView};
use crate::indexes::neighbor_index::NeighborSearch;
use crate::indexes::step::Step;
use crate::numerics::arithmetic::in_query_arithmetic;
use crate::numerics::integer::Integer;
use crate::parallelism::parallel_loop::{self, check};
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// The vertex kernel, ascending: empty when the graph is disconnected, or when no vertex is
/// reached from every vertex.
pub(crate) fn kernel<V: GraphView>(
    view: &V,
    parallel: Option<&ParallelOptions>,
) -> Result<Vec<u32>, Cancelled> {
    if view.vertex_count() == 0 {
        return Ok(Vec::new());
    }
    let component = view.component(0);
    if component.len() < view.vertex_count() as usize {
        return Ok(Vec::new()); // disconnected (MODEL.md §2, M4)
    }
    kernel_of(view, &component, parallel)
}

/// The kernel of the component containing `vertex`, ascending: the component treated as a graph
/// of its own, since attraction never leaves it.
pub(crate) fn component_kernel<V: GraphView>(
    view: &V,
    vertex: u32,
    parallel: Option<&ParallelOptions>,
) -> Result<Vec<u32>, Cancelled> {
    kernel_of(view, &view.component(vertex), parallel)
}

/// Whether `beacon` is in the vertex kernel. It needs no connectivity check: a vertex with no
/// path to the beacon cannot step closer, so the test fails on its own (MODEL.md §9).
pub(crate) fn is_in_kernel<V: GraphView>(
    view: &V,
    beacon: u32,
    parallel: Option<&ParallelOptions>,
) -> Result<bool, Cancelled> {
    let witnesses = view.vertices_by_out_degree();
    in_query_arithmetic!(view, T => {
        passes_every_witness_in_order::<V, T>(view, beacon, &witnesses, parallel)
    })
}

/// Whether `beacon` is in the kernel of its own component.
pub(crate) fn is_in_component_kernel<V: GraphView>(
    view: &V,
    beacon: u32,
    parallel: Option<&ParallelOptions>,
) -> Result<bool, Cancelled> {
    let witnesses = by_out_degree(view, &view.component(beacon));
    in_query_arithmetic!(view, T => {
        passes_every_witness_in_order::<V, T>(view, beacon, &witnesses, parallel)
    })
}

/// The smallest vertex in the kernel of `component`, or `None` when its kernel is empty. The
/// candidates are tested in ascending order, and the first that passes is the answer: the rest
/// are not tested. Each candidate tries the witnesses in their order by out-degree: a
/// move-to-front order would cost two lists of the graph's size, which a small component of a
/// large graph should not pay. The covers use it.
pub(crate) fn smallest_kernel_vertex<V: GraphView>(
    view: &V,
    component: &[u32],
    parallel: Option<&ParallelOptions>,
) -> Result<Option<u32>, Cancelled> {
    let mut candidates = candidates(view, component);
    candidates.sort_unstable();
    let witnesses = by_out_degree(view, component);
    in_query_arithmetic!(view, T => {
        for candidate in candidates {
            if passes_every_witness_in_order::<V, T>(view, candidate, &witnesses, parallel)? {
                return Ok(Some(candidate));
            }
        }
        Ok(None)
    })
}

/// The kernel of `component`: its candidates get the early-exit test, with the witnesses in
/// move-to-front order: fewest out-neighbors first, and a witness that eliminates a candidate
/// moves to the front. The order changes the number of steps, not the result.
///
/// In parallel, the candidates are shared among the threads, and each thread keeps its own
/// move-to-front order (two lists of the graph's size).
fn kernel_of<V: GraphView>(
    view: &V,
    component: &[u32],
    parallel: Option<&ParallelOptions>,
) -> Result<Vec<u32>, Cancelled> {
    let candidates = candidates(view, component);
    if candidates.is_empty() {
        return Ok(Vec::new());
    }
    let witnesses = by_out_degree(view, component);
    let kernel_loop = view.thresholds().kernel_loop;
    let passing: Vec<Option<u32>> = in_query_arithmetic!(view, T => parallel_loop::map_init(
        &candidates,
        parallel,
        kernel_loop,
        || WitnessOrder::new(&witnesses, view.vertex_count()),
        |order, candidate| {
            passes_every_witness::<V, T>(view, candidate, order).then_some(candidate)
        },
    ))?;
    let mut kernel: Vec<u32> = passing.into_iter().flatten().collect();
    kernel.sort_unstable();
    Ok(kernel)
}

/// The early-exit test for `beacon`, witnesses in move-to-front order: the witness that
/// eliminates it moves to the front. A search serves one beacon, so each candidate gets its own.
fn passes_every_witness<V: GraphView, T: Integer>(
    view: &V,
    beacon: u32,
    order: &mut WitnessOrder,
) -> bool {
    let mut search = view.search::<T>(beacon);
    let failing = order.witnesses().find(|&v| fails(&mut search, beacon, v));
    if let Some(witness) = failing {
        order.move_to_front(witness);
        return false;
    }
    true
}

/// The early-exit test for `beacon`, witnesses in the given order. The first of them (the index's
/// `sequential_witnesses`) are tried in order; if the candidate survives them, the rest can run
/// in parallel, all stopped at the first witness that fails.
fn passes_every_witness_in_order<V: GraphView, T: Integer>(
    view: &V,
    beacon: u32,
    witnesses: &[u32],
    parallel: Option<&ParallelOptions>,
) -> Result<bool, Cancelled> {
    let thresholds = view.thresholds();
    let mut search = view.search::<T>(beacon);
    let first = thresholds.sequential_witnesses.min(witnesses.len());
    for &v in &witnesses[..first] {
        check(parallel)?;
        if fails(&mut search, beacon, v) {
            return Ok(false);
        }
    }
    // A witness costs one step, so the rest go parallel as a loop of single steps does.
    let any_fails = parallel_loop::any_init(
        &witnesses[first..],
        parallel,
        thresholds.step_loop,
        || view.search::<T>(beacon),
        |search, v| fails(search, beacon, v),
    )?;
    Ok(!any_fails)
}

/// Whether witness `v` keeps `beacon` out of the kernel: its steepest step does not reach a
/// neighbor.
fn fails(search: &mut impl NeighborSearch, beacon: u32, v: u32) -> bool {
    v != beacon && !matches!(search.steepest(v), Step::Moves(_))
}

/// The vertices of a component in their order by out-degree, fewest first: their dead zones are
/// the largest (MODEL.md §9). The whole graph's order is the graph's own (a frozen graph keeps
/// it); a smaller component is sorted, which costs its own size.
fn by_out_degree<'a, V: GraphView>(view: &'a V, vertices: &[u32]) -> Cow<'a, [u32]> {
    if vertices.len() == view.vertex_count() as usize {
        return view.vertices_by_out_degree();
    }
    Cow::Owned(view.sort_by_out_degree(vertices))
}

/// The vertices of a component that can attract all of it: those every vertex of it reaches. In
/// an undirected graph that is all of it, since it is connected.
fn candidates<V: GraphView>(view: &V, component: &[u32]) -> Vec<u32> {
    if view.kind() == GraphKind::Directed {
        return reached_by_all(view, component);
    }
    component.to_vec()
}

/// The vertices of a weakly connected component of a directed graph that every vertex of it
/// reaches: its strongly connected part that no arc leaves, when it has just one; otherwise none
/// (MODEL.md §6, result 5; §9).
///
/// The component is searched backward, against the arcs, from each vertex not found yet. If some
/// vertex `m` is reached by every vertex, the last search starts at one too: the search that
/// finds `m` starts at a vertex that `m` reaches, which every vertex then reaches, so that search
/// finds every vertex not found before. One more backward search tells whether every vertex
/// reaches that start; if so, the vertices every vertex reaches are those the start reaches.
/// Three searches, linear in the component's size.
fn reached_by_all<V: GraphView>(view: &V, component: &[u32]) -> Vec<u32> {
    let mut found = HashSet::new();
    let mut last = component[0];
    for &v in component {
        if !found.contains(&v) {
            last = v;
            view.add_reachable(v, false, true, &mut found);
        }
    }
    let mut reaching_last = HashSet::new();
    view.add_reachable(last, false, true, &mut reaching_last);
    if reaching_last.len() < component.len() {
        return Vec::new(); // two or more parts that no arc leaves
    }
    let mut part = HashSet::new();
    view.add_reachable(last, true, false, &mut part);
    part.into_iter().collect()
}
