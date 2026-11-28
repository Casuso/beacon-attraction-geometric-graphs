//! The tuning benchmarks' results as criterion saves them, read back to print the tables of
//! docs/RUST-API.md: each case's mean time for one iteration, in
//! `target/criterion/GROUP/FUNCTION/VALUE/new/estimates.json`.

use std::fs;
use std::path::PathBuf;
use std::time::{Duration, SystemTime};

use criterion::Criterion;

/// Where the tuning benchmarks keep criterion's results: the crate's `target/criterion`.
fn output_directory() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("target/criterion")
}

/// Criterion as the tuning benchmarks run it: short runs, since each case is a single, steady
/// operation, its results where [`mean`] reads them, and its command line read, so that a filter
/// runs some cases only.
pub fn criterion() -> Criterion {
    Criterion::default()
        .warm_up_time(Duration::from_millis(500))
        .measurement_time(Duration::from_millis(1500))
        .nresamples(10_000)
        .output_directory(&output_directory())
        .configure_from_args()
}

/// The mean time of one iteration of a case in nanoseconds, if criterion measured it after
/// `since`: a case that this run did not measure has none, even if an earlier run did.
pub fn mean(group: &str, function: &str, value: &str, since: SystemTime) -> Option<f64> {
    let path = output_directory()
        .join(group)
        .join(function)
        .join(value)
        .join("new/estimates.json");
    let modified = fs::metadata(&path).ok()?.modified().ok()?;
    if modified < since {
        return None;
    }
    let estimates: serde_json::Value = serde_json::from_slice(&fs::read(&path).ok()?).ok()?;
    estimates["mean"]["point_estimate"].as_f64()
}
