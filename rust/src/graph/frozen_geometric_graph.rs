//! The frozen undirected graph (C#'s `FrozenGeometricGraph`).

use std::fmt;

use super::attraction_graph::AttractionGraph;
use super::attraction_graph::sealed::{Engine, Sealed};
use super::engines::FrozenGraph;
use super::undirected_graph::UndirectedGraph;

/// An immutable copy of a [`GeometricGraph`](crate::GeometricGraph), with the same vertex ids:
/// `g.to_frozen()`. It has no operations, its results never go stale, and any number of threads
/// can query it at once: it is `Send + Sync`, shared through a reference or
/// `std::sync::Arc`.
#[derive(Clone)]
pub struct FrozenGeometricGraph {
    pub(crate) engine: FrozenGraph,
}

impl Sealed for FrozenGeometricGraph {
    fn engine(&self) -> Engine<'_> {
        Engine::frozen(&self.engine)
    }
}

impl AttractionGraph for FrozenGeometricGraph {}

impl UndirectedGraph for FrozenGeometricGraph {}

/// A summary: `FrozenGeometricGraph { dimension: 2, decimals: 1, vertices: 3, edges: 2 }`.
impl fmt::Debug for FrozenGeometricGraph {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter
            .debug_struct("FrozenGeometricGraph")
            .field("dimension", &self.dimension())
            .field("decimals", &self.decimals())
            .field("vertices", &self.vertex_count())
            .field("edges", &self.edge_count())
            .finish()
    }
}
