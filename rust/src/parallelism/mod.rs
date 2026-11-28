//! Parallel execution (docs/RUST-API.md, "Parallelism"): the caller's options, and the loops that
//! honor them, on rayon.

pub(crate) mod parallel_loop;
pub(crate) mod parallel_options;
pub(crate) mod parallel_thresholds;

#[cfg(test)]
mod tests;
