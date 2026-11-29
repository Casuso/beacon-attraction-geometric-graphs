//! Parallel execution (`conformance/PROPERTIES.md`, "Parallel execution"): every parallel query
//! gives the sequential result, and a frozen copy queried from many threads at once gives every
//! query the result it gives alone. The graphs are above the sizes where the loops go parallel,
//! and they are built without validation, to keep generation fast: the comparison does not need
//! a valid graph. That a copy frozen in parallel is the sequential copy reads the copy's
//! internals, so it is a unit test of the crate.

use std::collections::HashMap;

use beacon_attraction::{AttractionGraph, AttractionTree, NeighborIndexKind, ParallelOptions};
use proptest::prelude::*;

use crate::cases::check_cases;
use crate::recipes::{kings_grid, large, line, random_geometric, without_some_arcs};

/// One beacon's answers, as text: its forest, its tree, a path toward it, and the kernel test.
fn answers_of(graph: &impl AttractionGraph, beacon: u32) -> String {
    let start = (beacon + 1) % graph.vertex_count();
    format!(
        "{:?} | {:?} | {:?} | {}",
        graph.attraction_forest(beacon),
        graph.attraction_beacon_tree(beacon),
        graph.attraction_path(beacon, start),
        graph.is_in_kernel(beacon)
    )
}

/// 8 threads share the one copy, each asking for the answers of 3 beacons, starting at its own:
/// every beacon is asked three times, by different threads at once.
fn check_many_threads(
    frozen: &(impl AttractionGraph + Sync),
    beacons: &[u32; 8],
) -> Result<(), TestCaseError> {
    let alone: Vec<String> = beacons.iter().map(|&b| answers_of(frozen, b)).collect();
    let together: Vec<Vec<String>> = std::thread::scope(|scope| {
        let ask = |first: usize| {
            move || {
                (first..first + 3)
                    .map(|i| answers_of(frozen, beacons[i % 8]))
                    .collect()
            }
        };
        let threads: Vec<_> = (0..8).map(|first| scope.spawn(ask(first))).collect();
        threads
            .into_iter()
            .map(|thread| thread.join().unwrap())
            .collect()
    });
    for (first, answers) in together.iter().enumerate() {
        for (i, answer) in (first..first + 3).zip(answers) {
            prop_assert_eq!(answer, &alone[i % 8]);
        }
    }
    Ok(())
}

/// Every kernel query, parallel against sequential.
fn check_same_kernels(
    graph: &dyn AttractionGraph,
    beacons: &[u32],
    options: &ParallelOptions,
) -> Result<(), TestCaseError> {
    prop_assert_eq!(graph.kernel_with(options).unwrap(), graph.kernel());
    prop_assert_eq!(
        graph.component_kernel_with(0, options).unwrap(),
        graph.component_kernel(0)
    );
    for &b in beacons {
        prop_assert_eq!(
            graph.is_in_kernel_with(b, options).unwrap(),
            graph.is_in_kernel(b)
        );
        prop_assert_eq!(
            graph.is_in_component_kernel_with(b, options).unwrap(),
            graph.is_in_component_kernel(b)
        );
    }
    Ok(())
}

/// The three trees, parallel against sequential: the center's, another beacon's, and the tree of
/// a vertex toward that beacon.
fn check_same_trees(
    graph: &dyn AttractionGraph,
    center: u32,
    beacon: u32,
    vertex: u32,
    options: &ParallelOptions,
) -> Result<(), TestCaseError> {
    prop_assert_eq!(
        graph.attraction_beacon_tree_with(center, options).unwrap(),
        graph.attraction_beacon_tree(center)
    );
    prop_assert_eq!(
        graph.attraction_beacon_tree_with(beacon, options).unwrap(),
        graph.attraction_beacon_tree(beacon)
    );
    prop_assert_eq!(
        graph.attraction_tree_with(beacon, vertex, options).unwrap(),
        graph.attraction_tree(beacon, vertex)
    );
    Ok(())
}

/// The most vertices at one depth of `tree`, counting from those directly under its end.
fn widest_level(tree: &AttractionTree) -> usize {
    let mut under: HashMap<Option<u32>, Vec<u32>> = HashMap::new();
    for (v, next) in tree.iter() {
        under.entry(next).or_default().push(v);
    }
    let mut widest = 0;
    let mut level = under.get(&None).cloned().unwrap_or_default();
    while !level.is_empty() {
        widest = widest.max(level.len());
        let mut next_level = Vec::new();
        for v in level {
            next_level.extend(under.get(&Some(v)).into_iter().flatten());
        }
        level = next_level;
    }
    widest
}

/// A king's grid side: 70 to 80 points in 2D, 10 to 12 in 3D, so that a beacon tree has levels
/// of more than 256 vertices, where a tree's search goes parallel.
fn dimension_and_side() -> impl Strategy<Value = (usize, usize)> {
    (2..=3_usize).prop_flat_map(|dimension| {
        let side = if dimension == 2 {
            70..=80_usize
        } else {
            10..=12_usize
        };
        (Just(dimension), side)
    })
}

/// The cases of each property but three, as C#'s: large graphs, so fewer than the default.
const CASES: u32 = 20;

/// On the Large recipe, and on its frozen copy, frozen in parallel too.
#[test]
fn the_forest_in_parallel_is_the_sequential_forest() {
    let graphs = (2..=4_usize).prop_flat_map(large);
    let beacons = prop::array::uniform3(0..1100_u32);
    check_cases(CASES, (graphs, beacons), |(g, beacons)| {
        let options = ParallelOptions::threads(4);
        let frozen = g
            .to_frozen_with(NeighborIndexKind::Automatic, &options)
            .unwrap();
        for graph in [&g as &dyn AttractionGraph, &frozen] {
            for &b in &beacons {
                let forest = graph.attraction_forest_with(b, &options).unwrap();
                prop_assert_eq!(forest, graph.attraction_forest(b));
            }
        }
        Ok(())
    });
}

/// Every vertex of a line of 200 to 400 vertices is in the kernel, so every candidate tests every
/// witness: the kernel's loop of candidates at its costliest. The line is connected, so the
/// component kernels are the same computation (the random graphs test them). Its directed copy,
/// two arcs per edge, is the same on the directed path.
#[test]
fn the_kernels_in_parallel_are_the_sequential_kernels_on_a_line() {
    let lines = (2..=3_usize).prop_flat_map(|dimension| line(dimension, 200..=400));
    let beacons = prop::array::uniform2(0..200_u32);
    check_cases(CASES, (lines, beacons), |(g, beacons)| {
        let options = ParallelOptions::threads(4);
        let d = g.to_directed();
        let forms: [&dyn AttractionGraph; 4] = [&g, &g.to_frozen(), &d, &d.to_frozen()];
        for graph in forms {
            let kernel = graph.kernel();
            prop_assert_eq!(kernel.len(), graph.vertex_count() as usize); // the worst case, as intended
            prop_assert_eq!(graph.kernel_with(&options).unwrap(), kernel);
            for &b in &beacons {
                prop_assert!(graph.is_in_kernel_with(b, &options).unwrap());
            }
        }
        Ok(())
    });
}

/// A line of 1,100 to 1,400 vertices, with a vertex `s` just above the middle, joined to the
/// line's two ends, and a vertex `t` above `s`, joined to `s` alone. Toward any other vertex of the
/// line, the steepest edge of `s` passes that vertex by and stops at a dead point, so `s` keeps
/// every such vertex out of the kernel. Every vertex of the line still steps along it, and `t`
/// steps to `s`. With three out-neighbors, more than any other vertex, `s` is the last witness,
/// however a sort orders equal degrees: `is_in_kernel` finds it in its parallel part, after the
/// first witnesses have passed, and enough of them are left to go parallel. The other kernel
/// properties never get there: on the plain lines every witness passes, and on the Large graphs a
/// failing candidate fails at its first witnesses. The kernel stays cheap: once `s` fails a
/// candidate, it is every later candidate's first witness.
#[test]
fn the_kernel_tests_in_parallel_find_a_late_failing_witness() {
    let lines = (2..=3_usize).prop_flat_map(|dimension| line(dimension, 1100..=1400));
    let beacons = prop::array::uniform2(1..199_u32);
    check_cases(CASES, (lines, beacons), |(mut g, beacons)| {
        let last = g.vertex_count() - 1;
        let middle = (g.coordinates(0)[0].mantissa() + g.coordinates(last)[0].mantissa()) / 2;
        let s = g.add_vertex(above(g.dimension(), middle, 1000)).unwrap();
        let t = g.add_vertex(above(g.dimension(), middle, 2000)).unwrap();
        g.add_edge(0, s).unwrap();
        g.add_edge(last, s).unwrap();
        g.add_edge(s, t).unwrap();

        let options = ParallelOptions::threads(4);
        let d = g.to_directed();
        let forms: [&dyn AttractionGraph; 4] = [&g, &g.to_frozen(), &d, &d.to_frozen()];
        for graph in forms {
            prop_assert_eq!(graph.kernel_with(&options).unwrap(), graph.kernel());
            for &b in &beacons {
                // b is an inner vertex of the line
                prop_assert!(!graph.is_in_kernel(b)); // s keeps it out, as intended
                prop_assert!(!graph.is_in_kernel_with(b, &options).unwrap());
            }
        }
        Ok(())
    });
}

/// The point at `x` on the x axis and `height` on the y axis, 0 on the others.
fn above(dimension: usize, x: i128, height: i128) -> Vec<i128> {
    let mut point = vec![0; dimension];
    point[0] = x;
    point[1] = height;
    point
}

/// The Large recipe with a path through its first 1,100 vertices: that component's candidates
/// usually fail early. The rest of the graph is usually apart from it. Its directed copy has up to
/// a third of its arcs removed: with none removed, every vertex of the path's component is a
/// candidate; with some removed, the candidates are those every vertex reaches, often none.
#[test]
fn the_kernels_in_parallel_are_the_sequential_kernels_on_random_graphs() {
    let graphs = (2..=3_usize).prop_flat_map(large);
    let beacons = prop::array::uniform2(0..1100_u32);
    let strategy = (graphs, any::<u64>(), 0..=3_u32, beacons);
    check_cases(CASES, strategy, |(mut g, seed, removed_tenths, beacons)| {
        for v in 1..1100 {
            let _ = g.add_edge(v - 1, v); // an edge already there is skipped
        }
        let d = without_some_arcs(g.to_directed(), seed, f64::from(removed_tenths) / 10.0);
        let options = ParallelOptions::threads(4);
        let forms: [&dyn AttractionGraph; 4] = [&g, &g.to_frozen(), &d, &d.to_frozen()];
        for graph in forms {
            check_same_kernels(graph, &beacons, &options)?;
        }
        Ok(())
    });
}

/// Trees on king's grids, where trees are large and their levels wide. The center of an exact 2D
/// grid attracts all of it, with levels of more than 256 vertices, so the parallel phase runs. A
/// jittered grid adds dead points and uneven trees.
#[test]
fn the_trees_in_parallel_are_the_sequential_trees() {
    let jitter = prop::option::of(any::<u64>());
    let strategy = (dimension_and_side(), jitter, any::<u32>(), any::<u32>());
    check_cases(
        CASES,
        strategy,
        |((dimension, side), jitter, pick, other_pick)| {
            let (g, center) = kings_grid(dimension, side, jitter);
            let n = g.vertex_count();
            if dimension == 2 && jitter.is_none() {
                let tree = g.attraction_beacon_tree(center);
                prop_assert_eq!(tree.len(), n as usize);
                prop_assert!(widest_level(&tree) >= 256); // the parallel phase runs, as intended
            }
            let options = ParallelOptions::threads(4);
            let (beacon, vertex) = (pick % n, other_pick % n);
            for graph in [&g as &dyn AttractionGraph, &g.to_frozen()] {
                check_same_trees(graph, center, beacon, vertex, &options)?;
            }
            Ok(())
        },
    );
}

/// The same grids as directed graphs, with up to a third of their arcs removed. With none removed,
/// the exact 2D grid's center tree is the undirected one, wide levels included, so the parallel
/// phase runs over the in-neighbors, which a directed graph keeps apart.
#[test]
fn the_trees_in_parallel_are_the_sequential_trees_when_directed() {
    let jitter = prop::option::of(any::<u64>());
    let picks = (any::<u32>(), any::<u32>());
    let strategy = (dimension_and_side(), jitter, any::<u64>(), 0..=3_u32, picks);
    check_cases(
        CASES,
        strategy,
        |((dimension, side), jitter, seed, removed_tenths, picks)| {
            let (g, center) = kings_grid(dimension, side, jitter);
            let d = without_some_arcs(g.to_directed(), seed, f64::from(removed_tenths) / 10.0);
            if dimension == 2 && jitter.is_none() && removed_tenths == 0 {
                prop_assert!(widest_level(&d.attraction_beacon_tree(center)) >= 256); // as intended
            }
            let options = ParallelOptions::threads(4);
            let n = d.vertex_count();
            let (beacon, vertex) = (picks.0 % n, picks.1 % n);
            for graph in [&d as &dyn AttractionGraph, &d.to_frozen()] {
                check_same_trees(graph, center, beacon, vertex, &options)?;
            }
            Ok(())
        },
    );
}

/// Each query is sequential; the threads are the callers', 8 of them sharing one copy. The
/// directed copy too: the reverse search reads its in-neighbors. What varies here is the threads,
/// not the graph, so 8 graphs, as C#'s.
#[test]
fn a_frozen_copy_queried_from_many_threads_gives_every_query_its_result_alone() {
    let graphs = (2..=3_usize).prop_flat_map(large);
    let beacons = prop::array::uniform8(0..1100_u32);
    check_cases(8, (graphs, beacons), |(g, beacons)| {
        check_many_threads(&g.to_frozen(), &beacons)?;
        check_many_threads(&g.to_directed().to_frozen(), &beacons)
    });
}

/// Random geometric graphs of 100 to 250 vertices at average degree 2 to 6, and their directed
/// copies with up to a third of their arcs removed. At low degree a graph has many components,
/// covered in parallel; at higher degree its largest components usually have more than 64
/// vertices and no kernel vertex, so their attracted sets are computed in parallel too, nested in
/// the loop over components. With a thread limit, which the nested loops share, and without one.
/// Each minimum cover computes a beacon tree per vertex, so 5 graphs, as C#'s.
#[test]
fn the_minimum_cover_in_parallel_is_the_sequential_cover() {
    let strategy = (
        2..=3_usize,
        100..=250_usize,
        2..=6_usize,
        any::<u64>(),
        0..=3_u32,
    );
    check_cases(
        5,
        strategy,
        |(dimension, n, degree, seed, removed_tenths)| {
            let g = random_geometric(dimension, n, degree, seed);
            let d = without_some_arcs(g.to_directed(), seed, f64::from(removed_tenths) / 10.0);
            let forms: [&dyn AttractionGraph; 4] = [&g, &g.to_frozen(), &d, &d.to_frozen()];
            for graph in forms {
                let cover = graph.minimum_cover(None);
                for options in [ParallelOptions::threads(4), ParallelOptions::default()] {
                    prop_assert_eq!(
                        graph.minimum_cover_with(None, &options).unwrap(),
                        cover.clone()
                    );
                }
            }
            Ok(())
        },
    );
}

/// Random geometric graphs of 300 to 1,500 vertices at average degree 3 to 10, and their directed
/// copies with up to a third of their arcs removed. At low degree a graph has many components,
/// covered in parallel; at higher degree a few large ones take many rounds, each computing its
/// trees in parallel, nested in the loop over components. With a thread limit, which the nested
/// loops share, and without one. 10 graphs, as C#'s.
#[test]
fn the_greedy_cover_in_parallel_is_the_sequential_cover() {
    let strategy = (
        2..=3_usize,
        300..=1500_usize,
        3..=10_usize,
        any::<u64>(),
        0..=3_u32,
    );
    check_cases(
        10,
        strategy,
        |(dimension, n, degree, seed, removed_tenths)| {
            let g = random_geometric(dimension, n, degree, seed);
            let d = without_some_arcs(g.to_directed(), seed, f64::from(removed_tenths) / 10.0);
            let forms: [&dyn AttractionGraph; 4] = [&g, &g.to_frozen(), &d, &d.to_frozen()];
            for graph in forms {
                let cover = graph.greedy_cover(None);
                for options in [ParallelOptions::threads(4), ParallelOptions::default()] {
                    prop_assert_eq!(
                        graph.greedy_cover_with(None, &options).unwrap(),
                        cover.clone()
                    );
                }
            }
            Ok(())
        },
    );
}
