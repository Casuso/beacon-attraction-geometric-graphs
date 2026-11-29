//! One steepest step from a vertex of a given degree, by each neighbor index against the linear
//! scan, in `i128` and in the big integer: the measurement behind each index's scan out-degree and
//! the cone k-d tree's leaf size (MODEL.md §7; docs/RUST-API.md, "Neighbor indexes"). C#'s
//! `NeighborSearchBenchmarks` and Python's `benchmarks/neighbor_search.py` measure the same.
//!
//! Vertex 0 is at the origin, joined to `degree` neighbors in random directions, and 256 beacons lie
//! farther out, in random directions too. The index is forced to search (scan out-degree 0), and the
//! linear scan steps on the same frozen copy, so their times compare directly. The big-integer
//! graphs have the same directions, scaled just past the `i128` bound (MODEL.md §8.2): coordinate
//! differences of about 2^34 in 2D and 2^22 from 3D, as C#'s.
//!
//! Run from `rust/` (about a quarter of an hour; criterion's filter runs some cases only):
//!
//! ```text
//! cargo bench --features bench-internals --bench neighbor_search
//! cargo bench --features bench-internals --bench neighbor_search -- kd-tree-3d
//! ```
//!
//! Criterion prints each case's time. At the end come the tables of docs/RUST-API.md: the index's
//! time over the linear scan's, in `i128` / the big integer (below 1, the index is faster).

#[allow(dead_code)]
mod common;

use std::time::SystemTime;

use beacon_attraction::bench_internals::{Steps, computes_in_big_integers, searching_copy};
use beacon_attraction::{FrozenGeometricGraph, GeometricGraph};
use criterion::{BenchmarkId, Criterion};

use common::estimates::{self, mean};

/// The beacons each case steps toward; a case's time is for one step toward each.
const BEACONS: usize = 256;

/// The two arithmetics, and their names in the cases.
const ARITHMETICS: [(bool, &str); 2] = [(false, "i128"), (true, "big")];

/// The 2D degrees: around the circular order's crossover, then larger.
const CIRCULAR_DEGREES: [usize; 9] = [2, 3, 4, 5, 6, 8, 12, 16, 32];

/// From 3D, the degrees around the cone k-d tree's crossover, C#'s and a few below them, where
/// Rust's crossovers are; then two large ones, where only the leaf sizes are compared, since the
/// scan is far slower there.
const KD_DEGREES: [(usize, &[usize]); 4] = [
    (3, &[6, 7, 8, 10, 12, 14, 16, 24]),
    (4, &[12, 14, 16, 20, 24, 28, 32, 40]),
    (5, &[20, 24, 28, 32, 40, 48, 56, 64]),
    (6, &[36, 40, 44, 48, 56, 64, 80, 96]),
];
const LARGE_DEGREES: [usize; 2] = [256, 1024];
const LEAF_SIZES: [usize; 4] = [2, 4, 8, 16];

/// A small random generator: SplitMix64, as the greedy cover's.
struct Random(u64);

impl Random {
    fn next_u64(&mut self) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.0;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        z ^ (z >> 31)
    }

    /// A nonzero integer point, uniform in the ball of `radius` (so its direction is uniform).
    fn point(&mut self, dimension: usize, radius: i64) -> Vec<i64> {
        loop {
            let side = 2 * radius as u64 + 1;
            let point: Vec<i64> = (0..dimension)
                .map(|_| (self.next_u64() % side) as i64 - radius)
                .collect();
            let squared_length: i64 = point.iter().map(|x| x * x).sum();
            if squared_length > 0 && squared_length <= radius * radius {
                return point;
            }
        }
    }
}

/// The hub graph: vertex 0 at the origin, joined to `degree` neighbors in the ball of radius
/// 1,000, then the beacons, isolated, in the ball of radius 4,000. With `big`, every coordinate is
/// scaled just past the `i128` bound. Built without validation, as C#'s: random directions put no
/// vertex inside an edge, but for a negligible chance.
fn hub(dimension: usize, degree: usize, big: bool) -> GeometricGraph {
    let mut random = Random((dimension * 10_007 + degree) as u64);
    let scale: i64 = match (big, dimension) {
        (false, _) => 1,
        (true, 2) => 1 << 21,
        (true, _) => 1 << 9,
    };
    let scaled = |point: Vec<i64>| point.into_iter().map(move |x| x * scale);
    let mut g = GeometricGraph::without_validation(dimension, 0).expect("a dimension of 2 to 6");
    g.add_vertex(vec![0; dimension]).expect("the hub");
    for _ in 0..degree {
        let v = g
            .add_vertex(scaled(random.point(dimension, 1000)))
            .expect("a neighbor");
        g.add_edge(0, v).expect("a new edge");
    }
    for _ in 0..BEACONS {
        g.add_vertex(scaled(random.point(dimension, 4000)))
            .expect("a beacon");
    }
    g
}

/// The beacons of a hub of `degree` neighbors: its last vertices.
fn beacons(degree: usize) -> Vec<u32> {
    (degree as u32 + 1..(degree + 1 + BEACONS) as u32).collect()
}

/// Times one step from the hub toward every beacon, by the index of `copy` and, if
/// `with_linear_scan`, by the linear scan.
fn time_steps(
    criterion: &mut Criterion,
    group: &str,
    index: &str,
    degree: usize,
    copy: &FrozenGeometricGraph,
    with_linear_scan: bool,
) {
    let beacons = beacons(degree);
    let mut group = criterion.benchmark_group(group);
    let mut by_index = Steps::by_index(copy, &beacons);
    group.bench_function(BenchmarkId::new(index, degree), |b| {
        b.iter(|| by_index.step_from(0))
    });
    if with_linear_scan {
        let mut by_scan = Steps::by_linear_scan(copy, &beacons);
        group.bench_function(BenchmarkId::new("linear", degree), |b| {
            b.iter(|| by_scan.step_from(0))
        });
    }
    group.finish();
}

fn group_name(index: &str, dimension: usize, arithmetic: &str) -> String {
    format!("{index}-{dimension}d-{arithmetic}")
}

fn main() {
    let start = SystemTime::now();
    let mut criterion = estimates::criterion();
    for (big, arithmetic) in ARITHMETICS {
        for degree in CIRCULAR_DEGREES {
            let copy = searching_copy(&hub(2, degree, big), None);
            assert_eq!(
                computes_in_big_integers(&copy),
                big,
                "the arithmetic asked for"
            );
            let group = group_name("circular", 2, arithmetic);
            time_steps(&mut criterion, &group, "index", degree, &copy, true);
        }
        for (dimension, degrees) in KD_DEGREES {
            for &degree in degrees.iter().chain(&LARGE_DEGREES) {
                let source = hub(dimension, degree, big);
                let group = group_name("kd-tree", dimension, arithmetic);
                for (i, leaf_size) in LEAF_SIZES.into_iter().enumerate() {
                    let copy = searching_copy(&source, Some(leaf_size));
                    assert_eq!(
                        computes_in_big_integers(&copy),
                        big,
                        "the arithmetic asked for"
                    );
                    // The scan does not read the tree, so it is timed once per degree, on the
                    // first copy; and not at the large degrees, where it is far slower.
                    let with_linear_scan = i == 0 && !LARGE_DEGREES.contains(&degree);
                    let index = format!("leaf-{leaf_size}");
                    time_steps(
                        &mut criterion,
                        &group,
                        &index,
                        degree,
                        &copy,
                        with_linear_scan,
                    );
                }
            }
        }
    }
    criterion.final_summary();

    print_circular_table(start);
    for (dimension, degrees) in KD_DEGREES {
        print_kd_tree_table(dimension, degrees, start);
    }
}

/// `index / linear` in both arithmetics, as `1.16 / 0.85`, for the cells this run measured.
fn ratios(index: &str, dimension: usize, group: &str, degree: usize, start: SystemTime) -> String {
    let cell = |arithmetic: &str| {
        let group = group_name(group, dimension, arithmetic);
        let degree = degree.to_string();
        let index_time = mean(&group, index, &degree, start)?;
        let scan_time = mean(&group, "linear", &degree, start)?;
        Some(format!("{:.2}", index_time / scan_time))
    };
    match (cell("i128"), cell("big")) {
        (Some(narrow), Some(big)) => format!("{narrow} / {big}"),
        (Some(narrow), None) => narrow,
        _ => String::new(),
    }
}

/// The linear scan's time for one step, in `i128` / the big integer.
fn scan_time(group: &str, dimension: usize, degree: usize, start: SystemTime) -> String {
    let cell = |arithmetic: &str| {
        let group = group_name(group, dimension, arithmetic);
        let time = mean(&group, "linear", &degree.to_string(), start)?;
        Some(format!("{:.0} ns", time / BEACONS as f64))
    };
    match (cell("i128"), cell("big")) {
        (Some(narrow), Some(big)) => format!("{narrow} / {big}"),
        (Some(narrow), None) => narrow,
        _ => String::new(),
    }
}

fn print_circular_table(start: SystemTime) {
    println!();
    println!("2D circular order: its time over the linear scan's, i128 / big integer");
    println!();
    println!("| Degree | Linear scan, one step | Circular |");
    println!("|--:|--:|--:|");
    for degree in CIRCULAR_DEGREES {
        let scan = scan_time("circular", 2, degree, start);
        let ratio = ratios("index", 2, "circular", degree, start);
        println!("| {degree} | {scan} | {ratio} |");
    }
}

/// The tree's time over the scan's at each leaf size; at the large degrees, where the scan is not
/// timed, over the time with leaves of 4.
fn print_kd_tree_table(dimension: usize, degrees: &[usize], start: SystemTime) {
    println!();
    println!(
        "{dimension}D cone k-d tree: its time over the linear scan's, i128 / big integer; at {} \
         and {} neighbors, over leaves of 4",
        LARGE_DEGREES[0], LARGE_DEGREES[1]
    );
    println!();
    let leaves: Vec<String> = LEAF_SIZES
        .iter()
        .map(|size| format!("Leaf {size}"))
        .collect();
    println!(
        "| Degree | Linear scan, one step | {} |",
        leaves.join(" | ")
    );
    println!("|--:|--:|{}", "--:|".repeat(LEAF_SIZES.len()));
    for &degree in degrees {
        let cells: Vec<String> = LEAF_SIZES
            .iter()
            .map(|size| ratios(&format!("leaf-{size}"), dimension, "kd-tree", degree, start))
            .collect();
        let scan = scan_time("kd-tree", dimension, degree, start);
        println!("| {degree} | {scan} | {} |", cells.join(" | "));
    }
    for degree in LARGE_DEGREES {
        let cells: Vec<String> = LEAF_SIZES
            .iter()
            .map(|size| over_leaves_of_4(*size, dimension, degree, start))
            .collect();
        println!("| {degree} | — | {} |", cells.join(" | "));
    }
}

/// The tree's time with leaves of `leaf_size` over its time with leaves of 4.
fn over_leaves_of_4(
    leaf_size: usize,
    dimension: usize,
    degree: usize,
    start: SystemTime,
) -> String {
    let cell = |arithmetic: &str| {
        let group = group_name("kd-tree", dimension, arithmetic);
        let degree = degree.to_string();
        let time = mean(&group, &format!("leaf-{leaf_size}"), &degree, start)?;
        let four = mean(&group, "leaf-4", &degree, start)?;
        Some(format!("{:.2}", time / four))
    };
    match (cell("i128"), cell("big")) {
        (Some(narrow), Some(big)) => format!("{narrow} / {big}"),
        (Some(narrow), None) => narrow,
        _ => String::new(),
    }
}
