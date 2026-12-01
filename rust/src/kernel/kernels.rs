//! The vertex kernel of a graph and of a component (MODEL.md §6, §9; C#'s `Kernels`), by the
//! early-exit test: `b` is in the kernel when every other vertex (of the graph, or of its
//! component) has a steepest step that reaches its neighbor (MODEL.md §6, result 3). No tree is
//! built.
//!
//! A component is a connected component; in a directed graph, a weakly connected one (the arcs
//! taken either way), which attraction never leaves either. In a directed graph, a kernel vertex
//! must be reached by every vertex, which only the vertices of one strongly connected part can
//! be, so the kernels test only the vertices reached by all of the component: its kernel
//! candidates (MODEL.md §6, result 5).
//!
//! A frozen graph keeps its components and the vertices reached by all of each
//! ([`ComponentTable`](crate::graph::engines::ComponentTable)), so its kernel queries make no
//! graph search, and the single tests return `false` at once for a beacon that is not a
//! candidate. A mutable graph searches its components on each call: with one flag per vertex
//! when the search may cover the whole graph, and with a hash set for one component, which may be
//! much smaller.

use std::borrow::Cow;
use std::collections::HashSet;

use super::witness_order::WitnessOrder;
use crate::graph::engines::vertex_set::VertexFlags;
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
    if let Some(kept) = view.kept_components() {
        if kept.component_count() > 1 {
            return Ok(Vec::new()); // disconnected (MODEL.md §2, M4)
        }
        return kernel_of(view, kept.component_vertices(0), parallel);
    }
    // A mutable graph: the search from vertex 0 is expected to find every vertex, so it marks
    // them with one flag each.
    let mut found = VertexFlags::new(view.vertex_count());
    let backward = view.kind() == GraphKind::Directed;
    let component = view.add_reachable(0, true, backward, &mut found);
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
/// path to the beacon cannot step closer, so the test fails on its own (MODEL.md §9). With kept
/// components, `false` at once when the graph is disconnected or some vertex does not reach the
/// beacon.
pub(crate) fn is_in_kernel<V: GraphView>(
    view: &V,
    beacon: u32,
    parallel: Option<&ParallelOptions>,
) -> Result<bool, Cancelled> {
    if let Some(kept) = view.kept_components()
        && (kept.component_count() > 1 || !kept.is_reached_by_all(beacon))
    {
        return Ok(false); // disconnected, or some vertex does not reach the beacon
    }
    let witnesses = view.vertices_by_out_degree();
    in_query_arithmetic!(view, T => {
        passes_every_witness_in_order::<V, T>(view, beacon, &witnesses, parallel)
    })
}

/// Whether `beacon` is in the kernel of its own component. With kept components, `false` at once
/// when some vertex of its component does not reach the beacon.
pub(crate) fn is_in_component_kernel<V: GraphView>(
    view: &V,
    beacon: u32,
    parallel: Option<&ParallelOptions>,
) -> Result<bool, Cancelled> {
    if let Some(kept) = view.kept_components()
        && !kept.is_reached_by_all(beacon)
    {
        return Ok(false); // some vertex of its component does not reach the beacon
    }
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
    // A copy of its own, to sort: a mutable graph's component comes in no particular order.
    let mut candidates = candidates(view, component).into_owned();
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
/// an undirected graph that is all of it, since it is connected. A frozen directed graph keeps
/// them; otherwise three graph searches find them, with one flag per vertex when the component is
/// the whole graph, and with hash sets when it may be much smaller.
fn candidates<'a, V: GraphView>(view: &'a V, component: &'a [u32]) -> Cow<'a, [u32]> {
    if view.kind() == GraphKind::Undirected {
        return Cow::Borrowed(component);
    }
    if let Some(kept) = view.kept_components() {
        let component_number = kept.component_number(component[0]);
        return Cow::Borrowed(kept.reached_by_all(component_number));
    }
    if component.len() == view.vertex_count() as usize {
        let mut found = VertexFlags::new(view.vertex_count());
        let mut reaching_last = VertexFlags::new(view.vertex_count());
        let mut reached_from_last = VertexFlags::new(view.vertex_count());
        let reached_by_all = view.reached_by_all(
            component,
            &mut found,
            &mut reaching_last,
            &mut reached_from_last,
        );
        return Cow::Owned(reached_by_all);
    }
    let mut found = HashSet::new();
    let mut reaching_last = HashSet::new();
    let mut reached_from_last = HashSet::new();
    let reached_by_all = view.reached_by_all(
        component,
        &mut found,
        &mut reaching_last,
        &mut reached_from_last,
    );
    Cow::Owned(reached_by_all)
}
