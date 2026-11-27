"""One steepest step from a vertex of a given degree, by each neighbor index against the linear
scan: the measurement behind each index's scan out-degree (MODEL.md §7). The C# counterpart is
``NeighborSearchBenchmarks`` (docs/API.md, "Neighbor indexes").

Vertex 0 is at the origin with ``degree`` neighbors in random directions, and 256 beacons lie in
random directions too. The index is forced to search (scan out-degree 0), and both sides see the
same frozen graph. Run from ``python/``::

    uv run python benchmarks/neighbor_search.py
"""

import random
import time
from collections.abc import Callable
from contextlib import suppress

from beacon_attraction import GeometricGraph, GraphValidationError
from beacon_attraction._graph.view import GraphView
from beacon_attraction._indexes.circular import CircularIndex
from beacon_attraction._indexes.linear import LinearIndex
from beacon_attraction._indexes.search import NeighborIndex

DEGREES = [1, 2, 3, 4, 5, 6, 8, 12, 16, 24, 32, 64]
BEACONS = 256
REPEATS = 7


def hub(dimension: int, degree: int, seed: int) -> GraphView:
    """The frozen hub graph: vertex 0, its neighbors 1 to ``degree``, then the beacons."""
    generator = random.Random(seed)

    def point(radius: int) -> list[int]:
        return [generator.randint(-radius, radius) for _ in range(dimension)]

    g = GeometricGraph(dimension, 0)
    g.add_vertex(*[0] * dimension)
    while g.vertex_count <= degree:
        with suppress(GraphValidationError):
            v = g.add_vertex(*point(1_000))
            if not g.add_edge(0, v):
                raise AssertionError("A new vertex has no edges yet.")
    while g.vertex_count <= degree + BEACONS:
        with suppress(GraphValidationError):
            g.add_vertex(*point(100_000))
    return g.to_frozen()._view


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


def compare(dimension: int, name: str, searching: Callable[[GraphView], NeighborIndex]) -> None:
    print(f"{dimension}D {name}: time per step, and the index's time over the linear scan's")
    print("| Degree | Linear scan | Index | Ratio |")
    print("|--:|--:|--:|--:|")
    for degree in DEGREES:
        view = hub(dimension, degree, seed=degree)
        beacons = range(degree + 1, view.vertex_count)
        linear = time_steps(LinearIndex(view), beacons)
        index = time_steps(searching(view), beacons)
        print(f"| {degree} | {linear * 1e6:.2f} µs | {index * 1e6:.2f} µs | {index / linear:.2f} |")
    print()


if __name__ == "__main__":
    compare(2, "circular", lambda view: CircularIndex(view, scan_out_degree=0))
