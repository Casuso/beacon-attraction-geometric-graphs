//! The results of the attraction queries (MODEL.md §6; docs/RUST-API.md, "Attraction"): ends,
//! paths, trees and forests. They are computed eagerly and never consult the graph again.
//!
//! Results are read bottom-up, the way they are computed: each vertex has a next vertex, the one
//! its steepest step moves to, and every path ends at an end. There are no node objects: a
//! forest costs two integers per vertex.

use std::fmt;
use std::hash::{Hash, Hasher};

use crate::graph::links::Segment;
use crate::numerics::rational::Rational;

/// Inside a tree or a forest, where a vertex's path ends: it has no next vertex.
const NO_NEXT: u32 = u32::MAX;

fn next(stored: u32) -> Option<u32> {
    if stored == NO_NEXT {
        return None;
    }
    Some(stored)
}

/// Why an object stops at a vertex (MODEL.md §4).
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum StuckReason {
    /// Two or more directions are equally steepest (R2).
    Tie,
    /// No direction decreases the distance to the beacon (R3).
    NoDescent,
}

/// Where an object stops (MODEL.md §6). Two vertices are in the same tree exactly when their
/// ends are equal.
#[derive(Clone, Debug)]
pub enum AttractionEnd {
    /// The object reaches the beacon: its vertex is attracted.
    Beacon {
        /// The beacon.
        vertex: u32,
    },
    /// The object stops at a vertex, the dead vertex.
    DeadVertex {
        /// Where it stops.
        vertex: u32,
        /// Why.
        reason: StuckReason,
    },
    /// The object stops inside a segment, at the foot of the perpendicular from the beacon.
    ///
    /// A dead point is identified by its segment (MODEL.md §6), so it compares and hashes by the
    /// segment alone; in a directed graph, the two arcs of a segment share its dead point.
    DeadPoint {
        /// The segment, smaller id first.
        segment: Segment,
        /// The point, exact, in original units.
        point: Vec<Rational>,
    },
}

impl PartialEq for AttractionEnd {
    fn eq(&self, other: &AttractionEnd) -> bool {
        match (self, other) {
            (AttractionEnd::Beacon { vertex: a }, AttractionEnd::Beacon { vertex: b }) => a == b,
            (
                AttractionEnd::DeadVertex {
                    vertex: a,
                    reason: r,
                },
                AttractionEnd::DeadVertex {
                    vertex: b,
                    reason: s,
                },
            ) => a == b && r == s,
            (
                AttractionEnd::DeadPoint { segment: a, .. },
                AttractionEnd::DeadPoint { segment: b, .. },
            ) => a == b,
            _ => false,
        }
    }
}

impl Eq for AttractionEnd {}

impl Hash for AttractionEnd {
    fn hash<H: Hasher>(&self, state: &mut H) {
        std::mem::discriminant(self).hash(state);
        match self {
            AttractionEnd::Beacon { vertex } => vertex.hash(state),
            AttractionEnd::DeadVertex { vertex, reason } => (vertex, reason).hash(state),
            AttractionEnd::DeadPoint { segment, .. } => segment.hash(state),
        }
    }
}

/// `beacon 0`, `dead vertex 6 (no descent)`, `dead point (0, 4) on segment (3, 4)`.
impl fmt::Display for AttractionEnd {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            AttractionEnd::Beacon { vertex } => write!(formatter, "beacon {vertex}"),
            AttractionEnd::DeadVertex {
                vertex,
                reason: StuckReason::Tie,
            } => {
                write!(formatter, "dead vertex {vertex} (tie)")
            }
            AttractionEnd::DeadVertex {
                vertex,
                reason: StuckReason::NoDescent,
            } => {
                write!(formatter, "dead vertex {vertex} (no descent)")
            }
            AttractionEnd::DeadPoint { segment, point } => {
                let coordinates: Vec<String> = point.iter().map(ToString::to_string).collect();
                write!(
                    formatter,
                    "dead point ({}) on segment {segment}",
                    coordinates.join(", ")
                )
            }
        }
    }
}

/// The path of one vertex: the vertices an object starting there visits, in travel order, then
/// its end.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct AttractionPath {
    beacon: u32,
    vertices: Vec<u32>,
    end: AttractionEnd,
}

impl AttractionPath {
    pub(crate) fn new(beacon: u32, vertices: Vec<u32>, end: AttractionEnd) -> AttractionPath {
        AttractionPath {
            beacon,
            vertices,
            end,
        }
    }

    /// The beacon the object moves toward.
    pub fn beacon(&self) -> u32 {
        self.beacon
    }

    /// The vertices visited, in travel order: the start first, the last vertex reached last. A
    /// beacon or dead vertex end is at that last vertex; a dead point comes after it, on a
    /// segment of it.
    pub fn vertices(&self) -> &[u32] {
        &self.vertices
    }

    /// Where the object stops.
    pub fn end(&self) -> &AttractionEnd {
        &self.end
    }

    /// The number of vertices visited, at least 1: the start.
    pub fn len(&self) -> usize {
        self.vertices.len()
    }

    /// Never: a path visits at least its start. (Rust expects it beside `len`.)
    pub fn is_empty(&self) -> bool {
        self.vertices.is_empty()
    }

    /// The vertices visited, in travel order.
    pub fn iter(&self) -> impl Iterator<Item = u32> + '_ {
        self.vertices.iter().copied()
    }
}

/// The vertices with the same end, each with its next vertex: the tree is read from any vertex
/// up to its end. To walk it top-down, group the vertices by their next vertex: the vertices
/// directly under the end are the group `None`.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct AttractionTree {
    beacon: u32,
    end: AttractionEnd,
    /// Ascending.
    vertices: Vec<u32>,
    /// By position: where `vertices[i]` moves, or `NO_NEXT` where its path ends.
    nexts: Vec<u32>,
}

impl AttractionTree {
    /// A tree from its vertices, ascending, and their next vertices by position (`None` where a
    /// path ends).
    pub(crate) fn new(
        beacon: u32,
        end: AttractionEnd,
        vertices: Vec<u32>,
        nexts: Vec<Option<u32>>,
    ) -> AttractionTree {
        debug_assert!(vertices.is_sorted(), "a tree's vertices are ascending");
        let nexts = nexts
            .into_iter()
            .map(|next| next.unwrap_or(NO_NEXT))
            .collect();
        AttractionTree {
            beacon,
            end,
            vertices,
            nexts,
        }
    }

    /// The beacon the objects move toward.
    pub fn beacon(&self) -> u32 {
        self.beacon
    }

    /// Where every path of the tree ends.
    pub fn end(&self) -> &AttractionEnd {
        &self.end
    }

    /// The tree's vertices, ascending.
    pub fn vertices(&self) -> &[u32] {
        &self.vertices
    }

    /// Where `vertex` moves: `None` where its path ends, at the end's vertex or into the dead
    /// point. A binary search, `O(log n)`.
    ///
    /// # Panics
    ///
    /// If `vertex` is not in the tree; [`contains`](AttractionTree::contains) checks first.
    pub fn next_of(&self, vertex: u32) -> Option<u32> {
        let Ok(position) = self.vertices.binary_search(&vertex) else {
            panic!("vertex {vertex} is not in the tree");
        };
        next(self.nexts[position])
    }

    /// Whether `vertex` is in the tree. A binary search, `O(log n)`.
    pub fn contains(&self, vertex: u32) -> bool {
        self.vertices.binary_search(&vertex).is_ok()
    }

    /// The number of vertices in the tree, at least 1.
    pub fn len(&self) -> usize {
        self.vertices.len()
    }

    /// Never: a tree holds at least one vertex. (Rust expects it beside `len`.)
    pub fn is_empty(&self) -> bool {
        self.vertices.is_empty()
    }

    /// Each vertex, ascending, with its next vertex.
    pub fn iter(&self) -> impl Iterator<Item = (u32, Option<u32>)> + '_ {
        self.vertices
            .iter()
            .zip(&self.nexts)
            .map(|(&vertex, &stored)| (vertex, next(stored)))
    }
}

/// Every vertex's next vertex and end: the attraction trees of one beacon, which cover every
/// vertex once. It stores no trees; [`build_tree`](AttractionForest::build_tree) builds one.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct AttractionForest {
    beacon: u32,
    /// One per tree: the beacon's first, then the others in the order of their tree's smallest
    /// vertex.
    ends: Vec<AttractionEnd>,
    /// By vertex id: where each vertex moves, or `NO_NEXT` where its path ends.
    nexts: Vec<u32>,
    /// By vertex id: the place of the vertex's end in `ends`.
    end_index: Vec<u32>,
}

impl AttractionForest {
    pub(crate) fn new(
        beacon: u32,
        ends: Vec<AttractionEnd>,
        nexts: Vec<Option<u32>>,
        end_index: Vec<u32>,
    ) -> AttractionForest {
        let nexts = nexts
            .into_iter()
            .map(|next| next.unwrap_or(NO_NEXT))
            .collect();
        AttractionForest {
            beacon,
            ends,
            nexts,
            end_index,
        }
    }

    /// The beacon the objects move toward.
    pub fn beacon(&self) -> u32 {
        self.beacon
    }

    /// One end per tree: the beacon's first, then the others in the order of their tree's
    /// smallest vertex.
    pub fn ends(&self) -> &[AttractionEnd] {
        &self.ends
    }

    /// Where `vertex` moves: `None` where its path ends. `O(1)`.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    pub fn next_of(&self, vertex: u32) -> Option<u32> {
        self.check(vertex);
        next(self.nexts[vertex as usize])
    }

    /// Where the path of `vertex` ends. `O(1)`.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    pub fn end_of(&self, vertex: u32) -> &AttractionEnd {
        self.check(vertex);
        &self.ends[self.end_index[vertex as usize] as usize]
    }

    /// The tree that contains `vertex`, built from the forest: a new tree on each call, `O(V)`.
    /// Keep it if you need it again.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    pub fn build_tree(&self, vertex: u32) -> AttractionTree {
        self.check(vertex);
        let end = self.end_index[vertex as usize];
        let vertices: Vec<u32> = (0..self.nexts.len() as u32)
            .filter(|&v| self.end_index[v as usize] == end)
            .collect();
        let nexts = vertices
            .iter()
            .map(|&v| next(self.nexts[v as usize]))
            .collect();
        AttractionTree::new(
            self.beacon,
            self.ends[end as usize].clone(),
            vertices,
            nexts,
        )
    }

    fn check(&self, vertex: u32) {
        let count = self.nexts.len();
        assert!(
            (vertex as usize) < count,
            "vertex {vertex} does not exist (the forest has {count})"
        );
    }
}
