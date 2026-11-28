"""Attraction (conformance/PROPERTIES.md, "Attraction and kernels", "Directed graphs" and "Frozen
copies"), checked for every beacon of random small graphs."""

from decimal import Decimal

import pytest
from hypothesis import given

from beacon_attraction import (
    AttractionEnd,
    AttractionGraph,
    BeaconEnd,
    DeadPointEnd,
    DirectedGeometricGraph,
    DirectedGraph,
    GeometricGraph,
    NeighborIndexKind,
)
from tests.support.graphs import small, small_directed

DIMENSIONS = [2, 3]


def check_results_are_consistent(graph: AttractionGraph) -> None:
    for beacon in range(graph.vertex_count):
        forest = graph.attraction_forest(beacon)

        # The forest covers every vertex once; its ends come in order: the beacon's first, then
        # by their tree's smallest vertex.
        trees: dict[AttractionEnd, list[int]] = {}
        for v in range(graph.vertex_count):
            trees.setdefault(forest.end_of(v), []).append(v)
        expected_order = sorted(trees, key=lambda end: (end != BeaconEnd(beacon), trees[end][0]))
        assert list(forest.ends) == expected_order
        assert forest.ends[0] == BeaconEnd(beacon)

        # The beacon tree is the forest's tree of the beacon; the tree of each vertex is the
        # forest's tree that contains it.
        assert graph.attraction_beacon_tree(beacon) == forest.build_tree(beacon)
        assert graph.attraction_beacon_tree(beacon).vertices == tuple(trees[BeaconEnd(beacon)])
        for v in range(graph.vertex_count):
            assert graph.attraction_tree(beacon, v) == forest.build_tree(v)

            # Every path is the branch of its vertex's tree, from it to the end.
            path = graph.attraction_path(beacon, v)
            branch = [v]
            while forest.nexts[branch[-1]] >= 0:
                branch.append(forest.nexts[branch[-1]])
            assert path.vertices == tuple(branch)
            assert path.end == forest.end_of(v)
            assert same_point(path.end, forest.end_of(v))

            # Every move follows a link the object may use and gets strictly closer to the beacon.
            for u, w in zip(path.vertices, path.vertices[1:], strict=False):
                assert w in usable_links(graph, u)
                assert squared_distance(graph, w, beacon) < squared_distance(graph, u, beacon)


def usable_links(graph: AttractionGraph, u: int) -> tuple[int, ...]:
    if isinstance(graph, DirectedGraph):
        return graph.out_neighbors(u)
    assert isinstance(graph, GeometricGraph)
    return graph.neighbors(u)


def squared_distance(graph: AttractionGraph, u: int, v: int) -> Decimal:
    return sum(
        ((a - b) ** 2 for a, b in zip(graph.coordinates(u), graph.coordinates(v), strict=True)),
        Decimal(0),
    )


def same_point(a: object, b: object) -> bool:
    """Ends compare a dead point by its segment; this compares its exact coordinates too."""
    if isinstance(a, DeadPointEnd) and isinstance(b, DeadPointEnd):
        return a.point == b.point
    return True


def results(graph: AttractionGraph) -> list[object]:
    """Every result of every beacon, with dead points' coordinates, and every kernel query: what
    two graphs that answer alike must share."""
    everything: list[object] = []
    for beacon in range(graph.vertex_count):
        forest = graph.attraction_forest(beacon)
        points = [end.point for end in forest.ends if isinstance(end, DeadPointEnd)]
        paths = [graph.attraction_path(beacon, v) for v in range(graph.vertex_count)]
        everything.append((forest, points, paths))
    everything.append(graph.kernel())
    for v in range(graph.vertex_count):
        everything.append(
            (graph.is_in_kernel(v), graph.component_kernel(v), graph.is_in_component_kernel(v))
        )
    return everything


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_results_are_consistent_for_every_beacon(dimension: int) -> None:
    given(small(dimension))(check_results_are_consistent)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_results_are_consistent_for_every_beacon_directed(dimension: int) -> None:
    given(small_directed(dimension))(check_results_are_consistent)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_frozen_copy_gives_the_same_results(dimension: int) -> None:
    @given(small(dimension), small_directed(dimension))
    def check(g: GeometricGraph, d: DirectedGeometricGraph) -> None:
        assert results(g.to_frozen()) == results(g)
        assert results(d.to_frozen()) == results(d)
        assert results(g.to_frozen(index=NeighborIndexKind.PRECOMPUTED)) == results(g)
        assert results(d.to_frozen(index=NeighborIndexKind.PRECOMPUTED)) == results(d)

    check()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_directed_copy_gives_the_same_results(dimension: int) -> None:
    @given(small(dimension))
    def check(g: GeometricGraph) -> None:
        d = g.to_directed()
        assert results(d) == results(g)
        assert results(d.to_frozen()) == results(g)
        assert results(d.to_frozen(index=NeighborIndexKind.PRECOMPUTED)) == results(g)

    check()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_undirected_copy_is_the_graph_with_every_arc_both_ways(dimension: int) -> None:
    @given(small_directed(dimension))
    def check(d: DirectedGeometricGraph) -> None:
        both_ways = DirectedGeometricGraph(d.dimension, 0)
        for v in range(d.vertex_count):
            both_ways.add_vertex(*d.coordinates(v))
        for u, v in d.arcs():
            both_ways.add_arc(u, v)
            both_ways.add_arc(v, u)
        undirected = d.to_undirected()
        assert {(min(u, v), max(u, v)) for u, v in d.arcs()} == set(undirected.edges())
        assert results(undirected) == results(both_ways)

    check()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_undirected_copy_of_a_directed_copy_is_the_graph(dimension: int) -> None:
    @given(small(dimension))
    def check(g: GeometricGraph) -> None:
        copy = g.to_directed().to_undirected()
        assert set(copy.edges()) == set(g.edges())
        assert all(copy.neighbors(v) == g.neighbors(v) for v in range(g.vertex_count))

    check()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_each_step_follows_only_the_arcs_that_leave(dimension: int) -> None:
    @given(small_directed(dimension))
    def check(d: DirectedGeometricGraph) -> None:
        for u in range(d.vertex_count):
            # The graph whose only links are the arcs that leave u.
            only_u = DirectedGeometricGraph(d.dimension, 0)
            for v in range(d.vertex_count):
                only_u.add_vertex(*d.coordinates(v))
            for v in d.out_neighbors(u):
                only_u.add_arc(u, v)
            for beacon in range(d.vertex_count):
                step = d._view.index.search(beacon).steepest(u)
                assert step == only_u._view.index.search(beacon).steepest(u)

    check()
