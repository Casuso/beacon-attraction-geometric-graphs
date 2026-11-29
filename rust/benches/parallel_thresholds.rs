//! The parallel thresholds (docs/RUST-API.md, "Parallelism"), measured as C#'s research notes
//! measured C#'s (docs/research/parallel-benchmarks.md, docs/research/precomputed-index.md), on 8
//! threads against one:
//!
//! 1. **When a parallel loop pays off:** the crate's loop, forced parallel, against the same loop
//!    run sequentially, for 8 to 2,048 items of 1, 8 or 64 steepest steps each: computed steps on
//!    `king-grid-90k`, and lookups on a precomputed copy of `king-grid-2k`.
//! 2. **Where a tree hands off to its parallel phase:** the central beacon's tree, handing off at
//!    the first level of 32 to 1,024 vertices, or never, on `king-grid-90k`, `grid-3d-64k`,
//!    `random-geometric-2d-100k` and `cycle-100k`, and on the precomputed `king-grid-2k`.
//! 3. **How many witnesses `is_in_kernel` tries in order** before the rest go parallel: the central
//!    beacon of `line-2k` and `king-grid-2k`, which passes every witness, and of
//!    `random-geometric-2d-2k`, which fails at the first; with computed and with precomputed steps.
//!
//! The scenarios must be generated first, from the repository root:
//! `python3 tools/scenarios/build.py`. Then, from `rust/` (about ten minutes; criterion's filter
//! runs some cases only):
//!
//! ```text
//! cargo bench --features bench-internals --bench parallel_thresholds
//! cargo bench --features bench-internals --bench parallel_thresholds -- tree
//! ```
//!
//! Criterion prints each case's time; at the end come the tables of docs/RUST-API.md.

#[allow(dead_code)]
mod common;

use std::collections::HashMap;
use std::time::{Duration, SystemTime};

use beacon_attraction::bench_internals::{
    ParallelThresholds, hand_off, loop_of_steps, with_thresholds,
};
use beacon_attraction::{
    AttractionGraph, AttractionTree, FrozenGeometricGraph, NeighborIndexKind, ParallelOptions,
};
use criterion::{BenchmarkId, Criterion};

use common::estimates::{self, mean};
use common::scenarios::{Mutable, Scenario};
use common::timing::{grouped, text};

const ITEMS: [usize; 9] = [8, 16, 32, 64, 128, 256, 512, 1024, 2048];
const STEPS_PER_ITEM: [usize; 3] = [1, 8, 64];

/// The tree's hand-off levels tried; `usize::MAX` never hands off.
const HAND_OFFS: [usize; 7] = [32, 64, 128, 256, 512, 1024, usize::MAX];
const TREE_SCENARIOS: [&str; 4] = [
    "king-grid-90k",
    "grid-3d-64k",
    "random-geometric-2d-100k",
    "cycle-100k",
];

/// The witnesses tried in order; `usize::MAX` tries all in order.
const SEQUENTIAL_WITNESSES: [usize; 8] = [0, 16, 32, 64, 128, 256, 512, usize::MAX];
const WITNESS_SCENARIOS: [&str; 3] = ["line-2k", "king-grid-2k", "random-geometric-2d-2k"];

/// The precomputed scenario: small enough for its `4·V²` bytes of steps.
const PRECOMPUTED_SCENARIO: &str = "king-grid-2k";

/// A scenario's frozen copy, built in parallel with `index`, and its central beacon.
fn frozen(
    name: &str,
    index: NeighborIndexKind,
    eight: &ParallelOptions,
) -> (FrozenGeometricGraph, u32) {
    let scenario = Scenario::load(name);
    let Mutable::Undirected(g) = scenario.build(false) else {
        panic!("{name}: the thresholds are measured on undirected scenarios");
    };
    let copy = g.to_frozen_with(index, eight).expect("never cancelled");
    (copy, scenario.beacons[0])
}

fn label(value: usize) -> String {
    if value == usize::MAX {
        return "never".to_string();
    }
    value.to_string()
}

fn main() {
    let start = SystemTime::now();
    let eight = ParallelOptions::threads(8);
    let mut criterion = estimates::criterion();

    let (grid, grid_center) = frozen("king-grid-90k", NeighborIndexKind::Automatic, &eight);
    time_loops(&mut criterion, "loop-computed", &grid, grid_center, &eight);
    let (precomputed, precomputed_center) =
        frozen(PRECOMPUTED_SCENARIO, NeighborIndexKind::Precomputed, &eight);
    time_loops(
        &mut criterion,
        "loop-precomputed",
        &precomputed,
        precomputed_center,
        &eight,
    );
    drop(grid);

    let mut tree_rows = Vec::new();
    for name in TREE_SCENARIOS {
        let (copy, center) = frozen(name, NeighborIndexKind::Automatic, &eight);
        let group = format!("tree-{name}");
        tree_rows.push(time_trees(
            &mut criterion,
            &group,
            copy,
            center,
            ParallelThresholds::COMPUTED,
            &eight,
        ));
    }
    let group = format!("tree-precomputed-{PRECOMPUTED_SCENARIO}");
    let thresholds = ParallelThresholds::PRECOMPUTED;
    tree_rows.push(time_trees(
        &mut criterion,
        &group,
        precomputed,
        precomputed_center,
        thresholds,
        &eight,
    ));

    let mut witness_groups = Vec::new();
    for name in WITNESS_SCENARIOS {
        for (index, defaults, kind) in [
            (
                NeighborIndexKind::Automatic,
                ParallelThresholds::COMPUTED,
                "computed",
            ),
            (
                NeighborIndexKind::Precomputed,
                ParallelThresholds::PRECOMPUTED,
                "precomputed",
            ),
        ] {
            let (copy, center) = frozen(name, index, &eight);
            let group = format!("witnesses-{kind}-{name}");
            time_witnesses(&mut criterion, &group, copy, center, defaults, &eight);
            witness_groups.push(group);
        }
    }
    criterion.final_summary();

    print_loop_table("loop-computed", "Computed steps (king-grid-90k)", start);
    print_loop_table(
        "loop-precomputed",
        "Lookups (precomputed king-grid-2k)",
        start,
    );
    print_tree_table(&tree_rows, start);
    print_witness_table(&witness_groups, start);
}

/// Part 1: the hand-off to the pool alone, then each loop in the pool, sequential and forced
/// parallel.
fn time_loops(
    criterion: &mut Criterion,
    group: &str,
    copy: &FrozenGeometricGraph,
    beacon: u32,
    eight: &ParallelOptions,
) {
    let mut group = criterion.benchmark_group(group);
    group.bench_function("hand-off", |b| b.iter(|| hand_off(eight)));
    for steps in STEPS_PER_ITEM {
        for items in ITEMS {
            group.bench_function(
                BenchmarkId::new(format!("sequential-{steps}"), items),
                |b| b.iter(|| loop_of_steps(copy, beacon, items, steps, eight, false)),
            );
            group.bench_function(BenchmarkId::new(format!("parallel-{steps}"), items), |b| {
                b.iter(|| loop_of_steps(copy, beacon, items, steps, eight, true))
            });
        }
    }
    group.finish();
}

/// One row of the tree table: the scenario's group, its tree's size and widest level.
struct TreeRow {
    group: String,
    size: usize,
    widest_level: usize,
}

/// Part 2: the beacon tree sequentially, then on 8 threads at each hand-off level.
fn time_trees(
    criterion: &mut Criterion,
    group: &str,
    mut copy: FrozenGeometricGraph,
    beacon: u32,
    defaults: ParallelThresholds,
    eight: &ParallelOptions,
) -> TreeRow {
    let tree = copy.attraction_beacon_tree(beacon);
    let row = TreeRow {
        group: group.to_string(),
        size: tree.len(),
        widest_level: widest_level(&tree),
    };
    let mut timed = criterion.benchmark_group(group);
    timed.sample_size(20);
    timed.bench_function("sequential", |b| {
        b.iter(|| copy.attraction_beacon_tree(beacon))
    });
    for level in HAND_OFFS {
        copy = with_thresholds(
            copy,
            ParallelThresholds {
                tree_level: level,
                ..defaults
            },
        );
        timed.bench_function(BenchmarkId::new("hand-off", label(level)), |b| {
            b.iter(|| copy.attraction_beacon_tree_with(beacon, eight))
        });
    }
    timed.finish();
    row
}

/// Part 3: the kernel test sequentially, then on 8 threads after each number of witnesses in
/// order.
fn time_witnesses(
    criterion: &mut Criterion,
    group: &str,
    mut copy: FrozenGeometricGraph,
    beacon: u32,
    defaults: ParallelThresholds,
    eight: &ParallelOptions,
) {
    let mut timed = criterion.benchmark_group(group);
    timed.bench_function("sequential", |b| b.iter(|| copy.is_in_kernel(beacon)));
    for witnesses in SEQUENTIAL_WITNESSES {
        let thresholds = ParallelThresholds {
            sequential_witnesses: witnesses,
            ..defaults
        };
        copy = with_thresholds(copy, thresholds);
        timed.bench_function(BenchmarkId::new("in-order", label(witnesses)), |b| {
            b.iter(|| copy.is_in_kernel_with(beacon, eight))
        });
    }
    timed.finish();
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

/// A mean as the report writes times, or nothing if this run did not measure it.
fn time_of(group: &str, function: &str, value: &str, start: SystemTime) -> String {
    let Some(nanoseconds) = mean(group, function, value, start) else {
        return String::new();
    };
    text(Duration::from_nanos(nanoseconds as u64))
}

fn print_loop_table(group: &str, title: &str, start: SystemTime) {
    println!();
    println!(
        "{title}: the parallel loop's time over the sequential loop's, both in the pool of 8 \
         threads, by steps per item (the sequential loop's time); the hand-off alone: {}",
        time_of(group, "hand-off", "", start)
    );
    println!();
    println!("| Items | 1 step each | 8 steps each | 64 steps each |");
    println!("|--:|--:|--:|--:|");
    for items in ITEMS {
        let cells: Vec<String> = STEPS_PER_ITEM
            .iter()
            .map(|steps| {
                let value = items.to_string();
                let sequential = mean(group, &format!("sequential-{steps}"), &value, start);
                let parallel = mean(group, &format!("parallel-{steps}"), &value, start);
                match (sequential, parallel) {
                    (Some(sequential), Some(parallel)) => {
                        let one_thread = text(Duration::from_nanos(sequential as u64));
                        format!("{:.2} ({one_thread})", parallel / sequential)
                    }
                    _ => String::new(),
                }
            })
            .collect();
        println!("| {} | {} |", grouped(items), cells.join(" | "));
    }
}

fn print_tree_table(rows: &[TreeRow], start: SystemTime) {
    println!();
    println!("The central beacon's tree: sequential, then on 8 threads by hand-off level");
    println!();
    let levels: Vec<String> = HAND_OFFS.iter().map(|&level| label(level)).collect();
    println!(
        "| Scenario | Tree | Widest level | Sequential | {} |",
        levels.join(" | ")
    );
    println!("|---|--:|--:|--:|{}", "--:|".repeat(levels.len()));
    for row in rows {
        let cells: Vec<String> = levels
            .iter()
            .map(|level| time_of(&row.group, "hand-off", level, start))
            .collect();
        let sequential = time_of(&row.group, "sequential", "", start);
        println!(
            "| `{}` | {} | {} | {sequential} | {} |",
            row.group.trim_start_matches("tree-"),
            grouped(row.size),
            grouped(row.widest_level),
            cells.join(" | ")
        );
    }
}

fn print_witness_table(groups: &[String], start: SystemTime) {
    println!();
    println!(
        "is_in_kernel for the central beacon: sequential, then on 8 threads by witnesses in order"
    );
    println!();
    let counts: Vec<String> = SEQUENTIAL_WITNESSES
        .iter()
        .map(|&count| label(count))
        .collect();
    println!("| Scenario | Sequential | {} |", counts.join(" | "));
    println!("|---|--:|{}", "--:|".repeat(counts.len()));
    for group in groups {
        let cells: Vec<String> = counts
            .iter()
            .map(|count| time_of(group, "in-order", count, start))
            .collect();
        let sequential = time_of(group, "sequential", "", start);
        let name = group.trim_start_matches("witnesses-");
        println!("| `{name}` | {sequential} | {} |", cells.join(" | "));
    }
}
