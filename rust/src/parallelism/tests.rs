//! Cancellation, through the public API (docs/RUST-API.md, "Parallelism"): a query given a
//! cancelled token returns `Err(Cancelled)`, whether its loops run in parallel or sequentially,
//! and one given a token not cancelled gives the sequential result. The 3 × 3 king's grid is below
//! every parallel threshold, so its loops run sequentially; the 40 × 40 grid (1,600 vertices) is
//! above them. That every parallel query gives the sequential result on random graphs is a
//! property, in `tests/properties/parallel.rs`.

use crate::testing::recipes::kings_grid;
use crate::{AttractionGraph, CancellationToken, Cancelled, NeighborIndexKind, ParallelOptions};

/// Options whose token is cancelled before the query starts: on one thread, and on every core.
fn cancelled_options() -> [ParallelOptions; 2] {
    let token = CancellationToken::new();
    token.cancel();
    [ParallelOptions::threads(1), ParallelOptions::default()]
        .map(|options| options.with_cancellation(token.clone()))
}

/// Every `_with` query of the graphs, by name, keeping only whether it was cancelled.
fn every_query(
    graph: &dyn AttractionGraph,
    center: u32,
    options: &ParallelOptions,
) -> [(&'static str, Result<(), Cancelled>); 9] {
    [
        (
            "attraction_tree_with",
            graph.attraction_tree_with(center, 0, options).map(drop),
        ),
        (
            "attraction_beacon_tree_with",
            graph.attraction_beacon_tree_with(center, options).map(drop),
        ),
        (
            "attraction_forest_with",
            graph.attraction_forest_with(center, options).map(drop),
        ),
        ("kernel_with", graph.kernel_with(options).map(drop)),
        (
            "is_in_kernel_with",
            graph.is_in_kernel_with(center, options).map(drop),
        ),
        (
            "component_kernel_with",
            graph.component_kernel_with(center, options).map(drop),
        ),
        (
            "is_in_component_kernel_with",
            graph.is_in_component_kernel_with(center, options).map(drop),
        ),
        (
            "minimum_cover_with",
            graph.minimum_cover_with(None, options).map(drop),
        ),
        (
            "greedy_cover_with",
            graph.greedy_cover_with(None, options).map(drop),
        ),
    ]
}

#[test]
fn a_query_with_a_cancelled_token_returns_cancelled() {
    for side in [3, 40] {
        let (g, center) = kings_grid(2, side, None);
        for options in cancelled_options() {
            let frozen = g.to_frozen_with(NeighborIndexKind::Automatic, &options);
            assert_eq!(
                frozen.err(),
                Some(Cancelled),
                "to_frozen_with, side {side}, {options:?}"
            );
            for (query, result) in every_query(&g, center, &options) {
                assert_eq!(result, Err(Cancelled), "{query}, side {side}, {options:?}");
            }
        }
    }
}

/// The queries again, on a 20 × 20 grid whose steps are precomputed: the loops that never go
/// parallel there check the token too.
#[test]
fn a_query_on_precomputed_steps_with_a_cancelled_token_returns_cancelled() {
    let (g, center) = kings_grid(2, 20, None);
    let precomputed = g
        .to_frozen_with(NeighborIndexKind::Precomputed, &ParallelOptions::default())
        .unwrap();
    for options in cancelled_options() {
        for (query, result) in every_query(&precomputed, center, &options) {
            assert_eq!(result, Err(Cancelled), "{query}, {options:?}");
        }
    }
}

#[test]
fn precomputing_with_a_cancelled_token_returns_cancelled() {
    let (g, _) = kings_grid(2, 20, None);
    for options in cancelled_options() {
        let precomputed = g.to_frozen_with(NeighborIndexKind::Precomputed, &options);
        assert_eq!(precomputed.err(), Some(Cancelled), "{options:?}");
    }
}

/// On the 3 × 3 grid and a 20 × 20 one: its 400 vertices are above the threshold of the kernel's
/// loop of candidates, and the sequential kernel of the 40 × 40 grid takes seconds in a debug
/// build.
#[test]
fn a_query_with_a_token_not_cancelled_gives_the_sequential_result() {
    for side in [3, 20] {
        let (g, center) = kings_grid(2, side, None);
        let options = ParallelOptions::default().with_cancellation(CancellationToken::new());
        assert_eq!(g.kernel_with(&options), Ok(g.kernel()));
        assert_eq!(
            g.is_in_kernel_with(center, &options),
            Ok(g.is_in_kernel(center))
        );
        assert_eq!(
            g.attraction_beacon_tree_with(center, &options),
            Ok(g.attraction_beacon_tree(center))
        );
    }
}
