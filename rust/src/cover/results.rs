//! The result of the cover queries (MODEL.md §6, "Cover"; C#'s `Cover`).

/// A set of beacons that together attract every vertex of the graph (MODEL.md §6, "Cover"), with
/// a proven lower bound on the size of a minimum cover. Both
/// [`minimum_cover`](crate::AttractionGraph::minimum_cover) and
/// [`greedy_cover`](crate::AttractionGraph::greedy_cover) return one; the method's name says how
/// it was found.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Cover {
    /// Ascending.
    beacons: Vec<u32>,
    lower_bound: usize,
}

impl Cover {
    /// The cover of these beacons, in any order, of which no cover has fewer than `lower_bound`.
    pub(crate) fn new(mut beacons: Vec<u32>, lower_bound: usize) -> Cover {
        beacons.sort_unstable();
        Cover {
            beacons,
            lower_bound,
        }
    }

    /// The beacons, ascending. Every vertex is attracted by at least one of them.
    pub fn beacons(&self) -> &[u32] {
        &self.beacons
    }

    /// No cover has fewer beacons than this: the number of beacons, when the cover is proven
    /// minimum.
    pub fn lower_bound(&self) -> usize {
        self.lower_bound
    }

    /// Whether the cover is proven minimum: it has [`lower_bound`](Cover::lower_bound) beacons.
    /// Always so for `minimum_cover` without a time limit; for a greedy cover, when its large
    /// components have one or two beacons each.
    pub fn is_optimal(&self) -> bool {
        self.beacons.len() == self.lower_bound
    }

    /// The number of beacons.
    pub fn len(&self) -> usize {
        self.beacons.len()
    }

    /// Whether the cover has no beacons: only for the empty graph.
    pub fn is_empty(&self) -> bool {
        self.beacons.is_empty()
    }

    /// Whether `beacon` is one of the cover's beacons. A binary search.
    pub fn contains(&self, beacon: u32) -> bool {
        self.beacons.binary_search(&beacon).is_ok()
    }
}
