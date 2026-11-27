"""The neighbor indexes (MODEL.md §7): the linear scan of the mutable graphs, the circular order
that a frozen 2D copy searches, and the cone k-d tree of a frozen copy from 3D."""

import pytest

from beacon_attraction import DirectedGeometricGraph, GeometricGraph
from beacon_attraction._graph.frozen import freeze
from beacon_attraction._indexes import circular, kd_tree
from beacon_attraction._indexes.circular import CircularIndex
from beacon_attraction._indexes.kd_tree import KDTreeIndex, arrange_all
from beacon_attraction._indexes.linear import LinearIndex
from beacon_attraction._indexes.steps import AT_BEACON, NO_DESCENT, StepKind


def example(bx: int, by: int) -> GeometricGraph:
    """MODEL.md §7: ``u = (0, 0)`` with neighbors (3, 0), (2, 2), (0, 2) and (−2, 1), added in
    scrambled order, and the beacon as vertex 5."""
    points = [(0, 0), (3, 0), (2, 2), (0, 2), (-2, 1), (bx, by)]
    return GeometricGraph.from_points(points, edges=[(0, 3), (0, 1), (0, 4), (0, 2)], decimals=0)


def example_3d() -> GeometricGraph:
    """``u = (0, 0, 0)`` with a neighbor on every face, two on face (x, +), added in scrambled
    order, and the beacon (4, 3, 2) of MODEL.md §7 as vertex 8."""
    points = [
        (0, 0, 0),
        (1, 1, 1),  # face (x, +): a tie of the three axes goes to the lowest
        (3, 0, 1),  # face (x, +)
        (0, 3, 0),  # face (y, +)
        (0, 0, 4),  # face (z, +)
        (-2, 1, 0),  # face (x, −)
        (1, -3, 1),  # face (y, −)
        (2, 2, -3),  # face (z, −)
        (4, 3, 2),
    ]
    edges = [(0, 4), (0, 1), (0, 7), (0, 2), (0, 5), (0, 3), (0, 6)]
    return GeometricGraph.from_points(points, edges=edges, decimals=0)


# Choosing the index.


def test_a_mutable_graph_scans() -> None:
    assert isinstance(example(4, 3)._view.index, LinearIndex)


def test_a_frozen_copy_takes_the_index_of_its_dimension() -> None:
    line = GeometricGraph.from_points([(0,), (2,)], edges=[(0, 1)], decimals=0).to_frozen()
    planar = example(4, 3).to_frozen()
    spatial = example_3d().to_frozen()

    assert isinstance(line._view.index, LinearIndex)
    assert isinstance(planar._view.index, CircularIndex)
    assert planar._view.index.scan_out_degree == circular.SCAN_OUT_DEGREE
    assert isinstance(spatial._view.index, KDTreeIndex)
    assert spatial._view.index.scan_out_degree == kd_tree.default_scan_out_degree(3)
    assert spatial._view.index.leaf_size == kd_tree.default_leaf_size(3)


def test_each_index_checks_its_dimension_and_parameters() -> None:
    planar, spatial = example(4, 3)._view, example_3d()._view
    with pytest.raises(ValueError):
        CircularIndex(spatial)
    with pytest.raises(ValueError):
        CircularIndex(planar, scan_out_degree=-1)
    with pytest.raises(ValueError):
        KDTreeIndex(planar, (), 0, 1)
    with pytest.raises(ValueError):
        arrange_all(spatial, scan_out_degree=-1, leaf_size=1)
    with pytest.raises(ValueError):
        arrange_all(spatial, scan_out_degree=0, leaf_size=0)


# The circular order.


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
    frozen = freeze(example(bx, by)._view, scan_out_degree=0)  # searched, not scanned

    assert frozen.index.search(5).steepest(0) == (StepKind.MOVES, steepest)


def test_a_frozen_2d_copy_keeps_the_neighbors_in_angular_order() -> None:
    g = example(4, 3)
    f = g.to_frozen()

    assert g.neighbors(0) == (3, 1, 4, 2)  # the order they were added
    assert f.neighbors(0) == (1, 2, 3, 4)  # (3, 0), (2, 2), (0, 2), (−2, 1)


def test_a_frozen_directed_copy_orders_only_the_out_neighbors() -> None:
    points = [(0, 0), (3, 0), (2, 2), (0, 2), (-2, 1)]
    arcs = [(0, 3), (0, 1), (4, 0), (2, 0)]
    f = DirectedGeometricGraph.from_points(points, arcs=arcs, decimals=0).to_frozen()

    assert f.out_neighbors(0) == (1, 3)
    assert f.in_neighbors(0) == (4, 2)


def test_the_circular_search_handles_one_neighbor_and_none() -> None:
    # With one neighbor the two candidates are the same vertex: it is considered twice and must
    # not tie with itself. Without neighbors there is no descent.
    g = GeometricGraph.from_points([(0, 0), (1, 0), (5, 5)], edges=[(0, 1)], decimals=0)
    search = freeze(g._view, scan_out_degree=0).index.search(1)

    assert search.steepest(0) == (StepKind.MOVES, 1)
    assert search.steepest(2) == NO_DESCENT
    assert search.steepest(1) == AT_BEACON


# The cone k-d tree.


def test_a_frozen_3d_copy_arranges_the_neighbors_as_the_cone_kd_tree() -> None:
    # Grouped by face, (x, +) first; within (x, +), sorted by the face coordinate on y:
    # (3, 0, 1) has 0/3 and (1, 1, 1) has 1/1. With leaves of one neighbor, (1, 1, 1) in the
    # middle is the cut, and (3, 0, 1) is the lower part.
    g = example_3d()
    frozen = freeze(g._view, scan_out_degree=0, leaf_size=1)
    index = frozen.index
    assert isinstance(index, KDTreeIndex)

    assert g.neighbors(0) == (4, 1, 7, 2, 5, 3, 6)  # the order they were added
    assert frozen.out_neighbors[0] == (2, 1, 5, 3, 6, 4, 7)
    assert index.face_starts[0] == (0, 2, 3, 4, 5, 6, 7)
    assert index.face_starts[1] == (0, 0, 1, 1, 1, 1, 1)  # (0, 0, 0) is on its face (x, −)
    assert index.face_starts[8] == ()  # no neighbors: scanned, so no tree


def test_the_kd_tree_search_finds_the_steepest_neighbor() -> None:
    # Toward (4, 3, 2), (1, 1, 1) is the steepest: cos² = 81/87, against 196/290 for (3, 0, 1),
    # the next. It reaches the neighbor: n = 9 ≥ m = 3.
    g = example_3d()
    for leaf_size in (1, 2, 8):
        frozen = freeze(g._view, scan_out_degree=0, leaf_size=leaf_size)
        assert frozen.index.search(8).steepest(0) == (StepKind.MOVES, 1)
