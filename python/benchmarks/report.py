"""The Python numbers of docs/PERFORMANCE.md: what a user's calls cost on the shared scenarios
(scenarios/README.md), up to about a million vertices, on the same rows as the C# report
(dotnet/benchmarks/BeaconAttraction.Benchmarks/Report/PerformanceReport.cs). Prints markdown
tables. Python runs on one thread, so there is one time per call.

The scenarios must be generated first, from the repository root: ``python3
tools/scenarios/build.py``. Then, from ``python/``::

    uv run python benchmarks/report.py                  # every table
    uv run python benchmarks/report.py king-grid-2k     # some scenarios

Each time is the median of several runs after a warm-up (``scenarios.median_time``): five
runs, or three on the graphs of a million vertices, and more for the calls that take
microseconds, stopped once the runs add up to ten seconds. Building a graph is timed once.
"""

import platform
import sys
import time
from collections.abc import Callable
from functools import partial

from scenarios import build, load, median_time, text

from beacon_attraction import DirectedGeometricGraph, GeometricGraph, NeighborIndexKind

LARGE = [
    "king-grid-90k",
    "random-geometric-2d-100k",
    "random-geometric-3d-50k",
    "grid-3d-64k",
    "directed-random-geometric-2d-100k",
    "king-grid-1m",
    "random-geometric-2d-1m",
    "grid-3d-216k",
    "directed-random-geometric-2d-1m",
]
"""The scenarios of the main table: about 100,000 vertices and up."""

SMALL = ["line-2k", "king-grid-2k", "random-geometric-2d-2k", "directed-random-geometric-2d-2k"]
"""The scenarios of the kernel table: about 2,000 vertices (a kernel costs up to V² steps)."""

SEARCH_LIMIT = 10.0
"""Seconds for the minimum cover's search, which can take far longer on a graph without a
kernel vertex."""


def link_count(graph: GeometricGraph | DirectedGeometricGraph) -> int:
    if isinstance(graph, GeometricGraph):
        return graph.edge_count
    return graph.arc_count


def large_row(name: str) -> None:
    scenario = load(name)
    mutable = build(scenario)
    runs = 3 if mutable.vertex_count >= 500_000 else 5
    b, target = scenario["beacons"][0], scenario["beacons"][1]

    build_time = median_time(partial(build, scenario, validate=True), runs=1)
    to_frozen = median_time(mutable.to_frozen, runs)
    frozen = mutable.to_frozen()
    forest = median_time(partial(frozen.attraction_forest, b), runs)
    tree = median_time(partial(frozen.attraction_beacon_tree, b), runs)
    tree_size = len(frozen.attraction_beacon_tree(b))
    path = median_time(partial(frozen.attraction_path, b, target), runs * 20)
    in_kernel = median_time(partial(frozen.is_in_kernel, b), runs * 20)
    mutable_forest = median_time(partial(mutable.attraction_forest, b), min(runs, 3))
    print(
        f"| `{name}` | {mutable.vertex_count:,} | {link_count(mutable):,} | {text(build_time)} | "
        f"{text(to_frozen)} | {text(forest)} | {text(tree)} | {tree_size:,} | {text(path)} | "
        f"{text(in_kernel)} | {text(mutable_forest)} |",
        flush=True,
    )


def small_row(name: str) -> None:
    scenario = load(name)
    mutable = build(scenario)
    frozen = mutable.to_frozen()
    kernel = median_time(frozen.kernel, runs=5)
    in_kernel = median_time(partial(frozen.is_in_kernel, scenario["beacons"][0]), runs=50)
    precompute = partial(mutable.to_frozen, index=NeighborIndexKind.PRECOMPUTED)
    precomputing, precomputed = timed(precompute)  # tens of seconds: one run
    lookup_kernel = median_time(precomputed.kernel, runs=5)
    print(
        f"| `{name}` | {mutable.vertex_count:,} | {link_count(mutable):,} | {text(kernel)} | "
        f"{len(frozen.kernel()):,} | {text(in_kernel)} | {text(precomputing)} | "
        f"{text(lookup_kernel)} |",
        flush=True,
    )


def cover_row(name: str, minimum: bool) -> None:
    """The covers of one scenario: the minimum cover only on the small scenarios (it computes a
    beacon tree per vertex), with its search stopped at ``SEARCH_LIMIT``, and the greedy cover
    on all."""
    mutable = build(load(name))
    frozen = mutable.to_frozen()
    runs = 1 if mutable.vertex_count >= 500_000 else 3
    minimum_columns = "— | —"
    if minimum:
        exact = median_time(partial(frozen.minimum_cover, SEARCH_LIMIT), runs)
        cover = frozen.minimum_cover(SEARCH_LIMIT)
        size = f"{len(cover):,}"
        if not cover.is_optimal:
            size += f" (≥ {cover.lower_bound:,})"  # the search stopped at the limit
        minimum_columns = f"{text(exact)} | {size}"

    if runs == 1:
        greedy, greedy_cover = timed(frozen.greedy_cover)  # half an hour: no second call
    else:
        greedy, greedy_cover = median_time(frozen.greedy_cover, runs), frozen.greedy_cover()
    print(
        f"| `{name}` | {mutable.vertex_count:,} | {link_count(mutable):,} | {minimum_columns} | "
        f"{text(greedy)} | {len(greedy_cover):,} |",
        flush=True,
    )


def timed[T](call: Callable[[], T]) -> tuple[float, T]:
    """The time of one call, and its result."""
    start = time.perf_counter()
    result = call()
    return time.perf_counter() - start, result


def chosen(names: list[str], only: list[str]) -> list[str]:
    return [n for n in names if not only or n in only]


def main(only: list[str]) -> None:
    print(f"{platform.platform()}, {platform.machine()}, Python {platform.python_version()}")
    print()
    print(
        "| Scenario | Vertices | Links | Build, validated | to_frozen | Forest | Beacon tree | "
        "Tree size | Path | is_in_kernel | Forest, mutable |"
    )
    print("|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|")
    for name in chosen(LARGE, only):
        large_row(name)

    print()
    print(
        "| Scenario | Vertices | Links | kernel | Kernel size | is_in_kernel | "
        "Precomputed: to_frozen | Precomputed: kernel |"
    )
    print("|---|--:|--:|--:|--:|--:|--:|--:|")
    for name in chosen(SMALL, only):
        small_row(name)

    print()
    print("| Scenario | Vertices | Links | minimum_cover | Minimum | greedy_cover | Greedy |")
    print("|---|--:|--:|--:|--:|--:|--:|")
    for name in chosen(SMALL + LARGE, only):
        cover_row(name, minimum=name in SMALL)


if __name__ == "__main__":
    main(sys.argv[1:])
