//! The sizes from which the algorithms run in parallel (C#'s `ParallelThresholds`).

use super::parallel_loop::MIN_PARALLEL_COUNT;

/// A size no loop reaches: the loop always runs sequentially.
const NEVER: usize = usize::MAX;

/// The sizes from which the algorithms run in parallel, for one neighbor index. A parallel loop
/// costs a few microseconds to start, so it pays only once its work outweighs that, and the work
/// depends on what a step costs: each index has its own thresholds. These are C#'s measured
/// values (docs/research/parallel-benchmarks.md, docs/research/precomputed-index.md), until Rust
/// measures its own.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) struct ParallelThresholds {
    /// A loop of one step per item (the forest's steps) goes parallel from this many items.
    pub(crate) step_loop: usize,
    /// A reverse search hands off to its parallel phase at its first level with at least this
    /// many vertices, and from then on each level goes parallel from this many.
    pub(crate) tree_level: usize,
    /// A kernel loop, over candidates or over the remaining witnesses, goes parallel from this
    /// many items; so do the attracted sets of the minimum cover, a beacon tree each.
    pub(crate) kernel_loop: usize,
    /// `is_in_kernel` tries this many witnesses sequentially before going parallel: failing
    /// candidates fail at the first witnesses or test hundreds.
    pub(crate) sequential_witnesses: usize,
}

impl ParallelThresholds {
    /// For the indexes that compute their steps, about 150 ns a step in 2D: a loop of 256 single
    /// steps is already about twice as fast in parallel, and a kernel candidate can cost many
    /// steps, so 64 of them already pay off.
    pub(crate) const COMPUTED: ParallelThresholds = ParallelThresholds {
        step_loop: MIN_PARALLEL_COUNT,
        tree_level: 256,
        kernel_loop: 64,
        sequential_witnesses: 128,
    };

    /// For precomputed steps, a few nanoseconds a lookup: the forest's steps and `is_in_kernel`'s
    /// witnesses never go parallel, their parallel loops being slower at every size C# measured.
    /// The kernel's candidates still do, from 64: each can cost thousands of lookups.
    pub(crate) const PRECOMPUTED: ParallelThresholds = ParallelThresholds {
        step_loop: NEVER,
        tree_level: 256,
        kernel_loop: 64,
        sequential_witnesses: NEVER,
    };
}
