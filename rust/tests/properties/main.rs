//! The shared properties (`conformance/PROPERTIES.md`) through the public API, on proptest's
//! random graphs. The properties of internals, such as each index against the linear scan, are
//! unit tests in their modules. `PROPTEST_CASES=1000 cargo test` runs about four times the
//! default.

// The test support the unit tests use too: each test program uses part of it.
#[allow(dead_code)]
#[path = "../../src/testing/answers.rs"]
mod answers;
#[allow(dead_code)]
#[path = "../../src/testing/recipes.rs"]
mod recipes;

mod attraction;
mod covers;
mod kernels;
mod precomputed;
mod validation;
