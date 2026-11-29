//! Support for the crate's own tests: the conformance suite's files and values, and the random
//! graphs of the property tests. Both are shared with the tests in `tests/`.

// Shared with the tests in `tests/`: each test program uses part of it.
#![allow(dead_code)]

pub(crate) mod answers;
pub(crate) mod cases;
pub(crate) mod conformance;
pub(crate) mod recipes;
