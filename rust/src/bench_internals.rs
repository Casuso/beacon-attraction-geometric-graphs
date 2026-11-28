//! What the crate's own tuning benchmarks need from its internals (`benches/neighbor_search.rs`
//! and `benches/parallel_thresholds.rs`; docs/RUST-API.md, "Tests and benchmarks"): copies whose
//! index always searches, with the cone k-d tree's leaf size chosen; steepest steps timed alone,
//! by the index or by the linear scan; the crate's parallel loop; and other parallel thresholds.
//!
//! Compiled only with the `bench-internals` feature, and hidden from the documentation: it is not
//! part of the API, and may change with the benchmarks.

use crate::graph::engines::{FrozenGraph, GraphView};
use crate::graph::index_kind::NeighborIndexKind;
use crate::indexes::linear_search::LinearSearch;
use crate::indexes::neighbor_index::NeighborSearch;
use crate::numerics::arithmetic::{ArithmeticPath, in_query_arithmetic};
use crate::parallelism::parallel_loop::{self, run_with};
use crate::parallelism::parallel_options::NEVER_CANCELLED;
pub use crate::parallelism::parallel_thresholds::ParallelThresholds;
use crate::{FrozenGeometricGraph, GeometricGraph, ParallelOptions};

/// A frozen copy of `graph` whose index never scans (scan out-degree 0), so that it searches at
/// every degree; from 3D its tree's leaves hold `leaf_size` neighbors, or the default's.
pub fn searching_copy(graph: &GeometricGraph, leaf_size: Option<usize>) -> FrozenGeometricGraph {
    let engine = FrozenGraph::with_options(
        &graph.engine,
        NeighborIndexKind::Automatic,
        None,
        Some(0),
        leaf_size,
    )
    .expect(NEVER_CANCELLED);
    FrozenGeometricGraph { engine }
}

/// Whether the copy's queries compute with the big integer rather than `i128` (MODEL.md §8.2).
pub fn computes_in_big_integers(copy: &FrozenGeometricGraph) -> bool {
    copy.engine.query_arithmetic() == ArithmeticPath::BigInt
}

/// `copy`, with the algorithms going parallel from `thresholds` instead of its index's.
pub fn with_thresholds(
    mut copy: FrozenGeometricGraph,
    thresholds: ParallelThresholds,
) -> FrozenGeometricGraph {
    copy.engine.set_thresholds(thresholds);
    copy
}

/// One search per beacon, made once, so that a benchmark times the steps alone: the copy's own
/// index, or the linear scan of the same copy.
pub struct Steps<'a> {
    searches: Vec<Box<dyn NeighborSearch + 'a>>,
}

impl<'a> Steps<'a> {
    /// The searches of the copy's own index.
    pub fn by_index(copy: &'a FrozenGeometricGraph, beacons: &[u32]) -> Steps<'a> {
        let view = &copy.engine;
        let search = |beacon: u32| -> Box<dyn NeighborSearch + 'a> {
            in_query_arithmetic!(view, T => Box::new(view.search::<T>(beacon)))
        };
        Steps {
            searches: beacons.iter().map(|&beacon| search(beacon)).collect(),
        }
    }

    /// The searches of the linear scan, which tries every neighbor.
    pub fn by_linear_scan(copy: &'a FrozenGeometricGraph, beacons: &[u32]) -> Steps<'a> {
        let view = &copy.engine;
        let search = |beacon: u32| -> Box<dyn NeighborSearch + 'a> {
            in_query_arithmetic!(view, T => Box::new(LinearSearch::<FrozenGraph, T>::new(view, beacon)))
        };
        Steps {
            searches: beacons.iter().map(|&beacon| search(beacon)).collect(),
        }
    }

    /// How many beacons the searches go toward: the steps each call of
    /// [`step_from`](Steps::step_from) takes.
    pub fn len(&self) -> usize {
        self.searches.len()
    }

    /// Whether there are no searches.
    pub fn is_empty(&self) -> bool {
        self.searches.is_empty()
    }

    /// One steepest step from `u` toward every beacon. Returns the steps' sum as numbers, so that
    /// the compiler keeps every step.
    pub fn step_from(&mut self, u: u32) -> u64 {
        self.searches
            .iter_mut()
            .map(|search| search.steepest(u).to_bits())
            .sum()
    }
}

/// What a query with `options` pays before its work: the hand-off to their pool, and back.
pub fn hand_off(options: &ParallelOptions) {
    run_with(options, || ());
}

/// A loop of `items` items through the crate's parallel loop, each taking `steps_per_item`
/// steepest steps toward `beacon`, from vertices of its own: in parallel however few the items, or
/// sequentially. Either way it runs in the pool of `options`, as a query's loops do, so that the
/// two differ only by the loop. Returns the steps' sum as numbers, so that the compiler keeps
/// every step.
pub fn loop_of_steps(
    copy: &FrozenGeometricGraph,
    beacon: u32,
    items: usize,
    steps_per_item: usize,
    options: &ParallelOptions,
    in_parallel: bool,
) -> u64 {
    let view = &copy.engine;
    let vertex_count = view.vertex_count() as usize;
    let item_numbers: Vec<usize> = (0..items).collect();
    let parallel = in_parallel.then_some(options);
    let sums = run_with(options, || {
        in_query_arithmetic!(view, T => parallel_loop::map_init(
            &item_numbers,
            parallel,
            1,
            || view.search::<T>(beacon),
            |search, item| {
                let first = item * steps_per_item;
                (first..first + steps_per_item)
                    .map(|k| search.steepest((k % vertex_count) as u32).to_bits())
                    .sum::<u64>()
            },
        ))
        .expect(NEVER_CANCELLED)
    });
    sums.into_iter().sum()
}
