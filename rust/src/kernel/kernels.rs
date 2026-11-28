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

/// The vertex kernel, ascending: empty when the graph is disconnected, or when no vertex is
/// reached from every vertex.
pub(crate) fn kernel<V: GraphView>(view: &V) -> Vec<u32> {
    if view.vertex_count() == 0 {
        return Vec::new();
    }
    let component = view.component(0);
    if component.len() < view.vertex_count() as usize {
        return Vec::new(); // disconnected (MODEL.md §2, M4)
    }
    kernel_of(view, &component)
}

/// The kernel of the component containing `vertex`, ascending: the component treated as a graph
/// of its own, since attraction never leaves it.
pub(crate) fn component_kernel<V: GraphView>(view: &V, vertex: u32) -> Vec<u32> {
    kernel_of(view, &view.component(vertex))
}

/// Whether `beacon` is in the vertex kernel. It needs no connectivity check: a vertex with no
/// path to the beacon cannot step closer, so the test fails on its own (MODEL.md §9).
pub(crate) fn is_in_kernel<V: GraphView>(view: &V, beacon: u32) -> bool {
    let witnesses = view.vertices_by_out_degree();
    in_query_arithmetic!(view, T => passes_every_witness_in_order::<V, T>(view, beacon, &witnesses))
}

/// Whether `beacon` is in the kernel of its own component.
pub(crate) fn is_in_component_kernel<V: GraphView>(view: &V, beacon: u32) -> bool {
    let witnesses = by_out_degree(view, &view.component(beacon));
    in_query_arithmetic!(view, T => passes_every_witness_in_order::<V, T>(view, beacon, &witnesses))
}

/// The smallest vertex in the kernel of `component`, or `None` when its kernel is empty. The
/// candidates are tested in ascending order, and the first that passes is the answer: the rest
/// are not tested. Each candidate tries the witnesses in their order by out-degree: a
/// move-to-front order would cost two lists of the graph's size, which a small component of a
/// large graph should not pay. The covers use it.
pub(crate) fn smallest_kernel_vertex<V: GraphView>(view: &V, component: &[u32]) -> Option<u32> {
    let mut candidates = candidates(view, component);
    candidates.sort_unstable();
    let witnesses = by_out_degree(view, component);
    in_query_arithmetic!(view, T => {
        candidates
            .into_iter()
            .find(|&candidate| passes_every_witness_in_order::<V, T>(view, candidate, &witnesses))
    })
}

/// The kernel of `component`: its candidates get the early-exit test, with the witnesses in
/// move-to-front order: fewest out-neighbors first, and a witness that eliminates a candidate
/// moves to the front. The order changes the number of steps, not the result.
fn kernel_of<V: GraphView>(view: &V, component: &[u32]) -> Vec<u32> {
    let candidates = candidates(view, component);
    if candidates.is_empty() {
        return Vec::new();
    }
    let mut order = WitnessOrder::new(&by_out_degree(view, component), view.vertex_count());
    let mut kernel: Vec<u32> = in_query_arithmetic!(view, T => {
        candidates
            .into_iter()
            .filter(|&candidate| passes_every_witness::<V, T>(view, candidate, &mut order))
            .collect()
    });
    kernel.sort_unstable();
    kernel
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

/// The early-exit test for `beacon`, witnesses in the given order.
fn passes_every_witness_in_order<V: GraphView, T: Integer>(
    view: &V,
    beacon: u32,
    witnesses: &[u32],
) -> bool {
    let mut search = view.search::<T>(beacon);
    !witnesses.iter().any(|&v| fails(&mut search, beacon, v))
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
