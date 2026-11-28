"""The circular order (MODEL.md §7), 2D: each vertex's neighbors in angular order around it, so a
step binary-searches them, ``O(log deg u)``.

Walking around the circle away from ``ub``, the angle to ``ub`` grows in both directions, so the
steepest neighbor is one of the two on either side of ``ub``: the first neighbor not before it,
and the one before that, wrapping around past the last. Every other neighbor is strictly less
steep than one of the two, so the only possible tie is between them.
"""

from bisect import bisect_left
from collections.abc import Sequence
from functools import cmp_to_key

from beacon_attraction._graph.view import GraphView, Position
from beacon_attraction._indexes.geometric import GeometricSearch
from beacon_attraction._indexes.search import NeighborIndex, NeighborSearch
from beacon_attraction._numerics.predicates import angular_order
from beacon_attraction._numerics.vectors import direction

SCAN_OUT_DEGREE = 3
"""A vertex with at most this many out-neighbors is scanned instead of searched: up to 3, the scan
is faster, and from 4 the search is (benchmarks/neighbor_search.py; docs/PYTHON-API.md, "Neighbor
indexes"). C# scans up to 4: its scan is cheaper next to its search."""


def in_angular_order(
    coordinates: Sequence[Position], u: int, neighbors: Sequence[int]
) -> tuple[int, ...]:
    """The ``neighbors`` of ``u`` in angular order around it. No two share a direction in a valid
    graph (one would lie on the other's edge, M2), so the order is strict."""
    pu = coordinates[u]
    directions = {v: direction(pu, coordinates[v]) for v in neighbors}

    def order(v: int, w: int) -> int:
        return angular_order(directions[v], directions[w])

    return tuple(sorted(neighbors, key=cmp_to_key(order)))


class CircularSearch(GeometricSearch):
    """The steepest neighbor by binary search in angular order: only the two neighbors around
    ``ub`` are considered. A vertex with few out-neighbors is scanned instead."""

    def __init__(self, view: GraphView, beacon: int, scan_out_degree: int) -> None:
        super().__init__(view, beacon)
        self._scan_out_degree = scan_out_degree

    def _find_steepest(self, u: int) -> None:
        neighbors = self._view.out_neighbors[u]
        if len(neighbors) <= self._scan_out_degree:
            for v in neighbors:
                self._consider(v)  # few neighbors: the linear scan is faster
            return
        if not neighbors:
            return

        # The first neighbor not before ub, and the one before it. Past the last neighbor the
        # order wraps around to the first, so ub always has two neighbors around it (the same
        # one twice when u has a single neighbor). Position -1 is the last neighbor.
        after = bisect_left(neighbors, True, key=self._is_not_before_ub) % len(neighbors)
        self._consider(neighbors[after])
        self._consider(neighbors[after - 1])

    def _is_not_before_ub(self, v: int) -> bool:
        """Whether neighbor ``v`` does not come before ``ub`` in angular order. Along the
        neighbors in angular order, this is false and then true."""
        return angular_order(direction(self._pu, self._coordinates[v]), self._ub) >= 0


class CircularIndex(NeighborIndex):
    """The circular order's index, over a 2D graph whose out-neighbors are in angular order
    (:func:`in_angular_order`): the frozen copy's."""

    __slots__ = ("_view", "scan_out_degree")

    def __init__(self, view: GraphView, scan_out_degree: int = SCAN_OUT_DEGREE) -> None:
        """``scan_out_degree``: a vertex with at most this many out-neighbors is scanned; tests
        use 0 to search every vertex."""
        if view.dimension != 2:
            raise ValueError("The circular index is for 2D graphs.")
        if scan_out_degree < 0:
            raise ValueError("The scan out-degree cannot be negative.")
        self._view = view
        self.scan_out_degree = scan_out_degree

    def search(self, beacon: int) -> NeighborSearch:
        return CircularSearch(self._view, beacon, self.scan_out_degree)
