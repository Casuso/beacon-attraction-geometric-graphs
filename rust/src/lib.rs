//! Beacon attraction in geometric graphs: attracted sets, kernels and covers, with exact integer
//! predicates (`docs/MODEL.md`; the Rust API is in `docs/RUST-API.md`).
//!
//! Every decision is made on integers, exactly: coordinates come in as integers, decimal text,
//! floats or [`Decimal`]s, are stored scaled to the graph's fixed number of decimals, and come
//! back as exact [`Decimal`]s; dead points come back as exact [`Rational`]s.

mod attraction;
mod cover;
mod graph;
mod indexes;
mod kernel;
mod numerics;
mod parallelism;
mod validation;

#[cfg(test)]
mod testing;

// Internals for the crate's own tuning benchmarks, with the `bench-internals` feature only.
#[cfg(feature = "bench-internals")]
#[doc(hidden)]
pub mod bench_internals;

// The README's examples, which crates.io shows, run as doc tests.
#[cfg(doctest)]
#[doc = include_str!("../README.md")]
struct ReadmeDoctests;

// The test support shared with `tests/` names the crate as other crates do.
#[cfg(test)]
extern crate self as beacon_attraction;

pub use attraction::results::{
    AttractionEnd, AttractionForest, AttractionPath, AttractionTree, StuckReason,
};
pub use cover::results::Cover;
pub use graph::attraction_graph::AttractionGraph;
pub use graph::directed_geometric_graph::DirectedGeometricGraph;
pub use graph::directed_graph::{Arcs, DirectedGraph};
pub use graph::engines::component_table::ComponentTable;
pub use graph::errors::{GraphError, Violation};
pub use graph::frozen_directed_geometric_graph::FrozenDirectedGeometricGraph;
pub use graph::frozen_geometric_graph::FrozenGeometricGraph;
pub use graph::geometric_graph::GeometricGraph;
pub use graph::index_kind::NeighborIndexKind;
pub use graph::links::{Arc, Edge, Segment};
pub use graph::undirected_graph::{Edges, UndirectedGraph};
pub use num_bigint::BigInt;
pub use numerics::coordinate::Coordinate;
pub use numerics::decimal::{Decimal, ParseDecimalError};
pub use numerics::rational::{ParseRationalError, Rational};
pub use parallelism::parallel_options::{CancellationToken, Cancelled, ParallelOptions};
