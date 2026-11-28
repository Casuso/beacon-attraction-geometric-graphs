"""One steepest step from a vertex of a given degree, by each neighbor index against the linear
scan: the measurement behind each index's scan out-degree and the k-d tree's leaf size (MODEL.md
§7). The C# counterpart is ``NeighborSearchBenchmarks`` (docs/CSHARP-API.md, "Neighbor indexes").

Vertex 0 is at the origin with ``degree`` neighbors in random directions, and 256 beacons lie in
random directions too. The index is forced to search (scan out-degree 0), and both sides see the
same frozen graph. Run from ``python/``::

    uv run python benchmarks/neighbor_search.py             # both indexes
    uv run python benchmarks/neighbor_search.py circular    # or: kd-tree
"""

import random
import sys
import time
from contextlib import suppress

from beacon_attraction import GeometricGraph, GraphValidationError
from beacon_attraction._graph.frozen import freeze
from beacon_attraction._indexes.linear import LinearIndex
from beacon_attraction._indexes.search import NeighborIndex

BEACONS = 256
REPEATS = 7

CIRCULAR_DEGREES = [1, 2, 3, 4, 5, 6, 8, 12, 16, 24, 32, 64]
KD_DIMENSIONS = [3, 4, 5, 6]
KD_DEGREES = [8, 12, 16, 20, 24, 32, 48, 64, 96, 128]
LEAF_SIZES = [1, 2, 4, 8, 16]


def hub(dimension: int, degree: int, seed: int) -> GeometricGraph:
    """Vertex 0 at the origin, its neighbors 1 to ``degree``, then the beacons."""
    generator = random.Random(seed)

    def point(radius: int) -> list[int]:
        return [generator.randint(-radius, radius) for _ in range(dimension)]

    g = GeometricGraph(dimension, 0)
    g.add_vertex(*[0] * dimension)
    while g.vertex_count <= degree:
        with suppress(GraphValidationError):
            v = g.add_vertex(*point(1_000))
            g.add_edge(0, v)  # a new vertex: the edge is new
    while g.vertex_count <= degree + BEACONS:
        with suppress(GraphValidationError):
            g.add_vertex(*point(100_000))
    return g


def time_steps(index: NeighborIndex, beacons: range) -> float:
    """The best time over the repeats of one step from vertex 0 toward every beacon, per step."""
    searches = [index.search(b) for b in beacons]
    best = float("inf")
    for _ in range(REPEATS):
        start = time.perf_counter()
        for search in searches:
            search.steepest(0)
        best = min(best, time.perf_counter() - start)
    return best / len(searches)


def compare_circular() -> None:
    print("2D circular: time per step, and the index's time over the linear scan's")
    print("| Degree | Linear scan | Index | Ratio |")
    print("|--:|--:|--:|--:|")
    for degree in CIRCULAR_DEGREES:
        view = freeze(hub(2, degree, seed=degree)._view, scan_out_degree=0)
        beacons = range(degree + 1, view.vertex_count)
        linear = time_steps(LinearIndex(view), beacons)
        index = time_steps(view.index, beacons)
        print(f"| {degree} | {linear * 1e6:.2f} µs | {index * 1e6:.2f} µs | {index / linear:.2f} |")
    print()


def compare_kd_tree(dimension: int) -> None:
    print(f"{dimension}D cone k-d tree: its time over the linear scan's, by leaf size")
    print("| Degree | Linear scan | " + " | ".join(f"Leaf {size}" for size in LEAF_SIZES) + " |")
    print("|--:|--:|" + "--:|" * len(LEAF_SIZES))
    for degree in KD_DEGREES:
        source = hub(dimension, degree, seed=degree)
        beacons = range(degree + 1, source.vertex_count)
        linear = time_steps(LinearIndex(freeze(source._view)), beacons)
        ratios = []
        for leaf_size in LEAF_SIZES:
            view = freeze(source._view, scan_out_degree=0, leaf_size=leaf_size)
            ratios.append(time_steps(view.index, beacons) / linear)
        cells = " | ".join(f"{ratio:.2f}" for ratio in ratios)
        print(f"| {degree} | {linear * 1e6:.2f} µs | {cells} |", flush=True)
    print()


if __name__ == "__main__":
    chosen = sys.argv[1:] or ["circular", "kd-tree"]
    if "circular" in chosen:
        compare_circular()
    if "kd-tree" in chosen:
        for dimension in KD_DIMENSIONS:
            compare_kd_tree(dimension)
