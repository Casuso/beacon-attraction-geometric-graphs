//! What the algorithms read from a graph, mutable or frozen, undirected or directed (C#'s
//! `IGraphView`).

use std::borrow::Cow;
use std::collections::HashSet;

use super::GraphKind;
use super::component_table::ComponentTable;
use super::vertex_set::{VertexFlags, VertexSet};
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

    /// The components a frozen graph finds once and keeps, with the vertices reached by all of
    /// each (MODEL.md §9, "Components"); `None` for a mutable graph, whose components change with
    /// every link, so its queries search them on each call.
    fn kept_components(&self) -> Option<&ComponentTable>;

    /// The component of `start`: its connected component, or in a directed graph its weakly
    /// connected one (the arcs taken either way). Attraction never leaves it (MODEL.md §6). A
    /// frozen graph lends the one it keeps, ascending, with no copy. A mutable graph searches it,
    /// keeping what it finds in a hash set, since the component may be much smaller than the
    /// graph, and gives its vertices in no particular order.
    fn component(&self, start: u32) -> Cow<'_, [u32]>
    where
        Self: Sized,
    {
        if let Some(kept) = self.kept_components() {
            let component_number = kept.component_number(start);
            return Cow::Borrowed(kept.component_vertices(component_number));
        }
        let mut found = HashSet::new();
        let backward = self.kind() == GraphKind::Directed;
        Cow::Owned(self.add_reachable(start, true, backward, &mut found))
    }

    /// Every component of the graph, each with its vertices ascending, in the order of their
    /// smallest vertex. A frozen graph lends the ones it keeps, with no copy. A mutable graph
    /// searches them, with one flag per vertex: the searches cover the whole graph.
    fn components(&self) -> Vec<Cow<'_, [u32]>>
    where
        Self: Sized,
    {
        if let Some(kept) = self.kept_components() {
            return (0..kept.component_count())
                .map(|c| Cow::Borrowed(kept.component_vertices(c)))
                .collect();
        }
        let mut found = VertexFlags::new(self.vertex_count());
        let backward = self.kind() == GraphKind::Directed;
        let mut components = Vec::new();
        for v in 0..self.vertex_count() {
            if found.contains(v) {
                continue;
            }
            let mut component = self.add_reachable(v, true, backward, &mut found);
            component.sort_unstable();
            components.push(Cow::Owned(component));
        }
        components
    }

    /// Adds `start` to `found`, which does not hold it yet, with every vertex it reaches through
    /// vertices not in it: along the arcs when `forward`, against them when `backward`, or both
    /// ways (in an undirected graph the two are the same). Returns the vertices it added, `start`
    /// first.
    fn add_reachable<S: VertexSet>(
        &self,
        start: u32,
        forward: bool,
        backward: bool,
        found: &mut S,
    ) -> Vec<u32>
    where
        Self: Sized,
    {
        found.insert(start);
        // A breadth-first search whose queue is the list it returns.
        let mut reached = vec![start];
        let mut next = 0;
        while next < reached.len() {
            let u = reached[next];
            next += 1;
            let outgoing = if forward { self.out_neighbors(u) } else { &[] };
            let incoming = if backward { self.in_neighbors(u) } else { &[] };
            for &v in outgoing.iter().chain(incoming) {
                if found.insert(v) {
                    reached.push(v);
                }
            }
        }
        reached
    }

    /// The vertices of `component`, a weakly connected component of a directed graph, that every
    /// vertex of it reaches, ascending: its strongly connected part that no arc leaves (its sink
    /// part, MODEL.md §6, result 5), when it has just one; otherwise none.
    ///
    /// The component is searched backward, against the arcs, from each vertex not found yet. If
    /// some vertex `m` is reached by every vertex, the last search starts at one too: the search
    /// that finds `m` starts at a vertex that `m` reaches, which every vertex then reaches, so that
    /// search finds every vertex not found before. One more backward search tells whether every
    /// vertex reaches that start. If so, the vertices that every vertex reaches are those the
    /// start reaches: each of them reaches the start back, so they are its strongly connected
    /// part. Three searches, linear in the component's size (MODEL.md §9).
    ///
    /// Each search marks what it finds in a set of its own: `found`, `reaching_last` and
    /// `reached_from_last`, which must hold no vertex of the component yet. A search never leaves
    /// the component, so a caller that runs this on every component of a graph can pass the same
    /// three sets for all of them.
    fn reached_by_all<S: VertexSet>(
        &self,
        component: &[u32],
        found: &mut S,
        reaching_last: &mut S,
        reached_from_last: &mut S,
    ) -> Vec<u32>
    where
        Self: Sized,
    {
        let mut last = component[0];
        for &v in component {
            if !found.contains(v) {
                last = v;
                self.add_reachable(v, false, true, found);
            }
        }
        let reaching = self.add_reachable(last, false, true, reaching_last);
        if reaching.len() < component.len() {
            return Vec::new(); // two or more parts that no arc leaves
        }
        let mut part = self.add_reachable(last, true, false, reached_from_last);
        part.sort_unstable();
        part
    }
}
