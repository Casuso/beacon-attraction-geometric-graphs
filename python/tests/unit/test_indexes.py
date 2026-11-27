"""The neighbor indexes (MODEL.md §7): the linear scan of the mutable graphs, and the circular order
that a frozen 2D copy searches."""

import pytest

from beacon_attraction import DirectedGeometricGraph, GeometricGraph
from beacon_attraction._indexes.circular import SCAN_OUT_DEGREE, CircularIndex
from beacon_attraction._indexes.linear import LinearIndex
from beacon_attraction._indexes.steps import AT_BEACON, NO_DESCENT, StepKind


def example(bx: int, by: int) -> GeometricGraph:
    """MODEL.md §7: ``u = (0, 0)`` with neighbors (3, 0), (2, 2), (0, 2) and (−2, 1), added in
    scrambled order, and the beacon as vertex 5."""
    points = [(0, 0), (3, 0), (2, 2), (0, 2), (-2, 1), (bx, by)]
    return GeometricGraph.from_points(points, edges=[(0, 3), (0, 1), (0, 4), (0, 2)], decimals=0)


@pytest.mark.parametrize(
    ("bx", "by", "steepest"),
    [
        (4, 3, 2),  # ub falls between (3, 0) and (2, 2), and (2, 2) is steeper
        (4, -1, 1),  # ub is after every neighbor: (−2, 1) and, wrapping around, (3, 0)
    ],
)
def test_the_circular_search_finds_the_steepest_neighbor_of_the_example(
    bx: int, by: int, steepest: int
) -> None:
    f = example(bx, by).to_frozen()
    index = CircularIndex(f._view, scan_out_degree=0)  # searched, not scanned

    assert index.search(5).steepest(0) == (StepKind.MOVES, steepest)


def test_a_frozen_2d_copy_keeps_the_neighbors_in_angular_order() -> None:
    g = example(4, 3)
    f = g.to_frozen()

    assert g.neighbors(0) == (3, 1, 4, 2)  # the order they were added
    assert f.neighbors(0) == (1, 2, 3, 4)  # (3, 0), (2, 2), (0, 2), (−2, 1)
    assert isinstance(f._view.index, CircularIndex)
    assert f._view.index.scan_out_degree == SCAN_OUT_DEGREE
    assert isinstance(g._view.index, LinearIndex)  # a mutable graph scans


def test_a_frozen_directed_copy_orders_only_the_out_neighbors() -> None:
    points = [(0, 0), (3, 0), (2, 2), (0, 2), (-2, 1)]
    arcs = [(0, 3), (0, 1), (4, 0), (2, 0)]
    f = DirectedGeometricGraph.from_points(points, arcs=arcs, decimals=0).to_frozen()

    assert f.out_neighbors(0) == (1, 3)
    assert f.in_neighbors(0) == (4, 2)


def test_other_dimensions_use_the_linear_scan() -> None:
    for points in ([(0,), (2,)], [(0, 0, 0), (2, 0, 1)]):
        f = GeometricGraph.from_points(points, edges=[(0, 1)], decimals=0).to_frozen()
        assert isinstance(f._view.index, LinearIndex)
    with pytest.raises(ValueError):
        CircularIndex(f._view)


def test_the_circular_search_handles_one_neighbor_and_none() -> None:
    # With one neighbor the two candidates are the same vertex: it is considered twice and must
    # not tie with itself. Without neighbors there is no descent.
    g = GeometricGraph.from_points([(0, 0), (1, 0), (5, 5)], edges=[(0, 1)], decimals=0)
    search = CircularIndex(g.to_frozen()._view, scan_out_degree=0).search(1)

    assert search.steepest(0) == (StepKind.MOVES, 1)
    assert search.steepest(2) == NO_DESCENT
    assert search.steepest(1) == AT_BEACON


def test_the_scan_out_degree_cannot_be_negative() -> None:
    f = example(4, 3).to_frozen()
    with pytest.raises(ValueError):
        CircularIndex(f._view, scan_out_degree=-1)
