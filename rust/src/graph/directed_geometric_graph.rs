//! The mutable directed graph (C#'s `DirectedGeometricGraph`).

use std::borrow::Borrow;
use std::fmt;

use super::attraction_graph::AttractionGraph;
use super::attraction_graph::sealed::{Engine, Sealed};
use super::directed_graph::DirectedGraph;
use super::engines::{FrozenGraph, GraphKind, MutableGraph};
use super::errors::GraphError;
use super::frozen_directed_geometric_graph::FrozenDirectedGeometricGraph;
use super::geometric_graph::GeometricGraph;
use super::index_kind::NeighborIndexKind;
use crate::numerics::coordinate::Coordinate;
use crate::parallelism::parallel_loop::run_with;
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// A mutable directed geometric graph (MODEL.md §2, M1): its links are arcs, and an object moves
/// along an arc only toward its head. Two opposite arcs may both exist. Validity is that of the
/// segments, so an arc whose opposite arc exists is never rejected. Otherwise it works as
/// [`GeometricGraph`].
///
/// ```
/// use beacon_attraction::{DirectedGeometricGraph, DirectedGraph};
///
/// let mut d = DirectedGeometricGraph::from_points(0, [[0, 0], [4, 0], [8, 0]], [(0, 1), (1, 2), (2, 1)])?;
/// assert_eq!(d.arc_count(), 3);
/// assert!(d.has_arc(2, 1) && !d.has_arc(1, 0));
/// assert!(d.remove_arc(1, 2)); // the arc 2→1 stays
/// # Ok::<(), beacon_attraction::GraphError>(())
/// ```
#[derive(Clone)]
pub struct DirectedGeometricGraph {
    pub(crate) engine: MutableGraph,
}

impl DirectedGeometricGraph {
    /// An empty directed graph; the arguments are those of [`GeometricGraph::new`].
    ///
    /// # Errors
    ///
    /// As [`GeometricGraph::new`].
    pub fn new(dimension: usize, decimals: u8) -> Result<DirectedGeometricGraph, GraphError> {
        let engine = MutableGraph::new(dimension, decimals, GraphKind::Directed, true)?;
        Ok(DirectedGeometricGraph { engine })
    }

    /// An empty directed graph that skips the geometric checks, as
    /// [`GeometricGraph::without_validation`].
    ///
    /// # Errors
    ///
    /// As [`GeometricGraph::new`].
    pub fn without_validation(
        dimension: usize,
        decimals: u8,
    ) -> Result<DirectedGeometricGraph, GraphError> {
        let engine = MutableGraph::new(dimension, decimals, GraphKind::Directed, false)?;
        Ok(DirectedGeometricGraph { engine })
    }

    /// A directed graph with these vertices, in order, then these arcs `(tail, head)`, as
    /// [`GeometricGraph::from_points`].
    ///
    /// # Errors
    ///
    /// As [`GeometricGraph::from_points`].
    ///
    /// # Panics
    ///
    /// If an arc names a vertex that does not exist.
    pub fn from_points<P, C, A>(
        decimals: u8,
        points: impl IntoIterator<Item = P>,
        arcs: impl IntoIterator<Item = A>,
    ) -> Result<DirectedGeometricGraph, GraphError>
    where
        P: IntoIterator<Item = C>,
        C: Coordinate,
        A: Borrow<(u32, u32)>,
    {
        let points: Vec<Vec<C>> = points
            .into_iter()
            .map(|point| point.into_iter().collect())
            .collect();
        let dimension = points.first().map_or(0, Vec::len);
        let mut graph = DirectedGeometricGraph::new(dimension, decimals)?;
        for point in points {
            graph.add_vertex(point)?;
        }
        for arc in arcs {
            let &(u, v) = arc.borrow();
            graph.add_arc(u, v)?;
        }
        Ok(graph)
    }

    /// Adds a vertex and returns its id, as [`GeometricGraph::add_vertex`].
    ///
    /// # Errors
    ///
    /// As [`GeometricGraph::add_vertex`].
    pub fn add_vertex<C: Coordinate>(
        &mut self,
        coordinates: impl IntoIterator<Item = C>,
    ) -> Result<u32, GraphError> {
        self.engine.add_vertex(coordinates)
    }

    /// Moves a vertex, as [`GeometricGraph::move_vertex`]; its segments are checked whichever
    /// way their arcs go.
    ///
    /// # Errors
    ///
    /// As [`GeometricGraph::move_vertex`].
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    pub fn move_vertex<C: Coordinate>(
        &mut self,
        vertex: u32,
        to: impl IntoIterator<Item = C>,
    ) -> Result<(), GraphError> {
        self.engine.move_vertex(vertex, to)
    }

    /// Adds the arc `u→v`: `Ok(true)` if it is new, `Ok(false)` if it already existed. It is
    /// checked only when its segment is new: beside its opposite arc it is never rejected.
    ///
    /// # Errors
    ///
    /// [`GraphError::Violations`] for a self-loop, or a new segment that would pass through
    /// another vertex.
    ///
    /// # Panics
    ///
    /// If `u` or `v` is not a vertex of the graph.
    pub fn add_arc(&mut self, u: u32, v: u32) -> Result<bool, GraphError> {
        self.engine.add_arc(u, v)
    }

    /// Removes a vertex and its arcs, both ways. Every vertex above it takes the id one below its own,
    /// and every arc follows its vertices, so the ids stay `0` to `vertex_count() − 1`
    /// (MODEL.md §2, "Removing a vertex"). An id kept from before may name another vertex after
    /// it, or none; results and frozen copies made before keep their numbering. Removing a
    /// vertex cannot make a graph invalid, so it is never rejected.
    ///
    /// A costly operation: every id above the vertex stored in the graph changes, so it costs
    /// `O(V·d + E)`, where adding or removing an arc costs its degree. A graph that loses many
    /// vertices is cheaper built again without them.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    pub fn remove_vertex(&mut self, vertex: u32) {
        self.engine.remove_vertex(vertex);
    }

    /// Removes the arc `u→v`: `true` if it existed. The arc `v→u`, if any, stays, and so does
    /// their segment.
    ///
    /// # Panics
    ///
    /// If `u` or `v` is not a vertex of the graph.
    pub fn remove_arc(&mut self, u: u32, v: u32) -> bool {
        self.engine.remove_arc(u, v)
    }

    /// An undirected copy with the same vertex ids: an edge on each segment, whether one arc lies
    /// on it or two. It loses the directions.
    pub fn to_undirected(&self) -> GeometricGraph {
        GeometricGraph {
            engine: self.engine.to_undirected(),
        }
    }

    /// An immutable copy with the same vertex ids, as [`GeometricGraph::to_frozen`].
    pub fn to_frozen(&self) -> FrozenDirectedGeometricGraph {
        FrozenDirectedGeometricGraph {
            engine: FrozenGraph::new(&self.engine),
        }
    }

    /// [`to_frozen`](DirectedGeometricGraph::to_frozen), with the steps found as `index` says and
    /// the copy built as `parallel` says, as [`GeometricGraph::to_frozen_with`].
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the copy is built.
    pub fn to_frozen_with(
        &self,
        index: NeighborIndexKind,
        parallel: &ParallelOptions,
    ) -> Result<FrozenDirectedGeometricGraph, Cancelled> {
        let engine = run_with(parallel, || {
            FrozenGraph::with_options(&self.engine, index, Some(parallel), None, None)
        })?;
        Ok(FrozenDirectedGeometricGraph { engine })
    }
}

impl Sealed for DirectedGeometricGraph {
    fn engine(&self) -> Engine<'_> {
        Engine::mutable(&self.engine)
    }
}

impl AttractionGraph for DirectedGeometricGraph {}

impl DirectedGraph for DirectedGeometricGraph {}

/// A summary: `DirectedGeometricGraph { dimension: 2, decimals: 0, vertices: 3, arcs: 3 }`.
impl fmt::Debug for DirectedGeometricGraph {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter
            .debug_struct("DirectedGeometricGraph")
            .field("dimension", &self.dimension())
            .field("decimals", &self.decimals())
            .field("vertices", &self.vertex_count())
            .field("arcs", &self.arc_count())
            .finish()
    }
}
