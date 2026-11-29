//! The graphs (MODEL.md §2; docs/RUST-API.md, "Graph lifecycle"): four structs, undirected or
//! directed, mutable or frozen, the three traits they share, their links, and why an operation
//! on them is rejected.

pub(crate) mod attraction_graph;
pub(crate) mod directed_geometric_graph;
pub(crate) mod directed_graph;
pub(crate) mod engines;
pub(crate) mod errors;
pub(crate) mod frozen_directed_geometric_graph;
pub(crate) mod frozen_geometric_graph;
pub(crate) mod geometric_graph;
pub(crate) mod index_kind;
pub(crate) mod links;
pub(crate) mod undirected_graph;

#[cfg(test)]
mod tests;
