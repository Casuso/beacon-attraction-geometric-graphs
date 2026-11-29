//! What the algorithms read from a graph, mutable or frozen, undirected or directed (C#'s
//! `IGraphView`).

use std::borrow::Cow;
use std::collections::HashSet;

use super::GraphKind;
use crate::indexes::neighbor_index::{NeighborIndex, Search};
use crate::numerics::arithmetic::ArithmeticPath;
use crate::numerics::decimal::Decimal;
use crate::numerics::integer::Integer;
use crate::numerics::precision::Precision;
use crate::parallelism::parallel_thresholds::ParallelThresholds;

/// What the algorithms read from a graph's engine. They work on arcs: a step from `u` follows an
/// arc `u→v`. An undirected graph has both arcs of every edge, and its in-neighbors are its
/// out-neighbors.
///
/// The algorithms are generic over it, so each engine gets its own compiled copy, with no
/// dynamic dispatch; the iterators of links read it as `&dyn GraphView`.
pub(crate) trait GraphView: Sync {
    fn dimension(&self) -> usize;

    fn kind(&self) -> GraphKind;

    fn precision(&self) -> Precision;

    fn vertex_count(&self) -> u32;

    /// The number of arcs: two per edge in an undirected graph.
    fn arc_count(&self) -> usize;

    /// The coordinates of a vertex as stored, `value × 10^k`.
    fn position(&self, vertex: u32) -> &[i128];

    /// Where a step from `vertex` can move: the heads of its arcs, its neighbors in an
    /// undirected graph.
    fn out_neighbors(&self, vertex: u32) -> &[u32];

    /// What can step to `vertex`: the tails of the arcs into it, its neighbors in an undirected
    /// graph.
    fn in_neighbors(&self, vertex: u32) -> &[u32];

    /// The integer type of a query, from the coordinate differences (MODEL.md §8.2).
    fn query_arithmetic(&self) -> ArithmeticPath;

    /// How the steepest neighbor is found (MODEL.md §7).
    fn neighbor_index(&self) -> &NeighborIndex;

    /// The sizes from which the algorithms run in parallel on this graph: its index's own, which
    /// depend on what a step costs there. A frozen copy keeps them, so that tests and benchmarks
    /// can set others.
    fn thresholds(&self) -> ParallelThresholds {
        self.neighbor_index().thresholds()
    }

    /// Whether the steps are stored, precomputed, rather than computed (MODEL.md §7): then a
    /// lookup is cheaper than keeping the steps found.
    fn stores_steps(&self) -> bool {
        matches!(self.neighbor_index(), NeighborIndex::Precomputed(_))
    }

    /// Every vertex, fewest out-neighbors first (ties in no particular order): the witness order
    /// of the kernel tests (MODEL.md §9). A frozen graph keeps it; a mutable graph sorts on each
    /// call.
    fn vertices_by_out_degree(&self) -> Cow<'_, [u32]>;

    /// A search for the steps toward `beacon`, in the integer type `T`.
    fn search<T: Integer>(&self, beacon: u32) -> Search<'_, Self, T>
    where
        Self: Sized,
    {
        self.neighbor_index().search(self, beacon)
    }

    /// Panics if `vertex` is not a vertex of the graph, as `slice[i]` does: an unknown id is a
    /// bug in the calling code.
    fn check_vertex(&self, vertex: u32) {
        let count = self.vertex_count();
        assert!(
            vertex < count,
            "vertex {vertex} does not exist (the graph has {count})"
        );
    }

    /// The coordinates of a vertex in original units, exactly.
    fn coordinates(&self, vertex: u32) -> Vec<Decimal> {
        self.check_vertex(vertex);
        let precision = self.precision();
        self.position(vertex)
            .iter()
            .map(|&scaled| precision.to_decimal(scaled))
            .collect()
    }

    /// Whether `u→v` is an arc (in an undirected graph, whether `u–v` is an edge), by searching
    /// the shorter list: the out-neighbors of `u` or the in-neighbors of `v`.
    fn has_arc(&self, u: u32, v: u32) -> bool {
        self.check_vertex(u);
        self.check_vertex(v);
        let (out_of_u, into_v) = (self.out_neighbors(u), self.in_neighbors(v));
        if out_of_u.len() <= into_v.len() {
            return out_of_u.contains(&v);
        }
        into_v.contains(&u)
    }

    /// `vertices` by number of out-neighbors, fewest first, ties in no particular order.
    fn sort_by_out_degree(&self, vertices: &[u32]) -> Vec<u32> {
        let mut sorted = vertices.to_vec();
        sorted.sort_by_key(|&v| self.out_neighbors(v).len());
        sorted
    }

    /// The component of `start`, in no particular order: its connected component, or in a
    /// directed graph its weakly connected one (the arcs taken either way). Attraction never
    /// leaves it (MODEL.md §6).
    fn component(&self, start: u32) -> Vec<u32> {
        let mut component = HashSet::new();
        let backward = self.kind() == GraphKind::Directed;
        self.add_reachable(start, true, backward, &mut component);
        component.into_iter().collect()
    }

    /// Every component of the graph, as [`component`](GraphView::component) gives them, each with
    /// its vertices ascending, in the order of their smallest vertex.
    fn components(&self) -> Vec<Vec<u32>> {
        let mut found = vec![false; self.vertex_count() as usize];
        let mut components = Vec::new();
        for v in 0..self.vertex_count() {
            if found[v as usize] {
                continue;
            }
            let mut component = self.component(v);
            component.sort_unstable();
            for &u in &component {
                found[u as usize] = true;
            }
            components.push(component);
        }
        components
    }

    /// Adds `start` to `found`, which does not hold it yet, with every vertex it reaches through
    /// vertices not in it: along the arcs when `forward`, against them when `backward`, or both
    /// ways (in an undirected graph the two are the same).
    fn add_reachable(&self, start: u32, forward: bool, backward: bool, found: &mut HashSet<u32>) {
        found.insert(start);
        let mut stack = vec![start];
        while let Some(u) = stack.pop() {
            let outgoing = if forward { self.out_neighbors(u) } else { &[] };
            let incoming = if backward { self.in_neighbors(u) } else { &[] };
            for &v in outgoing.iter().chain(incoming) {
                if found.insert(v) {
                    stack.push(v);
                }
            }
        }
    }
}
