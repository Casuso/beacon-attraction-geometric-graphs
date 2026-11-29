//! The frozen directed graph (C#'s `FrozenDirectedGeometricGraph`).

use std::fmt;

use super::attraction_graph::AttractionGraph;
use super::attraction_graph::sealed::{Engine, Sealed};
use super::directed_graph::DirectedGraph;
use super::engines::FrozenGraph;

/// An immutable copy of a [`DirectedGeometricGraph`](crate::DirectedGeometricGraph), with the
/// same vertex ids: `d.to_frozen()`. It works as
/// [`FrozenGeometricGraph`](crate::FrozenGeometricGraph), with arcs.
#[derive(Clone)]
pub struct FrozenDirectedGeometricGraph {
    pub(crate) engine: FrozenGraph,
}

impl Sealed for FrozenDirectedGeometricGraph {
    fn engine(&self) -> Engine<'_> {
        Engine::frozen(&self.engine)
    }
}

impl AttractionGraph for FrozenDirectedGeometricGraph {}

impl DirectedGraph for FrozenDirectedGeometricGraph {}

/// A summary: `FrozenDirectedGeometricGraph { dimension: 2, decimals: 0, vertices: 3, arcs: 3 }`.
impl fmt::Debug for FrozenDirectedGeometricGraph {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter
            .debug_struct("FrozenDirectedGeometricGraph")
            .field("dimension", &self.dimension())
            .field("decimals", &self.decimals())
            .field("vertices", &self.vertex_count())
            .field("arcs", &self.arc_count())
            .finish()
    }
}
