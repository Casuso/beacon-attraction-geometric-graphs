"""The covers (conformance/PROPERTIES.md, "Covers"; MODEL.md §6, "Cover"; §9), on random graphs:
the minimum cover attracts every vertex and is minimum, checked against a brute force over sets
of beacons; the greedy cover attracts every vertex, keeps no redundant beacon, and is no smaller
than the minimum; every form of a graph, precomputed too, gives the same covers. The small graphs
are mostly decided by the reductions; the medium ones often need the search."""

from collections import Counter
from functools import cache

import pytest
from hypothesis import given, settings
from hypothesis import strategies as st

from beacon_attraction import AttractionGraph, Cover, GeometricGraph, NeighborIndexKind
from tests.support.graphs import (
    medium,
    medium_directed,
    random_geometric,
    small,
    small_directed,
    without_some_arcs,
)

DIMENSIONS = [2, 3]


def attracted_sets(graph: AttractionGraph) -> list[int]:
    """The attracted set of every vertex, as a bitset."""
    return [
        sum(1 << v for v in graph.attraction_beacon_tree(b).vertices)
        for b in range(graph.vertex_count)
    ]


def minimum_size(attracted: list[int]) -> int:
    """The size of a minimum cover, by brute force over sets of beacons. Every cover holds an
    attractor of the smallest uncovered vertex, so the fewest beacons that cover some vertices
    are one of its attractors and the fewest that cover the rest."""
    attractors = [[b for b, a in enumerate(attracted) if a >> v & 1] for v in range(len(attracted))]

    @cache
    def fewest(uncovered: int) -> int:
        if uncovered == 0:
            return 0
        v = (uncovered & -uncovered).bit_length() - 1
        return 1 + min(fewest(uncovered & ~attracted[b]) for b in attractors[v])

    return fewest((1 << len(attracted)) - 1)


def covers_every_vertex(attracted: list[int], cover: Cover) -> bool:
    everything = (1 << len(attracted)) - 1
    covered = 0
    for b in cover:
        covered |= attracted[b]
    return covered == everything


def check_the_minimum_cover_is_minimum(graph: AttractionGraph) -> None:
    """The cover attracts every vertex, is proven minimum, and has the brute force's size.
    Without time to search, the cover still attracts every vertex, and its lower bound and size
    bracket the minimum."""
    attracted = attracted_sets(graph)
    cover = graph.minimum_cover()
    assert covers_every_vertex(attracted, cover)
    assert cover.is_optimal
    assert len(cover) == minimum_size(attracted)

    unsearched = graph.minimum_cover(time_limit=0)
    assert covers_every_vertex(attracted, unsearched)
    assert unsearched.lower_bound <= len(cover) <= len(unsearched)


def check_irredundant_cover(graph: AttractionGraph, cover: Cover) -> None:
    """The beacons attract every vertex, and each attracts a vertex that no other beacon of the
    cover attracts: the prune and the swaps leave no redundant beacon."""
    attracted = {b: graph.attraction_beacon_tree(b).vertices for b in cover}
    attractors = Counter(v for vertices in attracted.values() for v in vertices)
    assert len(attractors) == graph.vertex_count
    for b in cover:
        assert any(attractors[v] == 1 for v in attracted[b]), f"Beacon {b} is redundant."


def check_the_greedy_cover_is_irredundant(graph: AttractionGraph) -> None:
    """The greedy cover is an irredundant cover, and a minimum cover, by brute force, is no
    larger, and no smaller than its lower bound."""
    cover = graph.greedy_cover()
    check_irredundant_cover(graph, cover)
    assert cover.lower_bound <= minimum_size(attracted_sets(graph)) <= len(cover)


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_minimum_cover_is_minimum(dimension: int) -> None:
    given(small(dimension))(check_the_minimum_cover_is_minimum)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_minimum_cover_is_minimum_directed(dimension: int) -> None:
    given(small_directed(dimension))(check_the_minimum_cover_is_minimum)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_minimum_cover_is_minimum_on_medium_graphs(dimension: int) -> None:
    given(medium(dimension))(check_the_minimum_cover_is_minimum)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_minimum_cover_is_minimum_on_medium_directed_graphs(dimension: int) -> None:
    given(medium_directed(dimension))(check_the_minimum_cover_is_minimum)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_greedy_cover_is_irredundant(dimension: int) -> None:
    given(small(dimension))(check_the_greedy_cover_is_irredundant)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_greedy_cover_is_irredundant_directed(dimension: int) -> None:
    given(small_directed(dimension))(check_the_greedy_cover_is_irredundant)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_greedy_cover_is_irredundant_on_medium_graphs(dimension: int) -> None:
    given(medium(dimension))(check_the_greedy_cover_is_irredundant)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_greedy_cover_is_irredundant_on_medium_directed_graphs(dimension: int) -> None:
    given(medium_directed(dimension))(check_the_greedy_cover_is_irredundant)()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_the_greedy_cover_is_irredundant_on_random_geometric_graphs(dimension: int) -> None:
    """200 to 800 vertices at average degree 3 to 9, and their directed copies with up to a third
    of their arcs removed: many rounds, and swaps that replace beacons. Too large for the brute
    force, so only what a single cover shows."""

    @settings(max_examples=20)
    @given(st.integers(200, 800), st.integers(3, 9), st.integers(0, 2**32 - 1), st.integers(0, 3))
    def check(n: int, degree: int, seed: int, removed_tenths: int) -> None:
        g = random_geometric(dimension, n, degree, seed)
        d = without_some_arcs(g.to_directed(), seed, removed_tenths / 10)
        check_irredundant_cover(g, g.greedy_cover())
        check_irredundant_cover(d, d.greedy_cover())

    check()


@pytest.mark.parametrize("dimension", DIMENSIONS)
def test_every_form_of_the_graph_gives_the_same_covers(dimension: int) -> None:
    @given(medium(dimension))
    def check(g: GeometricGraph) -> None:
        minimum, greedy = g.minimum_cover(), g.greedy_cover()
        forms = (
            g.to_frozen(),
            g.to_frozen(index=NeighborIndexKind.PRECOMPUTED),
            g.to_directed(),
            g.to_directed().to_frozen(),
        )
        for form in forms:
            assert form.minimum_cover() == minimum
            assert form.greedy_cover() == greedy

    check()
