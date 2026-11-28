//! Every steepest step, computed once (MODEL.md §7, "Precomputed"; C#'s `PrecomputedIndex` and
//! `PrecomputedSearch`).

use super::neighbor_index::NeighborSearch;
use super::step::Step;
use crate::graph::engines::GraphView;
use crate::numerics::arithmetic::in_query_arithmetic;
use crate::parallelism::parallel_loop;
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};
use crate::parallelism::parallel_thresholds::ParallelThresholds;

/// The rows are built in parallel from this many: each row costs `V` steps, so 16 rows of a
/// 16-vertex graph are already 256 steps (C#'s value).
const MIN_PARALLEL_ROWS: usize = 16;

/// How a row stores a step, as C#'s: the next vertex (≥ 0) for a move; −1 at the beacon, −2 a
/// tie, −3 no descent; `−4 − next` for a dead point on the segment toward `next`.
const AT_BEACON: i32 = -1;
const TIE: i32 = -2;
const NO_DESCENT: i32 = -3;
const DEAD_POINT: i32 = -4; // minus the next vertex

/// The step as a row stores it.
pub(crate) fn encode(step: Step) -> i32 {
    match step {
        Step::Moves(next) => next as i32,
        Step::AtBeacon => AT_BEACON,
        Step::Tie => TIE,
        Step::NoDescent => NO_DESCENT,
        Step::DeadPoint(next) => DEAD_POINT - next as i32,
    }
}

/// The step a row stores as `code`.
pub(crate) fn decode(code: i32) -> Step {
    if code >= 0 {
        return Step::Moves(code as u32);
    }
    match code {
        AT_BEACON => Step::AtBeacon,
        TIE => Step::Tie,
        NO_DESCENT => Step::NoDescent,
        _ => Step::DeadPoint((DEAD_POINT - code) as u32),
    }
}

/// Every steepest step of a frozen graph: for each beacon, a row with the step of every vertex
/// toward it, found by the index the graph has otherwise. A step is then a lookup, `O(1)`. It
/// holds `V²` steps of 4 bytes each, for as long as the graph lives.
#[derive(Clone, Debug)]
pub(crate) struct PrecomputedIndex {
    /// `rows[b][u]`: the step of `u` toward `b`, as [`encode`] stores it.
    rows: Vec<Vec<i32>>,
    /// Where the algorithms go parallel when a step is a lookup:
    /// [`ParallelThresholds::PRECOMPUTED`], unless tests set smaller ones.
    pub(crate) thresholds: ParallelThresholds,
}

impl PrecomputedIndex {
    /// Computes every step of `view` with its index, one row per beacon, in parallel when
    /// `parallel` is given; cancelled through its token.
    ///
    /// # Panics
    ///
    /// If the graph has more than `i32::MAX − 3` vertices, which no table of `4·V²` bytes fits
    /// anyway.
    pub(crate) fn build<V: GraphView>(
        view: &V,
        parallel: Option<&ParallelOptions>,
    ) -> Result<PrecomputedIndex, Cancelled> {
        let vertex_count = view.vertex_count();
        assert!(
            vertex_count <= i32::MAX as u32 - 3,
            "precomputed steps hold at most 2^31 − 4 vertices"
        );
        let beacons: Vec<u32> = (0..vertex_count).collect();
        let rows = in_query_arithmetic!(view, T => {
            parallel_loop::map(beacons, parallel, MIN_PARALLEL_ROWS, |beacon| {
                let mut search = view.search::<T>(beacon);
                (0..vertex_count).map(|u| encode(search.steepest(u))).collect()
            })
        })?;
        Ok(PrecomputedIndex {
            rows,
            thresholds: ParallelThresholds::PRECOMPUTED,
        })
    }

    /// The steps toward `beacon`.
    pub(crate) fn row(&self, beacon: u32) -> &[i32] {
        &self.rows[beacon as usize]
    }
}

/// The steps toward one beacon, looked up in its row. It computes nothing.
pub(crate) struct PrecomputedSearch<'a> {
    row: &'a [i32],
}

impl<'a> PrecomputedSearch<'a> {
    pub(crate) fn new(index: &'a PrecomputedIndex, beacon: u32) -> PrecomputedSearch<'a> {
        PrecomputedSearch {
            row: index.row(beacon),
        }
    }
}

impl NeighborSearch for PrecomputedSearch<'_> {
    fn steepest(&mut self, u: u32) -> Step {
        decode(self.row[u as usize])
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn steps_are_stored_as_the_documented_codes_and_read_back() {
        // (step, code): C#'s codes, docs/CSHARP-API.md, "Neighbor indexes".
        let largest = i32::MAX as u32 - 3;
        let cases = [
            (Step::Moves(0), 0),
            (Step::Moves(7), 7),
            (Step::AtBeacon, -1),
            (Step::Tie, -2),
            (Step::NoDescent, -3),
            (Step::DeadPoint(0), -4),
            (Step::DeadPoint(7), -11),
            (Step::Moves(largest), largest as i32),
            (Step::DeadPoint(largest), i32::MIN),
        ];
        for (step, code) in cases {
            assert_eq!(encode(step), code, "{step:?}");
            assert_eq!(decode(code), step, "{code}");
        }
    }
}
