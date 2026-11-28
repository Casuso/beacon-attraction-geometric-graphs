//! The shared properties (`conformance/PROPERTIES.md`) through the public API, on proptest's
//! random graphs. The properties of internals, such as each index against the linear scan, are
//! unit tests in their modules. `PROPTEST_CASES=1000 cargo test` runs ten times the default.

mod validation;
