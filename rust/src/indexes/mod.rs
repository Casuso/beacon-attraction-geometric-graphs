//! The neighbor indexes (MODEL.md §7): how a step finds the steepest neighbor. Every index gives
//! the same step; they differ in how many neighbors a step looks at.

pub(crate) mod circular;
pub(crate) mod geometric_search;
pub(crate) mod kd_tree;
pub(crate) mod linear_search;
pub(crate) mod neighbor_index;
pub(crate) mod precomputed;
pub(crate) mod step;

#[cfg(test)]
mod tests;
