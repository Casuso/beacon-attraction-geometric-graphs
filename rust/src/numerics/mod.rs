//! Numbers (MODEL.md §5, §8): the exact predicates every decision is made with, the integer
//! types they compute in, and the conversions between the caller's numbers and the scaled
//! integers a graph stores.

// The graphs and queries that use these arrive in the next phases.
#![allow(dead_code)]

pub(crate) mod arithmetic;
pub(crate) mod coordinate;
pub(crate) mod dead_point;
pub(crate) mod decimal;
pub(crate) mod integer;
pub(crate) mod precision;
pub(crate) mod predicates;
pub(crate) mod rational;
pub(crate) mod vector_math;
