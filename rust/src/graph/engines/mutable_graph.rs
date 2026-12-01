//! The engine of the mutable graphs (C#'s `MutableGraph`).

use std::borrow::Cow;
use std::collections::HashSet;
use std::ops::Range;

use super::{ComponentTable, GraphKind, GraphView};
use crate::graph::errors::{GraphError, Violation};
use crate::graph::links::Segment;
use crate::indexes::neighbor_index::NeighborIndex;
use crate::numerics::arithmetic::{self, ArithmeticPath};
use crate::numerics::coordinate::Coordinate;
use crate::numerics::precision::{Precision, ScaleError};
use crate::validation::graph_validator::GraphValidator;

/// The engine of the mutable graphs: `GeometricGraph` and `DirectedGeometricGraph` keep their
/// vertices and links here; they differ only in how they name the links (edges or arcs). Every
/// operation is checked when it is called; a rejected operation returns an error and leaves the
/// graph unchanged, so the graph is always valid (unless validation is off).
///
/// Storage: a vertex is its id. Coordinates live in one flat list of scaled integers
/// (`value × 10^k`), `dimension` per vertex. Links are stored as arcs: one list of out-neighbors
/// per vertex and, in a directed graph, one of in-neighbors. An undirected graph has both arcs
/// of every edge, so its in-neighbors are its out-neighbors and it keeps only those: adding the
/// arc `u→v` to it adds `v→u` too, which is the edge `u–v`.
///
/// Validity is that of the segments (MODEL.md §2, M2). The validator keeps the segments: an
/// edge, or the one or two arcs between two vertices. An arc is checked only when its segment is
/// new, and the segment goes when its last arc does.
#[derive(Clone, Debug)]
pub(crate) struct MutableGraph {
    dimension: usize,
    kind: GraphKind,
    precision: Precision,
    coordinates: Vec<i128>,
    out_neighbors: Vec<Vec<u32>>,
    /// The in-neighbors, in a directed graph only: an undirected graph's are its out-neighbors.
    in_neighbors: Vec<Vec<u32>>,
    arc_count: usize,
    /// `None`: the geometric checks are off.
    validator: Option<GraphValidator>,
    /// The bounding box, per axis. It only grows, so the bit length it gives is an upper bound.
    lowest: Vec<i128>,
    highest: Vec<i128>,
    /// Always the linear scan: a mutable graph changes too often to keep a structure.
    index: NeighborIndex,
    /// Tests only: every query computes with the big integer (MODEL.md §8.2).
    reference_mode: bool,
}

impl MutableGraph {
    /// An empty graph of `dimension` axes and `decimals` places, whose links are edges or arcs,
    /// with or without the geometric checks.
    pub(crate) fn new(
        dimension: usize,
        decimals: u8,
        kind: GraphKind,
        validate: bool,
    ) -> Result<MutableGraph, GraphError> {
        if dimension == 0 {
            return Err(GraphError::InvalidDimension(dimension));
        }
        let Some(precision) = Precision::new(decimals) else {
            return Err(GraphError::InvalidDecimals(decimals));
        };
        Ok(MutableGraph {
            dimension,
            kind,
            precision,
            coordinates: Vec::new(),
            out_neighbors: Vec::new(),
            in_neighbors: Vec::new(),
            arc_count: 0,
            validator: validate.then(|| GraphValidator::new(dimension)),
            lowest: vec![0; dimension],
            highest: vec![0; dimension],
            index: NeighborIndex::Linear,
            reference_mode: false,
        })
    }

    /// Adds a vertex and returns its id, the next one (0, 1, 2, …).
    pub(crate) fn add_vertex<C: Coordinate>(
        &mut self,
        coordinates: impl IntoIterator<Item = C>,
    ) -> Result<u32, GraphError> {
        let vertex = self.vertex_count();
        assert!(
            vertex < u32::MAX,
            "a graph holds at most {} vertices",
            u32::MAX
        );
        let position = self.scale(coordinates, vertex)?;
        if let Some(validator) = &self.validator {
            let path = self.validation_arithmetic(Some(&position));
            let violations = validator.check_add_vertex(&self.coordinates, &position, vertex, path);
            if !violations.is_empty() {
                return Err(GraphError::Violations(violations));
            }
        }

        self.coordinates.extend_from_slice(&position);
        self.out_neighbors.push(Vec::new());
        if self.kind == GraphKind::Directed {
            self.in_neighbors.push(Vec::new());
        }
        self.extend_box(&position, vertex == 0);
        if let Some(validator) = &mut self.validator {
            validator.vertex_added(vertex, &position);
        }
        Ok(vertex)
    }

    /// Moves a vertex to a new position; a rejected move leaves it where it was.
    pub(crate) fn move_vertex<C: Coordinate>(
        &mut self,
        vertex: u32,
        to: impl IntoIterator<Item = C>,
    ) -> Result<(), GraphError> {
        self.check_vertex(vertex);
        let position = self.scale(to, vertex)?;
        if let Some(validator) = &self.validator {
            let path = self.validation_arithmetic(Some(&position));
            let segment_neighbors = self.segment_neighbors(vertex);
            let violations = validator.check_move_vertex(
                &self.coordinates,
                vertex,
                &position,
                &segment_neighbors,
                path,
            );
            if !violations.is_empty() {
                return Err(GraphError::Violations(violations));
            }
        }

        // The validator finds vertices by position, so it is told before and after the move.
        let range = self.range(vertex);
        if let Some(validator) = &mut self.validator {
            validator.vertex_moving(&self.coordinates[range.clone()]);
        }
        self.coordinates[range].copy_from_slice(&position);
        if let Some(validator) = &mut self.validator {
            validator.vertex_moved(vertex, &position);
        }
        self.extend_box(&position, false);
        Ok(())
    }

    /// Adds the arc `u→v`, the edge `u–v` in an undirected graph. `Ok(false)` if it already
    /// exists; nothing changes then.
    pub(crate) fn add_arc(&mut self, u: u32, v: u32) -> Result<bool, GraphError> {
        self.check_vertex(u);
        self.check_vertex(v);
        if u == v {
            return Err(GraphError::Violations(vec![Violation::SelfLoop {
                vertex: u,
            }]));
        }
        if self.has_arc(u, v) {
            return Ok(false);
        }

        // The segment is new unless the opposite arc lies on it already. An undirected graph
        // never has that arc here: it is this one.
        let new_segment = self.kind == GraphKind::Undirected || !self.has_arc(v, u);
        if new_segment && let Some(validator) = &self.validator {
            let path = self.validation_arithmetic(None);
            let violations = validator.check_add_segment(&self.coordinates, u, v, path);
            if !violations.is_empty() {
                return Err(GraphError::Violations(violations));
            }
        }

        self.out_neighbors[u as usize].push(v);
        match self.kind {
            GraphKind::Undirected => {
                self.out_neighbors[v as usize].push(u);
                self.arc_count += 2;
            }
            GraphKind::Directed => {
                self.in_neighbors[v as usize].push(u);
                self.arc_count += 1;
            }
        }
        if new_segment && let Some(validator) = &mut self.validator {
            validator.segment_added(Segment::new(u, v));
        }
        Ok(true)
    }

    /// Removes the arc `u→v`, the edge `u–v` in an undirected graph. `false` if there was none.
    pub(crate) fn remove_arc(&mut self, u: u32, v: u32) -> bool {
        self.check_vertex(u);
        self.check_vertex(v);
        if !remove_from(&mut self.out_neighbors[u as usize], v) {
            return false;
        }
        match self.kind {
            GraphKind::Undirected => {
                remove_from(&mut self.out_neighbors[v as usize], u);
                self.arc_count -= 2;
            }
            GraphKind::Directed => {
                remove_from(&mut self.in_neighbors[v as usize], u);
                self.arc_count -= 1;
            }
        }

        // The segment goes with its last arc.
        let last_arc = self.kind == GraphKind::Undirected || !self.has_arc(v, u);
        if last_arc && let Some(validator) = &mut self.validator {
            validator.segment_removed(Segment::new(u, v));
        }
        true
    }

    /// Removes a vertex and its links; every vertex above it takes the id one below its own, and
    /// every link follows its vertices (MODEL.md §2, "Removing a vertex"). `O(V·d + E)`: every id
    /// above it stored in the graph changes.
    pub(crate) fn remove_vertex(&mut self, vertex: u32) {
        self.check_vertex(vertex);

        // Its links first, as any removal of a link: the arc count and the validator's segments
        // follow. An undirected graph keeps no in-neighbor lists.
        for v in self.out_neighbors[vertex as usize].clone() {
            self.remove_arc(vertex, v);
        }
        if self.kind == GraphKind::Directed {
            for u in self.in_neighbors[vertex as usize].clone() {
                self.remove_arc(u, vertex);
            }
        }

        // Then the vertex itself: the vertices above it move down one place, and the neighbor
        // lists, which hold ids, lower those above it by one.
        let start = vertex as usize * self.dimension;
        self.coordinates.drain(start..start + self.dimension);
        self.out_neighbors.remove(vertex as usize);
        renumber(&mut self.out_neighbors, vertex);
        if self.kind == GraphKind::Directed {
            self.in_neighbors.remove(vertex as usize);
            renumber(&mut self.in_neighbors, vertex);
        }
        if let Some(validator) = &mut self.validator {
            validator.vertex_removed(vertex, &self.coordinates);
        }
    }

    /// A directed copy of this undirected graph, with the same vertex ids: each edge becomes its
    /// two arcs, one each way. It has the same positions and segments, so nothing is checked
    /// again; its validator learns them as they are, and it validates the copy's own changes
    /// when this graph validates.
    pub(crate) fn to_directed(&self) -> MutableGraph {
        debug_assert_eq!(
            self.kind,
            GraphKind::Undirected,
            "only an undirected graph has a directed copy"
        );
        let mut copy = self.copy_positions(GraphKind::Directed);
        // Each neighbor is at the head of one of the edge's arcs and at the tail of the other.
        copy.out_neighbors = self.out_neighbors.clone();
        copy.in_neighbors = self.out_neighbors.clone();
        copy.arc_count = self.arc_count;
        copy.learn_as_valid();
        copy
    }

    /// An undirected copy of this directed graph, with the same vertex ids: each segment becomes
    /// an edge, whether one arc lies on it or two, so the directions are lost. Each vertex lists
    /// its out-neighbors, then its in-neighbors with no arc back, so the undirected copy of a
    /// directed copy has the original lists. Nothing is checked again, as in
    /// [`to_directed`](MutableGraph::to_directed).
    pub(crate) fn to_undirected(&self) -> MutableGraph {
        debug_assert_eq!(
            self.kind,
            GraphKind::Directed,
            "only a directed graph has an undirected copy"
        );
        let mut copy = self.copy_positions(GraphKind::Undirected);
        copy.out_neighbors = (0..self.vertex_count())
            .map(|v| self.segment_neighbors(v))
            .collect();
        copy.arc_count = copy.out_neighbors.iter().map(Vec::len).sum();
        copy.learn_as_valid();
        copy
    }

    /// The other end of each segment at `vertex`, once each: its neighbors, or in a directed
    /// graph, its out-neighbors then the in-neighbors with no arc back.
    pub(crate) fn segment_neighbors(&self, vertex: u32) -> Vec<u32> {
        let outgoing = &self.out_neighbors[vertex as usize];
        if self.kind == GraphKind::Undirected {
            return outgoing.clone();
        }
        let listed: HashSet<u32> = outgoing.iter().copied().collect();
        let incoming = self.in_neighbors[vertex as usize]
            .iter()
            .filter(|u| !listed.contains(u));
        outgoing.iter().chain(incoming).copied().collect()
    }

    /// Tests only: makes every query compute with the big integer, the reference the `i128`
    /// path is compared with.
    #[cfg(test)]
    pub(crate) fn set_reference_mode(&mut self, reference: bool) {
        self.reference_mode = reference;
    }

    /// The arithmetic of the validation tests, products of two coordinate differences, with the
    /// bounding box extended by `extra`, a position not stored yet.
    fn validation_arithmetic(&self, extra: Option<&[i128]>) -> ArithmeticPath {
        arithmetic::choose_degree_two(arithmetic::bit_length(self.width(extra)), self.dimension)
    }

    /// The widest extent of the bounding box over the axes, extended by `extra`, a position not
    /// stored yet. Every coordinate difference is at most this wide.
    fn width(&self, extra: Option<&[i128]>) -> i128 {
        let mut largest = 0;
        for axis in 0..self.dimension {
            let (mut low, mut high) = (self.lowest[axis], self.highest[axis]);
            if let Some(extra) = extra {
                if self.vertex_count() == 0 {
                    (low, high) = (extra[axis], extra[axis]);
                } else {
                    (low, high) = (low.min(extra[axis]), high.max(extra[axis]));
                }
            }
            largest = largest.max(high - low);
        }
        largest
    }

    /// The coordinates of a new or moved vertex, scaled, or why they cannot be stored.
    fn scale<C: Coordinate>(
        &self,
        coordinates: impl IntoIterator<Item = C>,
        vertex: u32,
    ) -> Result<Vec<i128>, GraphError> {
        let numbers: Vec<_> = coordinates
            .into_iter()
            .map(|coordinate| coordinate.to_decimal_number())
            .collect();
        if numbers.len() != self.dimension {
            return Err(GraphError::WrongDimension {
                expected: self.dimension,
                found: numbers.len(),
            });
        }

        let mut position = Vec::with_capacity(self.dimension);
        for (index, number) in numbers.iter().enumerate() {
            let Some(number) = number else {
                return Err(GraphError::InvalidCoordinate { index });
            };
            match self.precision.scale(number) {
                Ok(scaled) => position.push(scaled),
                Err(ScaleError::TooManyDecimals) => {
                    return Err(GraphError::Violations(vec![Violation::PrecisionExceeded {
                        vertex,
                    }]));
                }
                Err(ScaleError::OverLimit) => {
                    return Err(GraphError::Violations(vec![
                        Violation::CoordinateOutOfRange { vertex },
                    ]));
                }
            }
        }
        Ok(position)
    }

    fn extend_box(&mut self, position: &[i128], first: bool) {
        for (axis, &x) in position.iter().enumerate() {
            if first {
                (self.lowest[axis], self.highest[axis]) = (x, x);
            } else {
                (self.lowest[axis], self.highest[axis]) =
                    (self.lowest[axis].min(x), self.highest[axis].max(x));
            }
        }
    }

    /// Where a vertex's coordinates are in the flat list.
    fn range(&self, vertex: u32) -> Range<usize> {
        let start = vertex as usize * self.dimension;
        start..start + self.dimension
    }

    /// A graph of the given kind with this graph's coordinates and bounding box, which validates
    /// when this graph does. It has no vertices until the caller gives it the neighbor lists.
    fn copy_positions(&self, kind: GraphKind) -> MutableGraph {
        MutableGraph {
            dimension: self.dimension,
            kind,
            precision: self.precision,
            coordinates: self.coordinates.clone(),
            out_neighbors: Vec::new(),
            in_neighbors: Vec::new(),
            arc_count: 0,
            validator: self
                .validator
                .as_ref()
                .map(|_| GraphValidator::new(self.dimension)),
            lowest: self.lowest.clone(),
            highest: self.highest.clone(),
            index: NeighborIndex::Linear,
            reference_mode: self.reference_mode,
        }
    }

    /// Tells this graph's validator, if it has one, the vertices and segments as they are,
    /// without checking them: a copy is exactly as valid as its source.
    fn learn_as_valid(&mut self) {
        let Some(mut validator) = self.validator.take() else {
            return;
        };
        for v in 0..self.vertex_count() {
            validator.vertex_added(v, self.position(v));
        }
        for u in 0..self.vertex_count() {
            for v in self.segment_neighbors(u).into_iter().filter(|&v| v > u) {
                validator.segment_added(Segment::new(u, v));
            }
        }
        self.validator = Some(validator);
    }
}

impl GraphView for MutableGraph {
    fn dimension(&self) -> usize {
        self.dimension
    }

    fn kind(&self) -> GraphKind {
        self.kind
    }

    fn precision(&self) -> Precision {
        self.precision
    }

    fn vertex_count(&self) -> u32 {
        self.out_neighbors.len() as u32
    }

    fn arc_count(&self) -> usize {
        self.arc_count
    }

    fn position(&self, vertex: u32) -> &[i128] {
        &self.coordinates[self.range(vertex)]
    }

    fn query_arithmetic(&self) -> ArithmeticPath {
        let bits = arithmetic::bit_length(self.width(None));
        arithmetic::choose(bits, self.dimension, self.reference_mode)
    }

    fn neighbor_index(&self) -> &NeighborIndex {
        &self.index
    }

    fn vertices_by_out_degree(&self) -> Cow<'_, [u32]> {
        let vertices: Vec<u32> = (0..self.vertex_count()).collect();
        Cow::Owned(self.sort_by_out_degree(&vertices))
    }

    fn kept_components(&self) -> Option<&ComponentTable> {
        None
    }

    fn out_neighbors(&self, vertex: u32) -> &[u32] {
        &self.out_neighbors[vertex as usize]
    }

    fn in_neighbors(&self, vertex: u32) -> &[u32] {
        match self.kind {
            GraphKind::Undirected => &self.out_neighbors[vertex as usize],
            GraphKind::Directed => &self.in_neighbors[vertex as usize],
        }
    }
}

/// Removes `value` from `list`, moving the last entry into its place. `false` if it was not
/// there.
/// Lowers by one every id above `removed` in `lists`.
fn renumber(lists: &mut [Vec<u32>], removed: u32) {
    for list in lists {
        for v in list.iter_mut().filter(|v| **v > removed) {
            *v -= 1;
        }
    }
}

fn remove_from(list: &mut Vec<u32>, value: u32) -> bool {
    let Some(index) = list.iter().position(|&x| x == value) else {
        return false;
    };
    list.swap_remove(index);
    true
}
