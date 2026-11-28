"""Queries on the shared benchmark scenarios (scenarios/README.md), on the frozen copy with its own
neighbor index (the circular order in 2D, the cone k-d tree in 3D) and with the linear scan.
Every index gives the same results, so the timings compare their costs alone. The costs of the
calls themselves, in C# and in Python (benchmarks/report.py), are in docs/PERFORMANCE.md.

The scenarios must be generated first, from the repository root: ``python3
tools/scenarios/build.py``. Then, from ``python/``::

    uv run python benchmarks/scenarios.py                   # every scenario of the report
    uv run python benchmarks/scenarios.py king-grid-2k      # some of them

Each time is the median of several runs after a warm-up. The graphs are built without
validation, which the catalog's graphs do not need (scenarios/README.md).
"""

import hashlib
import json
import statistics
import sys
import time
from collections.abc import Callable
from functools import partial
from pathlib import Path
from typing import Any

from beacon_attraction import AttractionGraph, DirectedGeometricGraph, GeometricGraph
from beacon_attraction._indexes.circular import CircularIndex, in_angular_order
from beacon_attraction._indexes.kd_tree import (
    KDTreeIndex,
    arrange_all,
    default_leaf_size,
    default_scan_out_degree,
)
from beacon_attraction._indexes.linear import LinearIndex
from beacon_attraction._indexes.search import NeighborIndex

SCENARIOS = Path(__file__).resolve().parents[2] / "scenarios"

QUERY_SCENARIOS = [
    "king-grid-90k",
    "random-geometric-2d-100k",
    "random-geometric-2d-sparse-100k",
    "cycle-100k",
    "directed-king-grid-90k",
    "directed-random-geometric-2d-100k",
    "random-geometric-3d-50k",
    "grid-3d-64k",
]
"""The scenarios of about 100,000 vertices: forests and beacon trees."""

COVER_SCENARIOS = ["random-geometric-3d-50k", "grid-3d-64k"]
"""The 3D scenarios, for greedy covers: no 3D scenario is small enough for kernels."""

KERNEL_SCENARIOS = [
    "line-2k",
    "king-grid-2k",
    "random-geometric-2d-2k",
    "directed-random-geometric-2d-2k",
]
"""The scenarios of about 2,000 vertices: also kernels and greedy covers, which cost up to V²
steps."""

INDEX_NAMES = {LinearIndex: "linear", CircularIndex: "circular", KDTreeIndex: "k-d tree"}


def indexes(frozen: AttractionGraph) -> dict[str, NeighborIndex]:
    """The indexes the frozen copy can search with: the linear scan, and its own."""
    own = frozen._view.index
    return {"linear": LinearIndex(frozen._view), INDEX_NAMES[type(own)]: own}


def load(name: str) -> dict[str, Any]:
    """A scenario, checked against the catalog's checksum."""
    catalog = json.loads((SCENARIOS / "catalog.json").read_text())
    entry = next(s for s in catalog["scenarios"] if s["name"] == name)
    data = (SCENARIOS / "graphs" / f"{name}.json").read_bytes()
    if hashlib.sha256(data).hexdigest() != entry["sha256"]:
        raise ValueError(f"{name}: the file does not match the catalog; regenerate it.")
    scenario: dict[str, Any] = json.loads(data)
    return scenario


def build(
    scenario: dict[str, Any], validate: bool = False
) -> GeometricGraph | DirectedGeometricGraph:
    """The scenario's graph: every vertex, then every link, without validation unless asked.
    The vertices go first: a vertex added before any link has no segment to be checked
    against."""
    spec = scenario["graph"]
    dimension = len(spec["vertices"][0])
    if "arcs" in spec:
        d = DirectedGeometricGraph(dimension, spec["decimals"], validate=validate)
        for coordinates in spec["vertices"]:
            d.add_vertex(*coordinates)
        for u, v in spec["arcs"]:
            d.add_arc(u, v)
        return d
    g = GeometricGraph(dimension, spec["decimals"], validate=validate)
    for coordinates in spec["vertices"]:
        g.add_vertex(*coordinates)
    for u, v in spec["edges"]:
        g.add_edge(u, v)
    return g


BUDGET = 10.0
"""Seconds of runs after which a measurement stops, with at least one run."""


def median_time(call: Callable[[], object], runs: int) -> float:
    """The median time of up to ``runs`` calls, after one call to warm up. A call of a second or
    more needs no warm-up, so it counts as a run, and the runs stop once they add up to
    ``BUDGET``: a kernel of half a minute runs once."""
    times = []
    warm_up = _time(call)
    if warm_up >= 1:
        times.append(warm_up)
    while len(times) < runs and sum(times) < BUDGET:
        times.append(_time(call))
    return statistics.median(times)


def _time(call: Callable[[], object]) -> float:
    start = time.perf_counter()
    call()
    return time.perf_counter() - start


def text(seconds: float) -> str:
    """A time as the C# report writes it, so the two read alike in docs/PERFORMANCE.md."""
    milliseconds = seconds * 1e3
    if milliseconds < 0.01:
        return f"{seconds * 1e6:.1f} µs"
    if milliseconds < 1:
        return f"{seconds * 1e6:.0f} µs"
    if milliseconds < 100:
        return f"{milliseconds:.1f} ms"
    if milliseconds < 1000:
        return f"{milliseconds:.0f} ms"
    return f"{seconds:,.2f} s"


def with_index(graph: AttractionGraph, index: NeighborIndex) -> AttractionGraph:
    """The frozen ``graph``, now searching with ``index``: it gives the same results."""
    graph._view.index = index
    return graph


def arrangement_time(graph: AttractionGraph, runs: int) -> float:
    """What the frozen copy's index adds to freezing: every vertex's out-neighbors arranged in the
    order it searches, sorted in angular order in 2D, as cone k-d trees from 3D."""
    view = graph._view
    dimension = view.dimension

    def arrange() -> None:
        if dimension == 2:
            for u, neighbors in enumerate(view.out_neighbors):
                in_angular_order(view.coordinates, u, neighbors)
        else:
            arrange_all(view, default_scan_out_degree(dimension), default_leaf_size(dimension))

    return median_time(arrange, runs)


def queries(names: list[str]) -> None:
    print("| Scenario | Index | Forest | Beacon tree | Tree size | Path | is_in_kernel |")
    print("|---|---|--:|--:|--:|--:|--:|")
    for name in names:
        scenario = load(name)
        graph = build(scenario)
        frozen = graph.to_frozen()
        b = scenario["beacons"][0]
        far = max(range(graph.vertex_count), key=lambda v: abs(v - b))
        size = len(frozen.attraction_beacon_tree(b))
        for index_name, index in indexes(frozen).items():
            f = with_index(frozen, index)
            forest = median_time(partial(f.attraction_forest, b), runs=3)
            tree = median_time(partial(f.attraction_beacon_tree, b), runs=3)
            path = median_time(partial(f.attraction_path, b, far), runs=20)
            in_kernel = median_time(partial(f.is_in_kernel, b), runs=3)
            print(
                f"| `{name}` | {index_name} | {text(forest)} | {text(tree)} | {size:,} | "
                f"{text(path)} | {text(in_kernel)} |"
            )
    print()


def freezing(names: list[str]) -> None:
    print("| Scenario | Vertices | Links | to_frozen | Of which the arrangement |")
    print("|---|--:|--:|--:|--:|")
    for name in names:
        graph = build(load(name))
        links = graph.edge_count if isinstance(graph, GeometricGraph) else graph.arc_count
        freeze = median_time(graph.to_frozen, runs=3)
        arrangement = arrangement_time(graph, runs=3)
        print(
            f"| `{name}` | {graph.vertex_count:,} | {links:,} | {text(freeze)} | "
            f"{text(arrangement)} |"
        )
    print()


def kernels_and_covers(names: list[str]) -> None:
    print("| Scenario | Index | Kernel | Kernel size | Greedy cover | Beacons |")
    print("|---|---|--:|--:|--:|--:|")
    for name in names:
        graph = build(load(name))
        frozen = graph.to_frozen()
        for index_name, index in indexes(frozen).items():
            f = with_index(frozen, index)
            kernel = median_time(f.kernel, runs=3)
            cover = median_time(f.greedy_cover, runs=3)
            print(
                f"| `{name}` | {index_name} | {text(kernel)} | {len(f.kernel()):,} | "
                f"{text(cover)} | {len(f.greedy_cover())} |"
            )
    print()


def covers(names: list[str]) -> None:
    print("| Scenario | Index | Greedy cover | Beacons |")
    print("|---|---|--:|--:|")
    for name in names:
        frozen = build(load(name)).to_frozen()
        for index_name, index in indexes(frozen).items():
            f = with_index(frozen, index)
            cover = median_time(f.greedy_cover, runs=3)
            print(f"| `{name}` | {index_name} | {text(cover)} | {len(f.greedy_cover())} |")
    print()


if __name__ == "__main__":
    chosen = sys.argv[1:]
    query_names = [n for n in QUERY_SCENARIOS if not chosen or n in chosen]
    kernel_names = [n for n in KERNEL_SCENARIOS if not chosen or n in chosen]
    cover_names = [n for n in COVER_SCENARIOS if not chosen or n in chosen]
    if query_names:
        freezing(query_names)
        queries(query_names)
    if kernel_names:
        kernels_and_covers(kernel_names)
    if cover_names:
        covers(cover_names)
