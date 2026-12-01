//! The sets in which a graph search marks the vertices it finds (C#'s `IVertexSet`).

use std::collections::HashSet;

/// Where a graph search marks the vertices it has found, of one of two kinds:
/// [`VertexFlags`], one flag per vertex, for a search that may cover the whole graph, or for the
/// searches of every component, which share no vertex and so share the flags; and a `HashSet` for
/// one component of a mutable graph, which may be much smaller than the graph.
///
/// The searches are generic over it, so each is compiled for its kind, with no dynamic call per
/// vertex. A flag is one indexed read; std's `HashSet` hashes every vertex with SipHash.
pub(crate) trait VertexSet {
    /// Adds `vertex`; returns whether it was not in the set yet.
    fn insert(&mut self, vertex: u32) -> bool;

    /// Whether `vertex` is in the set.
    fn contains(&self, vertex: u32) -> bool;
}

/// One flag per vertex of the graph: a set as large as the graph, read and written by index.
pub(crate) struct VertexFlags(Vec<bool>);

impl VertexFlags {
    /// The empty set, for a graph of `vertex_count` vertices.
    pub(crate) fn new(vertex_count: u32) -> VertexFlags {
        VertexFlags(vec![false; vertex_count as usize])
    }
}

impl VertexSet for VertexFlags {
    fn insert(&mut self, vertex: u32) -> bool {
        let flag = &mut self.0[vertex as usize];
        if *flag {
            return false;
        }
        *flag = true;
        true
    }

    fn contains(&self, vertex: u32) -> bool {
        self.0[vertex as usize]
    }
}

impl VertexSet for HashSet<u32> {
    fn insert(&mut self, vertex: u32) -> bool {
        HashSet::insert(self, vertex)
    }

    fn contains(&self, vertex: u32) -> bool {
        HashSet::contains(self, &vertex)
    }
}
