"""The neighbor indexes (conformance/PROPERTIES.md, "Frozen copies and neighbor indexes"; MODEL.md
§7): every index gives the linear scan's step, for every vertex and beacon, and arranges the
neighbors as MODEL.md says. On the "Grid" recipe: many edges per vertex, where ties and right
angles are frequent, at two scales."""

from itertools import pairwise

from hypothesis import given
from hypothesis import strategies as st

from beacon_attraction import AttractionGraph, DirectedGeometricGraph, GeometricGraph
from beacon_attraction._indexes.circular import CircularIndex
from beacon_attraction._indexes.search import NeighborIndex
from beacon_attraction._numerics.predicates import angular_order
from beacon_attraction._numerics.vectors import direction
from tests.support.graphs import grid, medium_directed

SCAN_OUT_DEGREES = st.integers(0, 3)
"""Small, so most vertices are searched and some are scanned."""


def check_same_steps(graph: AttractionGraph, index: NeighborIndex) -> None:
    """The steps of ``index`` against the linear scan of the mutable ``graph``, whose neighbors are
    in the order they were added."""
    for b in range(graph.vertex_count):
        expected = graph._view.index.search(b)
        actual = index.search(b)
        for u in range(graph.vertex_count):
            assert actual.steepest(u) == expected.steepest(u)


@given(grid(2), SCAN_OUT_DEGREES)
def test_the_circular_index_gives_the_steps_of_the_linear_scan(
    g: GeometricGraph, scan_out_degree: int
) -> None:
    check_same_steps(g, CircularIndex(g.to_frozen()._view, scan_out_degree))


@given(medium_directed(2), SCAN_OUT_DEGREES)
def test_the_circular_index_gives_the_steps_of_the_linear_scan_directed(
    d: DirectedGeometricGraph, scan_out_degree: int
) -> None:
    check_same_steps(d, CircularIndex(d.to_frozen()._view, scan_out_degree))


@given(grid(2))
def test_frozen_neighbors_are_in_strictly_increasing_angular_order(g: GeometricGraph) -> None:
    view = g.to_frozen()._view
    for u in range(view.vertex_count):
        directions = [
            direction(view.coordinates[u], view.coordinates[v]) for v in view.out_neighbors[u]
        ]
        assert all(angular_order(uv, uw) < 0 for uv, uw in pairwise(directions))
