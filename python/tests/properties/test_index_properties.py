"""The neighbor indexes (conformance/PROPERTIES.md, "Frozen copies and neighbor indexes"; MODEL.md
§7): every index gives the linear scan's step, for every vertex and beacon, and arranges the
neighbors as MODEL.md says. On the "Grid" recipe (many edges per vertex, where ties and right
angles are frequent, at two scales) and the "Hub" recipe (one vertex with many neighbors in
random directions), with small scan out-degrees and leaves, so most vertices are searched and
the trees are deep. A precomputed copy gives the steps of the linear scan too, and answers every
query as the copy that computes its steps."""

from collections.abc import Iterable
from itertools import pairwise

import pytest
from hypothesis import given
from hypothesis import strategies as st

from beacon_attraction import (
    AttractionGraph,
    DirectedGeometricGraph,
    GeometricGraph,
    NeighborIndexKind,
)
from beacon_attraction._graph.frozen import freeze
from beacon_attraction._indexes.circular import CircularIndex
from beacon_attraction._indexes.kd_tree import KDTreeIndex, cut_axis
from beacon_attraction._indexes.precomputed import PrecomputedIndex
from beacon_attraction._indexes.search import NeighborIndex
from beacon_attraction._numerics.predicates import (
    CubeFace,
    angular_order,
    face,
    face_coordinate_order,
)
from beacon_attraction._numerics.vectors import Vector, direction
from tests.support.graphs import grid, hub, medium, medium_directed, small, small_directed

SCAN_OUT_DEGREES = st.integers(0, 3)
LEAF_SIZES = st.integers(1, 4)
KD_DIMENSIONS = [3, 4, 5, 6]
"""The cone k-d tree is checked in every dimension it serves up to 6D, as in C#."""


def check_same_steps(
    graph: AttractionGraph, index: NeighborIndex, vertices: Iterable[int] | None = None
) -> None:
    """The steps of ``index`` against the linear scan of the mutable ``graph``, whose neighbors are
    in the order they were added: for every beacon, from each of ``vertices`` (every vertex by
    default)."""
    if vertices is None:
        vertices = range(graph.vertex_count)
    for b in range(graph.vertex_count):
        expected = graph._view.index.search(b)
        actual = index.search(b)
        for u in vertices:
            assert actual.steepest(u) == expected.steepest(u)


# The circular order (2D).


@given(grid(2), SCAN_OUT_DEGREES)
def test_the_circular_index_gives_the_steps_of_the_linear_scan(
    g: GeometricGraph, scan_out_degree: int
) -> None:
    frozen = freeze(g._view, scan_out_degree=scan_out_degree)
    assert isinstance(frozen.index, CircularIndex)
    check_same_steps(g, frozen.index)


@given(medium_directed(2), SCAN_OUT_DEGREES)
def test_the_circular_index_gives_the_steps_of_the_linear_scan_directed(
    d: DirectedGeometricGraph, scan_out_degree: int
) -> None:
    check_same_steps(d, freeze(d._view, scan_out_degree=scan_out_degree).index)


@given(grid(2))
def test_frozen_neighbors_are_in_strictly_increasing_angular_order(g: GeometricGraph) -> None:
    view = g.to_frozen()._view
    for u in range(view.vertex_count):
        directions = [
            direction(view.coordinates[u], view.coordinates[v]) for v in view.out_neighbors[u]
        ]
        assert all(angular_order(uv, uw) < 0 for uv, uw in pairwise(directions))


# The cone k-d tree (from 3D).


@pytest.mark.parametrize("dimension", KD_DIMENSIONS)
def test_the_kd_tree_gives_the_steps_of_the_linear_scan(dimension: int) -> None:
    """Graphs on a small grid: many neighbors share a face coordinate or lie on a face's
    boundary, and ties are frequent."""

    @given(grid(dimension), SCAN_OUT_DEGREES, LEAF_SIZES)
    def check(g: GeometricGraph, scan_out_degree: int, leaf_size: int) -> None:
        frozen = freeze(g._view, scan_out_degree=scan_out_degree, leaf_size=leaf_size)
        assert isinstance(frozen.index, KDTreeIndex)
        check_same_steps(g, frozen.index)

    check()


@pytest.mark.parametrize("dimension", KD_DIMENSIONS)
def test_the_kd_tree_gives_the_steps_of_the_linear_scan_at_a_hub(dimension: int) -> None:
    """One vertex with many neighbors in random directions, toward beacons in random
    directions."""

    @given(hub(dimension), st.integers(1, 8))
    def check(g: GeometricGraph, leaf_size: int) -> None:
        frozen = freeze(g._view, scan_out_degree=0, leaf_size=leaf_size)
        check_same_steps(g, frozen.index, vertices=[0])

    check()


@pytest.mark.parametrize("dimension", KD_DIMENSIONS)
def test_frozen_neighbors_are_arranged_as_the_cone_kd_tree(dimension: int) -> None:
    """The run of every vertex with more than the scan out-degree is grouped by face, and every
    cut splits its part as MODEL.md §7 says: the neighbors before the middle one have face
    coordinates at most its own, and those after it at least. The other runs keep the source's
    order."""

    @given(grid(dimension), SCAN_OUT_DEGREES, LEAF_SIZES)
    def check(g: GeometricGraph, scan_out_degree: int, leaf_size: int) -> None:
        frozen = freeze(g._view, scan_out_degree=scan_out_degree, leaf_size=leaf_size)
        index = frozen.index
        assert isinstance(index, KDTreeIndex)
        for u in range(frozen.vertex_count):
            neighbors = frozen.out_neighbors[u]
            if len(neighbors) <= scan_out_degree:
                assert tuple(neighbors) == tuple(g._view.out_neighbors[u])
                continue
            starts = index.face_starts[u]
            assert sorted(neighbors) == sorted(g._view.out_neighbors[u])
            for number in range(2 * dimension):
                part = neighbors[starts[number] : starts[number + 1]]
                directions = [direction(frozen.coordinates[u], frozen.coordinates[v]) for v in part]
                assert all(face(uv).number == number for uv in directions)
                check_cuts(directions, CubeFace.from_number(number), 0, leaf_size)

    check()


def check_cuts(directions: list[Vector], on: CubeFace, depth: int, leaf_size: int) -> None:
    if len(directions) <= leaf_size:
        return
    axis = cut_axis(on, depth, len(directions[0]))
    middle = len(directions) // 2
    uw = directions[middle]
    assert all(face_coordinate_order(uv, uw, on, axis) <= 0 for uv in directions[:middle])
    assert all(face_coordinate_order(uv, uw, on, axis) >= 0 for uv in directions[middle + 1 :])
    check_cuts(directions[:middle], on, depth + 1, leaf_size)
    check_cuts(directions[middle + 1 :], on, depth + 1, leaf_size)


# Precomputed steps (any dimension).

PRECOMPUTED = NeighborIndexKind.PRECOMPUTED


@pytest.mark.parametrize("dimension", [2, 3])
def test_precomputed_steps_are_those_of_the_linear_scan(dimension: int) -> None:
    @given(grid(dimension))
    def check(g: GeometricGraph) -> None:
        frozen = freeze(g._view, PRECOMPUTED, scan_out_degree=0, leaf_size=1)
        assert isinstance(frozen.index, PrecomputedIndex)
        check_same_steps(g, frozen.index)

    check()


@pytest.mark.parametrize("dimension", [1, 2, 3, 4])
def test_a_precomputed_copy_answers_every_query_as_the_computing_copy(dimension: int) -> None:
    # 1D has too few distinct points for the Medium recipe.
    graphs = small(dimension) if dimension == 1 else medium(dimension)
    directed = small_directed(dimension) if dimension == 1 else medium_directed(dimension)

    @given(graphs, directed)
    def check(g: GeometricGraph, d: DirectedGeometricGraph) -> None:
        assert answers(g.to_frozen(index=PRECOMPUTED)) == answers(g.to_frozen())
        assert answers(d.to_frozen(index=PRECOMPUTED)) == answers(d.to_frozen())

    check()


def answers(graph: AttractionGraph) -> list[object]:
    """The kernels, and for every beacon its forest, its tree, a vertex's tree and path, and both
    kernel tests: every query a precomputed copy answers by lookups."""
    n = graph.vertex_count
    everything: list[object] = [graph.kernel()]
    for b in range(n):
        v = (3 * b + 1) % n  # another vertex than the beacon, where there is one
        everything += [
            graph.component_kernel(b),
            graph.attraction_forest(b),
            graph.attraction_beacon_tree(b),
            graph.attraction_tree(b, v),
            graph.attraction_path(b, v),
            graph.is_in_kernel(b),
            graph.is_in_component_kernel(b),
        ]
    return everything
