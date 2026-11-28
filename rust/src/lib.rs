//! Beacon attraction in geometric graphs: attracted sets, kernels and covers, with exact integer
//! predicates (`docs/MODEL.md`; the Rust API is in `docs/RUST-API.md`).
//!
//! Every decision is made on integers, exactly: coordinates come in as integers, decimal text,
//! floats or [`Decimal`]s, are stored scaled to the graph's fixed number of decimals, and come
//! back as exact [`Decimal`]s; dead points come back as exact [`Rational`]s.

mod numerics;

#[cfg(test)]
mod testing;

pub use num_bigint::BigInt;
pub use numerics::coordinate::Coordinate;
pub use numerics::decimal::{Decimal, ParseDecimalError};
pub use numerics::rational::{ParseRationalError, Rational};
