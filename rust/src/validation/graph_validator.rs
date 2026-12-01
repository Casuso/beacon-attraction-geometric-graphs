//! The geometric checks of a graph (MODEL.md §2, M2 and "Validation"): coincident positions and
//! vertices inside segments, every decision an exact integer test.

use std::collections::HashMap;

use num_bigint::BigInt;

use super::position_lattice::PositionLattice;
use crate::graph::errors::Violation;
use crate::graph::links::Segment;
use crate::numerics::arithmetic::ArithmeticPath;
use crate::numerics::integer::Integer;
use crate::numerics::vector_math::{direction, dot};

/// The checks of one graph, against its current state. One per mutable graph that validates.
///
/// It keeps structures of its own over the positions and the segments, so the graph tells it
/// when a vertex is added or moves, and when a segment is added or removed. A segment is where
/// an edge lies, or one arc or two opposite arcs: the graph adds it with its first link and
/// removes it with its last. The graph passes its coordinates to each check: one flat list,
/// `dimension` values per vertex.
///
/// A hash table of the vertices by position finds a coincident vertex in expected `O(1)`, and
/// with the lattice of the positions, the few vertices that can lie inside a segment: those at
/// its lattice points. A vertex is checked against every segment, kept in a list of their own
/// so that the scan visits only the segments; a bounding-box test (comparisons only) rejects
/// most of them before the exact collinearity test.
#[derive(Clone, Debug)]
pub(crate) struct GraphValidator {
    dimension: usize,
    /// Each vertex by its position. The keys copy the positions, which C# avoids with a custom
    /// comparer; Rust's standard hash map has no such lookup, and the copy keeps it simple.
    vertex_at: HashMap<Box<[i128]>, u32>,
    lattice: PositionLattice,
    /// Every segment, in no particular order, and the place of each one in that list, so that a
    /// segment is removed in `O(1)`: the last segment takes its place.
    segments: Vec<Segment>,
    segment_places: HashMap<Segment, usize>,
}

impl GraphValidator {
    pub(crate) fn new(dimension: usize) -> GraphValidator {
        GraphValidator {
            dimension,
            vertex_at: HashMap::new(),
            lattice: PositionLattice::new(dimension),
            segments: Vec::new(),
            segment_places: HashMap::new(),
        }
    }

    /// The graph has stored a new vertex, at `position`.
    pub(crate) fn vertex_added(&mut self, vertex: u32, position: &[i128]) {
        self.vertex_at.insert(position.into(), vertex);
        self.lattice.extend(position);
    }

    /// A vertex is about to move away from `old_position`.
    pub(crate) fn vertex_moving(&mut self, old_position: &[i128]) {
        self.vertex_at.remove(old_position);
    }

    /// A vertex has moved to `position`.
    pub(crate) fn vertex_moved(&mut self, vertex: u32, position: &[i128]) {
        self.vertex_added(vertex, position);
    }

    /// The graph has removed `vertex`, whose segments were removed before, and the vertices above
    /// it have the id one below their own; `coordinates` are the graph's, vertex after vertex. The
    /// positions and the segments are kept by id, so both are built again. The lattice stays: it
    /// still holds every vertex.
    pub(crate) fn vertex_removed(&mut self, vertex: u32, coordinates: &[i128]) {
        self.vertex_at.clear();
        for (v, position) in (0..).zip(coordinates.chunks(self.dimension)) {
            self.vertex_at.insert(position.into(), v);
        }
        let shift = |v: u32| if v > vertex { v - 1 } else { v };
        self.segment_places.clear();
        for (place, segment) in self.segments.iter_mut().enumerate() {
            *segment = Segment::new(shift(segment.u()), shift(segment.v()));
            self.segment_places.insert(*segment, place);
        }
    }

    /// The graph has stored the first link on a new segment.
    pub(crate) fn segment_added(&mut self, segment: Segment) {
        self.segment_places.insert(segment, self.segments.len());
        self.segments.push(segment);
    }

    /// The graph has removed the last link on a segment.
    pub(crate) fn segment_removed(&mut self, segment: Segment) {
        let place = self
            .segment_places
            .remove(&segment)
            .expect("the validator knows every segment");
        self.segments.swap_remove(place);
        if let Some(&moved) = self.segments.get(place) {
            self.segment_places.insert(moved, place);
        }
    }

    /// The violations of adding a vertex at `position`, with id `new_vertex`.
    pub(crate) fn check_add_vertex(
        &self,
        coordinates: &[i128],
        position: &[i128],
        new_vertex: u32,
        path: ArithmeticPath,
    ) -> Vec<Violation> {
        let mut violations = Vec::new();
        if let Some(&other) = self.vertex_at.get(position) {
            violations.push(Violation::CoincidentVertices {
                first: other,
                second: new_vertex,
            });
        }
        for &segment in &self.segments {
            let (pu, pv) = (
                self.position(coordinates, segment.u()),
                self.position(coordinates, segment.v()),
            );
            if inside(position, pu, pv, path) {
                violations.push(Violation::VertexInsideSegment {
                    vertex: new_vertex,
                    segment,
                });
            }
        }
        violations
    }

    /// The violations of adding the segment `u–v`: every vertex inside it. Self-loops and
    /// existing links are the graph's to handle.
    pub(crate) fn check_add_segment(
        &self,
        coordinates: &[i128],
        u: u32,
        v: u32,
        path: ArithmeticPath,
    ) -> Vec<Violation> {
        let (pu, pv) = (self.position(coordinates, u), self.position(coordinates, v));
        let segment = Segment::new(u, v);
        self.candidates(coordinates, pu, pv)
            .into_iter()
            .filter(|&w| w != u && w != v && inside(self.position(coordinates, w), pu, pv, path))
            .map(|w| Violation::VertexInsideSegment { vertex: w, segment })
            .collect()
    }

    /// The violations of moving `vertex` to `position`; `segment_neighbors` are the other ends
    /// of its segments.
    pub(crate) fn check_move_vertex(
        &self,
        coordinates: &[i128],
        vertex: u32,
        position: &[i128],
        segment_neighbors: &[u32],
        path: ArithmeticPath,
    ) -> Vec<Violation> {
        let mut violations = Vec::new();
        if let Some(&other) = self.vertex_at.get(position)
            && other != vertex
        {
            violations.push(Violation::CoincidentVertices {
                first: other.min(vertex),
                second: other.max(vertex),
            });
        }

        // The moved vertex against the segments it is not an endpoint of.
        for &segment in &self.segments {
            if segment.u() == vertex || segment.v() == vertex {
                continue;
            }
            let (pu, pv) = (
                self.position(coordinates, segment.u()),
                self.position(coordinates, segment.v()),
            );
            if inside(position, pu, pv, path) {
                violations.push(Violation::VertexInsideSegment { vertex, segment });
            }
        }

        // Its own segments, in their new place, against the other vertices. The candidates may
        // include the vertex itself, still at its old position.
        for &u in segment_neighbors {
            let pu = self.position(coordinates, u);
            let segment = Segment::new(vertex, u);
            for w in self.candidates(coordinates, position, pu) {
                if w != vertex
                    && w != u
                    && inside(self.position(coordinates, w), position, pu, path)
                {
                    violations.push(Violation::VertexInsideSegment { vertex: w, segment });
                }
            }
        }
        violations
    }

    /// The vertices that can lie strictly inside the segment from `p` to the vertex position
    /// `q`, ascending: those at the segment's lattice points, or every vertex when the segment
    /// has at least as many lattice points as the graph has vertices (MODEL.md §2).
    fn candidates(&self, coordinates: &[i128], p: &[i128], q: &[i128]) -> Vec<u32> {
        let vertex_count = coordinates.len() / self.dimension;
        let (points, step) = self.lattice.points_inside(p, q);
        if points >= vertex_count as i128 {
            return (0..vertex_count as u32).collect();
        }

        let mut candidates = Vec::new();
        let mut point = p.to_vec();
        for _ in 0..points {
            for (x, s) in point.iter_mut().zip(&step) {
                *x += s;
            }
            if let Some(&w) = self.vertex_at.get(point.as_slice()) {
                candidates.push(w);
            }
        }
        candidates.sort_unstable();
        candidates
    }

    fn position<'a>(&self, coordinates: &'a [i128], vertex: u32) -> &'a [i128] {
        let start = vertex as usize * self.dimension;
        &coordinates[start..start + self.dimension]
    }
}

/// Whether `w` lies strictly inside the segment from `u` to `v` (MODEL.md §2, M2): collinear
/// (every 2×2 minor of `uv` and `uw` is zero) and `0 < uw·uv < uv·uv`, computed in `path`.
pub(crate) fn inside(w: &[i128], u: &[i128], v: &[i128], path: ArithmeticPath) -> bool {
    // The bounding box: comparisons only.
    let outside_box = w
        .iter()
        .zip(u)
        .zip(v)
        .any(|((&x, &a), &b)| x < a.min(b) || x > a.max(b));
    if outside_box {
        return false;
    }
    match path {
        ArithmeticPath::I128 => strictly_between::<i128>(u, v, w),
        ArithmeticPath::BigInt => strictly_between::<BigInt>(u, v, w),
    }
}

/// Whether `w` is collinear with `u` and `v`, and strictly between them.
fn strictly_between<T: Integer>(u: &[i128], v: &[i128], w: &[i128]) -> bool {
    let mut uv = vec![T::zero(); u.len()];
    let mut uw = vec![T::zero(); u.len()];
    direction(u, v, &mut uv);
    direction(u, w, &mut uw);

    for i in 0..uv.len() {
        for j in i + 1..uv.len() {
            if uv[i].mul(&uw[j]) != uv[j].mul(&uw[i]) {
                return false;
            }
        }
    }
    let product = dot(&uw, &uv);
    product.is_positive() && product < dot(&uv, &uv)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_vertex_strictly_between_the_endpoints_is_inside() {
        for path in [ArithmeticPath::I128, ArithmeticPath::BigInt] {
            assert!(inside(&[2, 2], &[0, 0], &[4, 4], path));
            assert!(!inside(&[4, 4], &[0, 0], &[4, 4], path)); // an endpoint
            assert!(!inside(&[6, 6], &[0, 0], &[4, 4], path)); // collinear, beyond
            assert!(!inside(&[2, 3], &[0, 0], &[4, 4], path)); // in the box, not collinear
            assert!(inside(&[1, 2, 3], &[0, 0, 0], &[2, 4, 6], path));
        }
    }

    #[test]
    fn a_removed_segment_takes_the_last_place() {
        let mut validator = GraphValidator::new(2);
        let (a, b, c) = (Segment::new(0, 1), Segment::new(1, 2), Segment::new(2, 3));
        for segment in [a, b, c] {
            validator.segment_added(segment);
        }
        validator.segment_removed(a);
        assert_eq!(validator.segments, [c, b]);
        assert_eq!(validator.segment_places[&c], 0);
        validator.segment_removed(b);
        validator.segment_removed(c);
        assert!(validator.segments.is_empty() && validator.segment_places.is_empty());
    }
}
