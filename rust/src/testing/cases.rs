//! The properties on large graphs, run a fixed number of cases, as C#'s and Python's, even in the
//! thorough run. The `proptest!` macro lets `PROPTEST_CASES` replace the count a test sets, so
//! these properties draw their values on a `TestRunner` of their own, which keeps it.
//!
//! Shared by the unit tests and the tests in `tests/`.

use proptest::strategy::Strategy;
use proptest::test_runner::{Config, TestCaseError, TestRunner};

/// Checks `property` on `cases` values drawn from `strategy`. A failure panics with the smallest
/// failing value proptest finds, as a `proptest!` test does.
pub fn check_cases<S: Strategy>(
    cases: u32,
    strategy: S,
    property: impl Fn(S::Value) -> Result<(), TestCaseError>,
) {
    let mut runner = TestRunner::new(Config::with_cases(cases));
    if let Err(failure) = runner.run(&strategy, property) {
        panic!("{failure}");
    }
}
