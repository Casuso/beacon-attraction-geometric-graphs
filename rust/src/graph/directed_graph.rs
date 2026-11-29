//! What the directed graphs share (C#'s `IDirectedGeometricGraph`): their arcs.

use super::attraction_graph::AttractionGraph;
use super::engines::GraphView;
use super::links::Arc;

/// What [`DirectedGeometricGraph`](crate::DirectedGeometricGraph) and its frozen copy share:
/// arcs. Code that takes either takes `&impl DirectedGraph`.
pub trait DirectedGraph: AttractionGraph {
    /// The number of arcs: a two-way link counts twice.
    fn arc_count(&self) -> usize {
        self.engine().view().arc_count()
    }

    /// Every arc once, by its tail.
    fn arcs(&self) -> Arcs<'_> {
        Arcs {
            view: self.engine().view(),
            u: 0,
            next: 0,
        }
    }

    /// Where an object at `vertex` can move: the heads of the arcs that leave it, in no
    /// particular order (a frozen copy orders them for its index).
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    fn out_neighbors(&self, vertex: u32) -> &[u32] {
        let view = self.engine().view();
        view.check_vertex(vertex);
        view.out_neighbors(vertex)
    }

    /// The tails of the arcs into `vertex`, in no particular order.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    fn in_neighbors(&self, vertex: u32) -> &[u32] {
        let view = self.engine().view();
        view.check_vertex(vertex);
        view.in_neighbors(vertex)
    }

    /// Whether the arc `u→v` exists: one way, since `v→u` is another arc.
    ///
    /// # Panics
    ///
    /// If `u` or `v` is not a vertex of the graph.
    fn has_arc(&self, u: u32, v: u32) -> bool {
        self.engine().view().has_arc(u, v)
    }
}

/// The arcs of a directed graph: [`DirectedGraph::arcs`].
pub struct Arcs<'a> {
    view: &'a dyn GraphView,
    /// The tail whose arcs are being read, and the next of them.
    u: u32,
    next: usize,
}

impl Iterator for Arcs<'_> {
    type Item = Arc;

    fn next(&mut self) -> Option<Arc> {
        while self.u < self.view.vertex_count() {
            if let Some(&v) = self.view.out_neighbors(self.u).get(self.next) {
                self.next += 1;
                return Some(Arc::new(self.u, v));
            }
            (self.u, self.next) = (self.u + 1, 0);
        }
        None
    }
}
