//! The neighbor indexes (MODEL.md §7): the worked examples, and the properties of
//! `conformance/PROPERTIES.md`, "Frozen copies and neighbor indexes", which read the indexes'
//! internals: every index gives the linear scan's step for every vertex and beacon, on the Grid
//! recipe (many edges per vertex, at two scales) and the Hub recipe (one vertex with many
//! neighbors in random directions), with small scan out-degrees and leaves, so that most vertices
//! are searched and the trees are deep, and precomputed steps too; and the neighbors are arranged
//! as MODEL.md says.

use std::cmp::Ordering;

use proptest::prelude::*;

use super::kd_tree::{self, cut_axis};
use super::linear_search::LinearSearch;
use super::neighbor_index::{NeighborIndex, NeighborSearch};
use super::step::Step;
use crate::graph::engines::MutableGraph;
use crate::graph::engines::{FrozenGraph, GraphView};
use crate::numerics::arithmetic::in_query_arithmetic;
use crate::numerics::integer::Integer;
use crate::numerics::predicates::{CubeFace, angular_order, face, face_coordinate_order};
use crate::numerics::vector_math::direction;
use crate::parallelism::parallel_thresholds::ParallelThresholds;
use crate::testing::answers::{answers, parallel_answers};
use crate::testing::cases::check_cases;
use crate::testing::recipes::{grid, hub, kings_grid, large, medium, medium_directed};
use crate::{
    CancellationToken, Cancelled, DirectedGeometricGraph, FrozenDirectedGeometricGraph,
    FrozenGeometricGraph, GeometricGraph, NeighborIndexKind, ParallelOptions,
};

/// MODEL.md §7: `u = (0, 0)` with neighbors (3, 0), (2, 2), (0, 2) and (−2, 1), added in scrambled
/// order, and the beacon as vertex 5.
fn example(bx: i64, by: i64) -> GeometricGraph {
    let points = [[0, 0], [3, 0], [2, 2], [0, 2], [-2, 1], [bx, by]];
    GeometricGraph::from_points(0, points, [(0, 3), (0, 1), (0, 4), (0, 2)]).unwrap()
}

/// `u = (0, 0, 0)` with a neighbor on every face, two on face (x, +), added in scrambled order,
/// and the beacon (4, 3, 2) of MODEL.md §7 as vertex 8.
fn example_3d() -> GeometricGraph {
    let points = [
        [0, 0, 0],
        [1, 1, 1],  // face (x, +): a tie of the three axes goes to the lowest
        [3, 0, 1],  // face (x, +)
        [0, 3, 0],  // face (y, +)
        [0, 0, 4],  // face (z, +)
        [-2, 1, 0], // face (x, −)
        [1, -3, 1], // face (y, −)
        [2, 2, -3], // face (z, −)
        [4, 3, 2],
    ];
    GeometricGraph::from_points(
        0,
        points,
        [(0, 4), (0, 1), (0, 7), (0, 2), (0, 5), (0, 3), (0, 6)],
    )
    .unwrap()
}

/// The steepest step of `u` toward `beacon`, by the frozen graph's own index.
fn steepest(frozen: &FrozenGraph, beacon: u32, u: u32) -> Step {
    in_query_arithmetic!(frozen, T => frozen.search::<T>(beacon).steepest(u))
}

// Choosing the index.

#[test]
fn a_frozen_copy_takes_the_index_of_its_dimension() {
    let line = GeometricGraph::from_points(0, [[0], [2]], [(0, 1)]).unwrap();
    assert!(matches!(
        line.to_frozen().engine.neighbor_index(),
        NeighborIndex::Linear
    ));
    let NeighborIndex::Circular(circular) =
        example(4, 3).to_frozen().engine.neighbor_index().clone()
    else {
        panic!("2D searches the circular order");
    };
    assert_eq!(
        circular.scan_out_degree,
        super::circular::DEFAULT_SCAN_OUT_DEGREE
    );
    let NeighborIndex::KDTree(tree) = example_3d().to_frozen().engine.neighbor_index().clone()
    else {
        panic!("3D searches the cone k-d tree");
    };
    assert_eq!(
        (tree.scan_out_degree, tree.leaf_size),
        (
            kd_tree::default_scan_out_degree(3),
            kd_tree::default_leaf_size(3)
        )
    );
}

// The circular order.

#[test]
fn the_circular_search_finds_the_steepest_neighbor_of_the_example() {
    // ub falls between (3, 0) and (2, 2), and (2, 2) is steeper; then ub after every neighbor,
    // between (−2, 1) and, wrapping around, (3, 0).
    for (bx, by, expected) in [(4, 3, 2), (4, -1, 1)] {
        let frozen = FrozenGraph::with_index_parameters(&example(bx, by).engine, Some(0), None); // searched, not scanned
        assert_eq!(steepest(&frozen, 5, 0), Step::Moves(expected));
    }
}

#[test]
fn a_frozen_2d_copy_keeps_the_neighbors_in_angular_order() {
    use crate::UndirectedGraph;
    let g = example(4, 3);
    assert_eq!(g.neighbors(0), [3, 1, 4, 2], "the order they were added");
    assert_eq!(
        g.to_frozen().neighbors(0),
        [1, 2, 3, 4],
        "(3, 0), (2, 2), (0, 2), (−2, 1)"
    );
}

#[test]
fn a_frozen_directed_copy_orders_only_the_out_neighbors() {
    use crate::DirectedGraph;
    let points = [[0, 0], [3, 0], [2, 2], [0, 2], [-2, 1]];
    let frozen = DirectedGeometricGraph::from_points(0, points, [(0, 3), (0, 1), (4, 0), (2, 0)])
        .unwrap()
        .to_frozen();
    assert_eq!(frozen.out_neighbors(0), [1, 3]);
    assert_eq!(frozen.in_neighbors(0), [4, 2]);
}

#[test]
fn the_circular_search_handles_one_neighbor_and_none() {
    // With one neighbor the two candidates are the same vertex: it is considered twice and must
    // not tie with itself. Without neighbors there is no descent.
    let g = GeometricGraph::from_points(0, [[0, 0], [1, 0], [5, 5]], [(0, 1)]).unwrap();
    let frozen = FrozenGraph::with_index_parameters(&g.engine, Some(0), None);
    assert_eq!(steepest(&frozen, 1, 0), Step::Moves(1));
    assert_eq!(steepest(&frozen, 1, 2), Step::NoDescent);
    assert_eq!(steepest(&frozen, 1, 1), Step::AtBeacon);
}

// The cone k-d tree.

#[test]
fn a_frozen_3d_copy_arranges_the_neighbors_as_the_cone_kd_tree() {
    // Grouped by face, (x, +) first; within (x, +), sorted by the face coordinate on y: (3, 0, 1)
    // has 0/3 and (1, 1, 1) has 1/1. With leaves of one neighbor, (1, 1, 1) in the middle is the
    // cut, and (3, 0, 1) is the lower part.
    let g = example_3d();
    let frozen = FrozenGraph::with_index_parameters(&g.engine, Some(0), Some(1));
    let NeighborIndex::KDTree(index) = frozen.neighbor_index() else {
        panic!("3D searches the cone k-d tree");
    };
    assert_eq!(
        g.engine.out_neighbors(0),
        [4, 1, 7, 2, 5, 3, 6],
        "the order they were added"
    );
    assert_eq!(frozen.out_neighbors(0), [2, 1, 5, 3, 6, 4, 7]);
    assert_eq!(index.face_starts(0), [0, 2, 3, 4, 5, 6, 7]);
    assert_eq!(
        index.face_starts(1),
        [0, 0, 1, 1, 1, 1, 1],
        "(0, 0, 0) is on its face (x, −)"
    );
    assert_eq!(
        index.face_starts(8),
        [0; 7],
        "no neighbors: scanned, so no tree"
    );
}

#[test]
fn the_kd_tree_search_finds_the_steepest_neighbor() {
    // Toward (4, 3, 2), (1, 1, 1) is the steepest: cos² = 81/87, against 196/290 for (3, 0, 1),
    // the next. It reaches the neighbor: n = 9 ≥ m = 3.
    let g = example_3d();
    for leaf_size in [1, 2, 8] {
        let frozen = FrozenGraph::with_index_parameters(&g.engine, Some(0), Some(leaf_size));
        assert_eq!(steepest(&frozen, 8, 0), Step::Moves(1));
    }
}

// Precomputed steps.

fn precomputed(g: &GeometricGraph) -> FrozenGraph {
    FrozenGraph::with_options(&g.engine, NeighborIndexKind::Precomputed, None, None, None).unwrap()
}

#[test]
fn precomputed_steps_are_chosen_at_freezing_and_keep_the_neighbor_order() {
    for g in [example(4, 3), example_3d()] {
        let (automatic, stored) = (g.to_frozen().engine, precomputed(&g));
        assert!(matches!(
            automatic.neighbor_index(),
            NeighborIndex::Circular(_) | NeighborIndex::KDTree(_)
        ));
        assert!(matches!(
            stored.neighbor_index(),
            NeighborIndex::Precomputed(_)
        ));
        for u in 0..g.engine.vertex_count() {
            // The order of the index that computed the steps: angular in 2D, the tree in 3D.
            assert_eq!(stored.out_neighbors(u), automatic.out_neighbors(u));
        }
    }
}

#[test]
fn precomputed_steps_are_the_computed_steps() {
    for g in [example(4, 3), example(-1, 3), example_3d()] {
        let (automatic, stored) = (g.to_frozen().engine, precomputed(&g));
        for beacon in 0..g.engine.vertex_count() {
            for u in 0..g.engine.vertex_count() {
                assert_eq!(
                    steepest(&stored, beacon, u),
                    steepest(&automatic, beacon, u)
                );
            }
        }
    }
}

#[test]
fn an_empty_graph_has_no_rows() {
    let empty = GeometricGraph::new(2, 0).unwrap();
    let options = ParallelOptions::default();
    let frozen = empty
        .to_frozen_with(NeighborIndexKind::Precomputed, &options)
        .unwrap();
    assert!(crate::AttractionGraph::kernel(&frozen).is_empty());
}

#[test]
fn a_cancelled_freeze_returns_cancelled() {
    let token = CancellationToken::new();
    token.cancel();
    let options = ParallelOptions::default().with_cancellation(token);
    let g = example_3d();
    assert_eq!(
        g.to_frozen_with(NeighborIndexKind::Automatic, &options)
            .err(),
        Some(Cancelled)
    );
    assert_eq!(
        g.to_directed()
            .to_frozen_with(NeighborIndexKind::Precomputed, &options)
            .err(),
        Some(Cancelled)
    );
}

/// C#'s tiny thresholds, from which every loop of a small graph goes parallel.
const TINY: ParallelThresholds = ParallelThresholds {
    step_loop: 8,
    tree_level: 8,
    kernel_loop: 2,
    sequential_witnesses: 4,
};

/// A copy of `source` with precomputed steps, built in parallel, with the tiny thresholds.
fn tiny_precomputed(source: &MutableGraph, options: &ParallelOptions) -> FrozenGraph {
    let mut frozen = FrozenGraph::with_options(
        source,
        NeighborIndexKind::Precomputed,
        Some(options),
        None,
        None,
    )
    .unwrap();
    frozen.set_precomputed_thresholds(TINY);
    frozen
}

// Properties.

/// The steps of `frozen`'s index against the linear scan of the same graph, for every vertex and
/// beacon.
fn check_same_steps(frozen: &FrozenGraph) -> Result<(), TestCaseError> {
    in_query_arithmetic!(frozen, T => {
        for beacon in 0..frozen.vertex_count() {
            let (mut index, mut scan) = (frozen.search::<T>(beacon), LinearSearch::<FrozenGraph, T>::new(frozen, beacon));
            for u in 0..frozen.vertex_count() {
                prop_assert_eq!(index.steepest(u), scan.steepest(u), "vertex {} toward {}", u, beacon);
            }
        }
    });
    Ok(())
}

/// Each part of face `on` splits at its middle neighbor `w`: the neighbors before it have face
/// coordinates at most its own on the cut's axis, those after it at least.
fn check_cuts<T: Integer>(
    directions: &[Vec<T>],
    on: CubeFace,
    depth: usize,
    leaf_size: usize,
) -> Result<(), TestCaseError> {
    if directions.len() <= leaf_size {
        return Ok(());
    }
    let axis = cut_axis(on, depth, directions[0].len());
    let middle = directions.len() / 2;
    let uw = &directions[middle];
    prop_assert!(
        directions[..middle]
            .iter()
            .all(|uv| face_coordinate_order(uv, uw, on, axis) != Ordering::Greater)
    );
    prop_assert!(
        directions[middle + 1..]
            .iter()
            .all(|uv| face_coordinate_order(uv, uw, on, axis) != Ordering::Less)
    );
    check_cuts(&directions[..middle], on, depth + 1, leaf_size)?;
    check_cuts(&directions[middle + 1..], on, depth + 1, leaf_size)
}

fn directions_from<T: Integer>(view: &FrozenGraph, u: u32, neighbors: &[u32]) -> Vec<Vec<T>> {
    let direction_to = |&v: &u32| {
        let mut uv = vec![T::zero(); view.dimension()];
        direction(view.position(u), view.position(v), &mut uv);
        uv
    };
    neighbors.iter().map(direction_to).collect()
}

proptest! {
    #[test]
    fn the_circular_index_gives_the_steps_of_the_linear_scan(g in grid(2), d in medium_directed(2), scan_out_degree in 0..=3_usize) {
        check_same_steps(&FrozenGraph::with_index_parameters(&g.engine, Some(scan_out_degree), None))?;
        check_same_steps(&FrozenGraph::with_index_parameters(&d.engine, Some(scan_out_degree), None))?;
    }

    #[test]
    fn frozen_neighbors_are_in_strictly_increasing_angular_order(g in grid(2)) {
        let frozen = g.to_frozen().engine;
        for u in 0..frozen.vertex_count() {
            let directions = directions_from::<num_bigint::BigInt>(&frozen, u, frozen.out_neighbors(u));
            prop_assert!(directions.windows(2).all(|pair| angular_order(&pair[0], &pair[1]) == Ordering::Less));
        }
    }

    #[test]
    fn the_kd_tree_gives_the_steps_of_the_linear_scan(
        g in (3..=6_usize).prop_flat_map(grid),
        scan_out_degree in 0..=3_usize,
        leaf_size in 1..=4_usize,
    ) {
        check_same_steps(&FrozenGraph::with_index_parameters(&g.engine, Some(scan_out_degree), Some(leaf_size)))?;
    }

    #[test]
    fn the_kd_tree_at_a_hub_gives_the_steps_of_the_linear_scan(g in (3..=6_usize).prop_flat_map(hub), leaf_size in 1..=8_usize) {
        check_same_steps(&FrozenGraph::with_index_parameters(&g.engine, Some(0), Some(leaf_size)))?;
    }

    #[test]
    fn precomputed_steps_are_those_of_the_linear_scan(g in grid(2), h in grid(3)) {
        for graph in [&g, &h] {
            let frozen = FrozenGraph::with_options(&graph.engine, NeighborIndexKind::Precomputed, None, Some(0), Some(1)).unwrap();
            prop_assert!(matches!(frozen.neighbor_index(), NeighborIndex::Precomputed(_)));
            check_same_steps(&frozen)?;
        }
    }

    /// From 3D each searched vertex's out-neighbors are grouped by face, and every cut splits its
    /// part as MODEL.md §7 says; the other vertices keep the source's order.
    #[test]
    fn frozen_neighbors_are_arranged_as_the_cone_kd_tree(g in grid(3), scan_out_degree in 0..=3_usize, leaf_size in 1..=4_usize) {
        let frozen = FrozenGraph::with_index_parameters(&g.engine, Some(scan_out_degree), Some(leaf_size));
        let NeighborIndex::KDTree(index) = frozen.neighbor_index() else {
            panic!("3D searches the cone k-d tree");
        };
        for u in 0..frozen.vertex_count() {
            let (arranged, source) = (frozen.out_neighbors(u), g.engine.out_neighbors(u));
            if arranged.len() <= scan_out_degree {
                prop_assert_eq!(arranged, source);
                continue;
            }
            let (mut sorted_arranged, mut sorted_source) = (arranged.to_vec(), source.to_vec());
            sorted_arranged.sort_unstable();
            sorted_source.sort_unstable();
            prop_assert_eq!(sorted_arranged, sorted_source);
            let starts = index.face_starts(u);
            for f in 0..6 {
                let part = &arranged[starts[f] as usize..starts[f + 1] as usize];
                let directions = directions_from::<num_bigint::BigInt>(&frozen, u, part);
                prop_assert!(directions.iter().all(|uv| face(uv).number() == f));
                check_cuts(&directions, CubeFace::from_number(f), 0, leaf_size)?;
            }
        }
    }
}

/// A copy frozen in parallel is the sequential copy (`conformance/PROPERTIES.md`, "Parallel
/// execution"): the same neighbors in the same order, and from 3D the same faces. The Large graphs
/// have enough vertices for the arranging to go parallel; 20 of them, as C#'s.
#[test]
fn a_copy_frozen_in_parallel_is_the_sequential_copy() {
    check_cases(20, (2..=4_usize).prop_flat_map(large), |g| {
        let options = ParallelOptions::threads(4);
        let parallel = g
            .to_frozen_with(NeighborIndexKind::Automatic, &options)
            .unwrap()
            .engine;
        prop_assert_eq!(
            format!("{parallel:?}"),
            format!("{:?}", g.to_frozen().engine)
        );
        Ok(())
    });
}

/// A precomputed copy with tiny thresholds, so that its parallel paths run on small graphs,
/// answers every query as the copy that computes its steps, sequentially and in parallel. Medium
/// graphs for ties and dead points, small king's grids for wide trees. Every query hands its work
/// to the pool, so 40 cases, as C#'s.
#[test]
fn precomputed_steps_with_tiny_thresholds_answer_as_the_computing_copy() {
    let graphs = (2..=4_usize).prop_flat_map(medium);
    let directed = (2..=4_usize).prop_flat_map(medium_directed);
    check_cases(40, (graphs, directed, 3..=5_usize), |(g, d, side)| {
        let options = ParallelOptions::threads(4);
        let (grid, _) = kings_grid(2, side, None);
        for g in [&g, &grid] {
            let expected = answers(&g.to_frozen());
            let tiny = FrozenGeometricGraph {
                engine: tiny_precomputed(&g.engine, &options),
            };
            prop_assert_eq!(&answers(&tiny), &expected);
            prop_assert_eq!(&parallel_answers(&tiny, &options), &expected);
        }
        let expected = answers(&d.to_frozen());
        let tiny = FrozenDirectedGeometricGraph {
            engine: tiny_precomputed(&d.engine, &options),
        };
        prop_assert_eq!(&answers(&tiny), &expected);
        prop_assert_eq!(&parallel_answers(&tiny, &options), &expected);
        Ok(())
    });
}
