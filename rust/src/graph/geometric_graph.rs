//! The mutable undirected graph (C#'s `GeometricGraph`).

use std::borrow::Borrow;
use std::fmt;

use super::attraction_graph::AttractionGraph;
use super::attraction_graph::sealed::{Engine, Sealed};
use super::directed_geometric_graph::DirectedGeometricGraph;
use super::engines::{FrozenGraph, GraphKind, MutableGraph};
use super::errors::GraphError;
use super::frozen_geometric_graph::FrozenGeometricGraph;
use super::index_kind::NeighborIndexKind;
use super::undirected_graph::UndirectedGraph;
use crate::numerics::coordinate::Coordinate;
use crate::parallelism::parallel_loop::run_with;
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// A mutable undirected geometric graph (MODEL.md §2): vertices at points with exact
/// coordinates, joined by straight edges. Every operation is validated when it is made
/// (MODEL.md §2, M2): one that would make the graph invalid returns an error listing every
/// violation, and leaves the graph unchanged.
///
/// ```
/// use beacon_attraction::{GeometricGraph, UndirectedGraph};
///
/// let mut g = GeometricGraph::new(2, 1)?; // 2D, one decimal
/// let u = g.add_vertex([0.5, 2.0])?;
/// let v = g.add_vertex(["1.5", "2"])?;
/// assert_eq!(g.add_edge(u, v)?, true); // false: it already existed
/// assert!(g.add_vertex([1.0, 2.0]).is_err()); // inside the edge
/// assert_eq!(g.edges().count(), 1);
/// # Ok::<(), beacon_attraction::GraphError>(())
/// ```
#[derive(Clone)]
pub struct GeometricGraph {
    pub(crate) engine: MutableGraph,
}

impl GeometricGraph {
    /// An empty graph of `dimension` axes whose coordinates have at most `decimals` places
    /// (`0..=28`; MODEL.md §8.1). Both are fixed for the graph's life.
    ///
    /// # Errors
    ///
    /// [`GraphError::InvalidDimension`] for no dimension, [`GraphError::InvalidDecimals`] above
    /// 28.
    pub fn new(dimension: usize, decimals: u8) -> Result<GeometricGraph, GraphError> {
        let engine = MutableGraph::new(dimension, decimals, GraphKind::Undirected, true)?;
        Ok(GeometricGraph { engine })
    }

    /// An empty graph that skips the geometric checks, for trusted input (MODEL.md §2): coincident
    /// positions and vertices inside segments. Results on a graph that breaks them are
    /// unspecified. The precision and size of every coordinate, and self-loops, are still checked.
    ///
    /// # Errors
    ///
    /// As [`new`](GeometricGraph::new).
    pub fn without_validation(
        dimension: usize,
        decimals: u8,
    ) -> Result<GeometricGraph, GraphError> {
        let engine = MutableGraph::new(dimension, decimals, GraphKind::Undirected, false)?;
        Ok(GeometricGraph { engine })
    }

    /// A graph with these vertices, in order, then these edges: the cheap order to validate. Its
    /// dimension is that of the points.
    ///
    /// ```
    /// use beacon_attraction::{GeometricGraph, UndirectedGraph};
    ///
    /// let g = GeometricGraph::from_points(0, [[0, 0], [2, 0], [4, 1]], [(0, 1), (1, 2)])?;
    /// assert_eq!(g.edge_count(), 2);
    /// # Ok::<(), beacon_attraction::GraphError>(())
    /// ```
    ///
    /// # Errors
    ///
    /// [`GraphError::InvalidDimension`] when there are no points, and the errors of
    /// [`add_vertex`](GeometricGraph::add_vertex) and [`add_edge`](GeometricGraph::add_edge).
    ///
    /// # Panics
    ///
    /// If an edge names a vertex that does not exist.
    pub fn from_points<P, C, E>(
        decimals: u8,
        points: impl IntoIterator<Item = P>,
        edges: impl IntoIterator<Item = E>,
    ) -> Result<GeometricGraph, GraphError>
    where
        P: IntoIterator<Item = C>,
        C: Coordinate,
        E: Borrow<(u32, u32)>,
    {
        let points: Vec<Vec<C>> = points
            .into_iter()
            .map(|point| point.into_iter().collect())
            .collect();
        let dimension = points.first().map_or(0, Vec::len);
        let mut graph = GeometricGraph::new(dimension, decimals)?;
        for point in points {
            graph.add_vertex(point)?;
        }
        for edge in edges {
            let &(u, v) = edge.borrow();
            graph.add_edge(u, v)?;
        }
        Ok(graph)
    }

    /// Adds a vertex and returns its id, the next one (0, 1, 2, …).
    ///
    /// # Errors
    ///
    /// [`GraphError::Violations`] when the vertex coincides with another or lies inside an edge,
    /// or has a coordinate with too many decimals or too large; the coordinate errors of
    /// [`GraphError`] when it is not one.
    pub fn add_vertex<C: Coordinate>(
        &mut self,
        coordinates: impl IntoIterator<Item = C>,
    ) -> Result<u32, GraphError> {
        self.engine.add_vertex(coordinates)
    }

    /// Moves a vertex to a new position; a rejected move leaves it where it was.
    ///
    /// # Errors
    ///
    /// As [`add_vertex`](GeometricGraph::add_vertex), and when one of the vertex's edges, in its
    /// new place, would pass through another vertex.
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

    /// Adds the edge `u–v`: `Ok(true)` if it is new, `Ok(false)` if it already existed (in
    /// either order), which changes nothing.
    ///
    /// # Errors
    ///
    /// [`GraphError::Violations`] for a self-loop, or an edge that would pass through another
    /// vertex.
    ///
    /// # Panics
    ///
    /// If `u` or `v` is not a vertex of the graph.
    pub fn add_edge(&mut self, u: u32, v: u32) -> Result<bool, GraphError> {
        self.engine.add_arc(u, v)
    }

    /// Removes a vertex and its edges. Every vertex above it takes the id one below its own,
    /// and every edge follows its vertices, so the ids stay `0` to `vertex_count() − 1`
    /// (MODEL.md §2, "Removing a vertex"). An id kept from before may name another vertex after
    /// it, or none; results and frozen copies made before keep their numbering. Removing a
    /// vertex cannot make a graph invalid, so it is never rejected.
    ///
    /// A costly operation: every id above the vertex stored in the graph changes, so it costs
    /// `O(V·d + E)`, where adding or removing an edge costs its degree. A graph that loses many
    /// vertices is cheaper built again without them.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    pub fn remove_vertex(&mut self, vertex: u32) {
        self.engine.remove_vertex(vertex);
    }

    /// Removes the edge `u–v`: `true` if it existed. Removing an edge cannot make a graph
    /// invalid, so it is never rejected.
    ///
    /// # Panics
    ///
    /// If `u` or `v` is not a vertex of the graph.
    pub fn remove_edge(&mut self, u: u32, v: u32) -> bool {
        self.engine.remove_arc(u, v)
    }

    /// A directed copy with the same vertex ids: each edge becomes its two arcs, one each way,
    /// and every query gives the same result. Later changes to this graph do not affect it.
    pub fn to_directed(&self) -> DirectedGeometricGraph {
        DirectedGeometricGraph {
            engine: self.engine.to_directed(),
        }
    }

    /// An immutable copy with the same vertex ids, ready for fast queries from any number of
    /// threads. Its results never go stale; later changes to this graph do not affect it.
    pub fn to_frozen(&self) -> FrozenGeometricGraph {
        FrozenGeometricGraph {
            engine: FrozenGraph::new(&self.engine),
        }
    }

    /// [`to_frozen`](GeometricGraph::to_frozen), with the steps found as `index` says and the copy
    /// built as `parallel` says: the vertices' neighbors arranged for the index, and with
    /// [`NeighborIndexKind::Precomputed`] every step computed (`V²` steps, one row per beacon), in
    /// parallel, and cancelled through the options' token.
    ///
    /// ```
    /// use beacon_attraction::{AttractionGraph, GeometricGraph, NeighborIndexKind, ParallelOptions};
    ///
    /// let g = GeometricGraph::from_points(0, [[0, 0], [2, 0], [4, 1]], [(0, 1), (1, 2)])?;
    /// let p = g.to_frozen_with(NeighborIndexKind::Precomputed, &ParallelOptions::default()).unwrap();
    /// assert_eq!(p.kernel(), g.kernel()); // every step is a lookup now
    /// # Ok::<(), beacon_attraction::GraphError>(())
    /// ```
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the copy is built.
    pub fn to_frozen_with(
        &self,
        index: NeighborIndexKind,
        parallel: &ParallelOptions,
    ) -> Result<FrozenGeometricGraph, Cancelled> {
        let engine = run_with(parallel, || {
            FrozenGraph::with_options(&self.engine, index, Some(parallel), None, None)
        })?;
        Ok(FrozenGeometricGraph { engine })
    }
}

impl Sealed for GeometricGraph {
    fn engine(&self) -> Engine<'_> {
        Engine::mutable(&self.engine)
    }
}

impl AttractionGraph for GeometricGraph {}

impl UndirectedGraph for GeometricGraph {}

/// A summary: `GeometricGraph { dimension: 2, decimals: 1, vertices: 3, edges: 2 }`.
impl fmt::Debug for GeometricGraph {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter
            .debug_struct("GeometricGraph")
            .field("dimension", &self.dimension())
            .field("decimals", &self.decimals())
            .field("vertices", &self.vertex_count())
            .field("edges", &self.edge_count())
            .finish()
    }
}
