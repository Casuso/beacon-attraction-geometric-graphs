//! The links of a graph and where they lie (docs/CSHARP-API.md, "Identity"): an edge, an arc,
//! and their segment.

use std::fmt;

/// Where a link lies: the closed straight segment between two vertices (MODEL.md §2, M1). A
/// segment has no direction, so it keeps the smaller id first: `Segment::new(2, 1)` is
/// `Segment::new(1, 2)`. Violations and dead points name segments.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub struct Segment {
    u: u32,
    v: u32,
}

impl Segment {
    /// The segment between `a` and `b`, in either order.
    pub fn new(a: u32, b: u32) -> Segment {
        Segment {
            u: a.min(b),
            v: a.max(b),
        }
    }

    /// The smaller endpoint.
    pub fn u(&self) -> u32 {
        self.u
    }

    /// The larger endpoint.
    pub fn v(&self) -> u32 {
        self.v
    }
}

/// `(1, 2)`.
impl fmt::Display for Segment {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(formatter, "({}, {})", self.u, self.v)
    }
}

/// An edge of an undirected graph, which keeps the smaller id first: `Edge::new(2, 1)` is
/// `Edge::new(1, 2)`, the same edge.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub struct Edge {
    u: u32,
    v: u32,
}

impl Edge {
    /// The edge between `a` and `b`, in either order.
    pub fn new(a: u32, b: u32) -> Edge {
        Edge {
            u: a.min(b),
            v: a.max(b),
        }
    }

    /// The smaller endpoint.
    pub fn u(&self) -> u32 {
        self.u
    }

    /// The larger endpoint.
    pub fn v(&self) -> u32 {
        self.v
    }

    /// Where the edge lies.
    pub fn segment(&self) -> Segment {
        Segment::new(self.u, self.v)
    }
}

/// An arc of a directed graph, from `u` to `v`, never reordered: `Arc::new(1, 2)` and
/// `Arc::new(2, 1)` are two arcs, on one segment. (Its name is the model's, which
/// `std::sync::Arc` shares.)
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub struct Arc {
    u: u32,
    v: u32,
}

impl Arc {
    /// The arc from `u` to `v`.
    pub fn new(u: u32, v: u32) -> Arc {
        Arc { u, v }
    }

    /// The tail: where the arc starts.
    pub fn u(&self) -> u32 {
        self.u
    }

    /// The head: where the arc leads.
    pub fn v(&self) -> u32 {
        self.v
    }

    /// Where the arc lies, which the opposite arc shares.
    pub fn segment(&self) -> Segment {
        Segment::new(self.u, self.v)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn segments_and_edges_keep_the_smaller_id_first() {
        assert_eq!(Segment::new(2, 1), Segment::new(1, 2));
        assert_eq!((Segment::new(2, 1).u(), Segment::new(2, 1).v()), (1, 2));
        assert_eq!(Edge::new(4, 3), Edge::new(3, 4));
        assert_eq!(Edge::new(4, 3).segment(), Segment::new(3, 4));
        assert_eq!(Segment::new(4, 3).to_string(), "(3, 4)");
    }

    #[test]
    fn arcs_keep_their_direction() {
        assert_ne!(Arc::new(1, 2), Arc::new(2, 1));
        assert_eq!(Arc::new(2, 1).u(), 2);
        assert_eq!(Arc::new(2, 1).segment(), Arc::new(1, 2).segment());
    }
}
