//! The sizes from which the algorithms run in parallel (C#'s `ParallelThresholds`).

/// A size no loop reaches: the loop always runs sequentially.
const NEVER: usize = usize::MAX;

/// The sizes from which the algorithms run in parallel, for one neighbor index. It is `pub` for
/// the tuning benchmarks' hidden module only: this module is private.
///
/// A parallel loop pays only once its work outweighs its start, and the work depends on what a
/// step costs, so each index has its own thresholds. Rust's were measured on an Apple M1 Pro
/// (`benches/parallel_thresholds.rs`; docs/RUST-API.md, "Parallelism"): there a query's hand-off
/// to the pool of 8 threads costs about 13 µs, and a parallel loop inside it pays once it holds
/// about 50 to 100 µs of work, five times C#'s.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct ParallelThresholds {
    /// A loop of one step per item goes parallel from this many items: the forest's steps, and
    /// `is_in_kernel`'s witnesses after its first ones.
    pub step_loop: usize,
    /// A reverse search hands off to its parallel phase at its first level with at least this
    /// many vertices, and from then on each level goes parallel from this many.
    pub tree_level: usize,
    /// A loop of costly items goes parallel from this many: the kernel's candidates, each up to
    /// one step per vertex, and the minimum cover's attracted sets, a beacon tree each.
    pub kernel_loop: usize,
    /// `is_in_kernel` tries this many witnesses sequentially before the rest can go parallel: a
    /// failing candidate fails at its first witnesses or after hundreds.
    pub sequential_witnesses: usize,
}

impl ParallelThresholds {
    /// For the indexes that compute their steps, about 110 ns a step on `king-grid-90k`.
    ///
    /// - A loop of single steps pays from about 1,000 of them: at 256 it is 2.5 times slower, at
    ///   2,048 1.5 times faster.
    /// - A tree's hand-off at its first level of 256 vertices is the fastest of 32 to 1,024 on the
    ///   grids, and the only one that loses nothing on `random-geometric-2d-100k`, whose widest
    ///   level is 177.
    /// - A kernel candidate can cost a step per vertex, so 64 of them pay; when they fail at
    ///   once, the loss is tens of microseconds.
    /// - 16 witnesses in order catch the candidates that fail at once, as 128 do, and cost a
    ///   passing candidate a tenth as much: 10 µs instead of 50 on `king-grid-2k`.
    pub const COMPUTED: ParallelThresholds = ParallelThresholds {
        step_loop: 1024,
        tree_level: 256,
        kernel_loop: 64,
        sequential_witnesses: 16,
    };

    /// For precomputed steps, a few nanoseconds a lookup. A loop of single lookups was slower in
    /// parallel at every size measured, up to 2,048 (4 times), so the forest's steps and
    /// `is_in_kernel`'s witnesses never go parallel. The kernel's candidates still do, from 64:
    /// each can cost thousands of lookups. A tree's hand-off stays at 256: below it, the small
    /// trees that precomputed steps fit lose up to 12 times.
    pub const PRECOMPUTED: ParallelThresholds = ParallelThresholds {
        step_loop: NEVER,
        tree_level: 256,
        kernel_loop: 64,
        sequential_witnesses: NEVER,
    };
}
