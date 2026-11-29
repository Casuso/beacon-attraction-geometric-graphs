//! What the undirected graphs share (C#'s `IGeometricGraph`): their edges.

use super::attraction_graph::AttractionGraph;
use super::engines::GraphView;
use super::links::Edge;

/// What [`GeometricGraph`](crate::GeometricGraph) and its frozen copy share: edges. Code that
/// takes either takes `&impl UndirectedGraph`.
pub trait UndirectedGraph: AttractionGraph {
    /// The number of edges.
    fn edge_count(&self) -> usize {
        self.engine().view().arc_count() / 2 // an edge is two arcs, one each way
    }

    /// Every edge once, smaller id first, by its smaller id.
    fn edges(&self) -> Edges<'_> {
        Edges {
            view: self.engine().view(),
            u: 0,
            next: 0,
        }
    }

    /// The neighbors of `vertex`, in no particular order (a frozen copy orders them for its
    /// index).
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    fn neighbors(&self, vertex: u32) -> &[u32] {
        let view = self.engine().view();
        view.check_vertex(vertex);
        view.out_neighbors(vertex)
    }

    /// Whether the edge `u–v` exists, in either order.
    ///
    /// # Panics
    ///
    /// If `u` or `v` is not a vertex of the graph.
    fn has_edge(&self, u: u32, v: u32) -> bool {
        self.engine().view().has_arc(u, v)
    }
}

/// The edges of an undirected graph: [`UndirectedGraph::edges`].
pub struct Edges<'a> {
    view: &'a dyn GraphView,
    /// The vertex whose neighbors are being read, and the next of them.
    u: u32,
    next: usize,
}

impl Iterator for Edges<'_> {
    type Item = Edge;

    fn next(&mut self) -> Option<Edge> {
        while self.u < self.view.vertex_count() {
            let neighbors = self.view.out_neighbors(self.u);
            while let Some(&v) = neighbors.get(self.next) {
                self.next += 1;
                if self.u < v {
                    return Some(Edge::new(self.u, v));
                }
            }
            (self.u, self.next) = (self.u + 1, 0);
        }
        None
    }
}
