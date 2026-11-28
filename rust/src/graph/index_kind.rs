//! How a frozen copy finds its steepest steps (C#'s `NeighborIndexKind`).

/// How a frozen copy finds its steepest steps: [`to_frozen_with`](crate::GeometricGraph::to_frozen_with)
/// takes one. The results are the same either way.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Hash)]
pub enum NeighborIndexKind {
    /// Each step is computed when a query needs it, with the index chosen by dimension: the
    /// circular order in 2D, the cone k-d tree from 3D, the linear scan in 1D (MODEL.md §7).
    #[default]
    Automatic,
    /// Every step of every vertex toward every beacon is computed when the copy is built, with the
    /// index `Automatic` would use, and kept: `4·V²` bytes, for as long as the copy lives (4 MB at
    /// 1,000 vertices, 400 MB at 10,000). Each step is then a lookup. It pays when one copy answers
    /// many queries that share steps, such as several kernel queries; a single query is cheaper on
    /// the `Automatic` copy, which computes only the steps it needs.
    Precomputed,
}
