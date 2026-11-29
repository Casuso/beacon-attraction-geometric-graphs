//! The Rust numbers of docs/PERFORMANCE.md: what a user's calls cost on the shared scenarios
//! (scenarios/README.md), up to about a million vertices, on the rows and columns of the C# report
//! (dotnet/benchmarks/BeaconAttraction.Benchmarks/Report/PerformanceReport.cs): one thread, then
//! eight. Prints markdown tables.
//!
//! The scenarios must be generated first, from the repository root:
//! `python3 tools/scenarios/build.py`. Then, from `rust/`:
//!
//! ```text
//! cargo bench --bench report                    # every table
//! cargo bench --bench report -- king-grid-2k    # some scenarios
//! ```
//!
//! Each time is the median of several runs after a warm-up, measured with a stopwatch, as C#'s:
//! five runs, or three on the graphs of a million vertices, and more for the calls that take
//! microseconds. A call of a second or more is its own warm-up. Building a graph is timed once.

#[allow(dead_code)]
mod common;

use std::time::Duration;

use beacon_attraction::{NeighborIndexKind, ParallelOptions};

use common::scenarios::Scenario;
use common::timing::{grouped, median, text};

/// The scenarios of the main table: about 100,000 vertices and up.
const LARGE: [&str; 9] = [
    "king-grid-90k",
    "random-geometric-2d-100k",
    "random-geometric-3d-50k",
    "grid-3d-64k",
    "directed-random-geometric-2d-100k",
    "king-grid-1m",
    "random-geometric-2d-1m",
    "grid-3d-216k",
    "directed-random-geometric-2d-1m",
];

/// The scenarios of the kernel table: about 2,000 vertices, since a kernel costs up to V² steps.
const SMALL: [&str; 4] = [
    "line-2k",
    "king-grid-2k",
    "random-geometric-2d-2k",
    "directed-random-geometric-2d-2k",
];

/// The minimum cover's time limit: its search can take far longer on a graph without a kernel
/// vertex.
const SEARCH_LIMIT: Duration = Duration::from_secs(10);

const NEVER_CANCELLED: &str = "a query without a token is never cancelled";

fn main() {
    // `cargo bench` passes `--bench`; the other arguments name the scenarios to run.
    let only: Vec<String> = std::env::args()
        .skip(1)
        .filter(|argument| !argument.starts_with("--"))
        .collect();
    let chosen = |name: &str| only.is_empty() || only.iter().any(|chosen| chosen == name);
    let cores = std::thread::available_parallelism().map_or(0, |cores| cores.get());
    println!(
        "{} {}, {cores} logical cores, the bench profile",
        std::env::consts::OS,
        std::env::consts::ARCH
    );

    println!();
    println!(
        "| Scenario | Vertices | Links | Build, validated | to_frozen 1 / 8 threads | Forest 1 / 8 \
         | Beacon tree 1 / 8 | Tree size | Path | is_in_kernel | Forest, mutable |"
    );
    println!("|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|");
    for name in LARGE.into_iter().filter(|name| chosen(name)) {
        large_row(name);
    }

    println!();
    println!(
        "| Scenario | Vertices | Links | kernel 1 / 8 threads | Kernel size | is_in_kernel \
         | Precomputed: to_frozen 8 threads | Precomputed: kernel 1 / 8 |"
    );
    println!("|---|--:|--:|--:|--:|--:|--:|--:|");
    for name in SMALL.into_iter().filter(|name| chosen(name)) {
        small_row(name);
    }

    println!();
    println!(
        "| Scenario | Vertices | Links | minimum_cover 1 / 8 threads | Minimum \
         | greedy_cover 1 / 8 threads | Greedy |"
    );
    println!("|---|--:|--:|--:|--:|--:|--:|");
    for name in SMALL.into_iter().chain(LARGE).filter(|name| chosen(name)) {
        cover_row(name, SMALL.contains(&name));
    }
}

/// Building, freezing and the queries of one scenario of about 100,000 vertices or more.
fn large_row(name: &str) {
    let scenario = Scenario::load(name);
    let runs = if scenario.vertex_count() >= 500_000 {
        3
    } else {
        5
    };
    let (beacon, target) = (scenario.beacons[0], scenario.beacons[1]);
    let eight = ParallelOptions::threads(8);

    let (build, _) = median(1, || scenario.build(true));
    let mutable = scenario.build(false);
    let (freeze, _) = median(runs, || mutable.freeze(None));
    let (freeze_eight, frozen) = median(runs, || mutable.freeze(Some(&eight)));
    let (forest, _) = median(runs, || frozen.attraction_forest(beacon));
    let (forest_eight, _) = median(runs, || {
        frozen
            .attraction_forest_with(beacon, &eight)
            .expect(NEVER_CANCELLED)
    });
    let (tree, beacon_tree) = median(runs, || frozen.attraction_beacon_tree(beacon));
    let (tree_eight, _) = median(runs, || {
        frozen
            .attraction_beacon_tree_with(beacon, &eight)
            .expect(NEVER_CANCELLED)
    });
    let (path, _) = median(runs * 20, || frozen.attraction_path(beacon, target));
    let (in_kernel, _) = median(runs * 20, || frozen.is_in_kernel(beacon));
    let (mutable_forest, _) = median(runs.min(3), || mutable.graph().attraction_forest(beacon));
    println!(
        "| `{name}` | {} | {} | {} | {} / {} | {} / {} | {} / {} | {} | {} | {} | {} |",
        grouped(scenario.vertex_count()),
        grouped(scenario.links.len()),
        text(build),
        text(freeze),
        text(freeze_eight),
        text(forest),
        text(forest_eight),
        text(tree),
        text(tree_eight),
        grouped(beacon_tree.len()),
        text(path),
        text(in_kernel),
        text(mutable_forest),
    );
}

/// The kernel queries of one scenario of about 2,000 vertices, and the precomputed copy's.
fn small_row(name: &str) {
    let scenario = Scenario::load(name);
    let eight = ParallelOptions::threads(8);
    let mutable = scenario.build(false);
    let frozen = mutable.freeze(Some(&eight));
    let (kernel, members) = median(5, || frozen.kernel());
    let (kernel_eight, _) = median(5, || frozen.kernel_with(&eight).expect(NEVER_CANCELLED));
    let (in_kernel, _) = median(50, || frozen.is_in_kernel(scenario.beacons[0]));
    let (precomputing, precomputed) = median(3, || {
        mutable.freeze_with(NeighborIndexKind::Precomputed, &eight)
    });
    let (lookup_kernel, _) = median(5, || precomputed.kernel());
    let (lookup_kernel_eight, _) = median(5, || {
        precomputed.kernel_with(&eight).expect(NEVER_CANCELLED)
    });
    println!(
        "| `{name}` | {} | {} | {} / {} | {} | {} | {} | {} / {} |",
        grouped(scenario.vertex_count()),
        grouped(scenario.links.len()),
        text(kernel),
        text(kernel_eight),
        grouped(members.len()),
        text(in_kernel),
        text(precomputing),
        text(lookup_kernel),
        text(lookup_kernel_eight),
    );
}

/// The covers of one scenario: the minimum cover only on the small scenarios (it computes a
/// beacon tree per vertex), with its search stopped at [`SEARCH_LIMIT`], and the greedy cover on
/// all. A call on the large scenarios takes seconds, so they get fewer runs.
fn cover_row(name: &str, minimum: bool) {
    let scenario = Scenario::load(name);
    let eight = ParallelOptions::threads(8);
    let frozen = scenario.build(false).freeze(Some(&eight));
    let runs = if scenario.vertex_count() >= 500_000 {
        1
    } else {
        3
    };
    let mut minimum_columns = "— | —".to_string();
    if minimum {
        let (exact, _) = median(runs, || frozen.minimum_cover(Some(SEARCH_LIMIT)));
        let (exact_eight, cover) = median(runs, || {
            frozen
                .minimum_cover_with(Some(SEARCH_LIMIT), &eight)
                .expect(NEVER_CANCELLED)
        });
        let mut size = grouped(cover.len());
        if !cover.is_optimal() {
            size += &format!(" (≥ {})", grouped(cover.lower_bound())); // the search stopped at the limit
        }
        minimum_columns = format!("{} / {} | {size}", text(exact), text(exact_eight));
    }
    let (greedy, _) = median(runs, || frozen.greedy_cover(None));
    let (greedy_eight, greedy_cover) = median(runs, || {
        frozen
            .greedy_cover_with(None, &eight)
            .expect(NEVER_CANCELLED)
    });
    println!(
        "| `{name}` | {} | {} | {minimum_columns} | {} / {} | {} |",
        grouped(scenario.vertex_count()),
        grouped(scenario.links.len()),
        text(greedy),
        text(greedy_eight),
        grouped(greedy_cover.len()),
    );
}
