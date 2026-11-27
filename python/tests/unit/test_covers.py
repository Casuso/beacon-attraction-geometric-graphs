"""The covers (MODEL.md §6, "Cover"; §9; docs/PYTHON-API.md, "Covers"): the minimum cover and the
greedy cover, their result, and the set cover machinery underneath."""

import dataclasses
import math
import time

import pytest

from beacon_attraction import Cover, DirectedGeometricGraph, GeometricGraph
from beacon_attraction._cover.bits import is_subset, members
from beacon_attraction._cover.cover_search import CoverSearch
from beacon_attraction._cover.greedy_set_cover import GreedySetCover
from beacon_attraction._cover.set_cover import SetCover


def cut_wheel() -> GeometricGraph:
    """MODEL.md §6, result 9: a rim of 6 vertices on a circle of radius 1000, each with a spoke
    to an inner vertex on a circle of radius 60, and no hub. Each inner vertex is attracted only
    by itself and its rim vertex, which attracts more, so the reductions choose the whole rim."""
    rim = [(1000, 0), (500, 866), (-500, 866), (-1000, 0), (-500, -866), (500, -866)]
    inner = [(60, 0), (30, 52), (-30, 52), (-60, 0), (-30, -52), (30, -52)]
    edges = [(i, (i + 1) % 6) for i in range(6)] + [(i, 6 + i) for i in range(6)]
    return GeometricGraph.from_points(rim + inner, edges=edges, decimals=0)


def two_triangles() -> GeometricGraph:
    """Two separate acute triangles: every vertex of each attracts all of it."""
    points = [(0, 0), (4, 0), (2, 3), (10, 0), (14, 0), (12, 3)]
    edges = [(0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3)]
    return GeometricGraph.from_points(points, edges=edges, decimals=0)


def bent_path() -> GeometricGraph:
    """(0,0) – (2,3) – (4,0): only the middle vertex attracts both ends."""
    return GeometricGraph.from_points([(0, 0), (2, 3), (4, 0)], edges=[(0, 1), (1, 2)], decimals=0)


def out_star() -> DirectedGeometricGraph:
    """Arcs from the center to four leaves: no arc leaves a leaf, so only the leaf itself
    attracts it."""
    points = [(0, 0), (4, 0), (0, 4), (-4, 0), (0, -4)]
    arcs = [(0, leaf) for leaf in range(1, 5)]
    return DirectedGeometricGraph.from_points(points, arcs=arcs, decimals=0)


def sets(*elements_of_each_set: list[int]) -> list[int]:
    """Sets given by their elements, as bitsets."""
    return [sum(1 << element for element in elements) for elements in elements_of_each_set]


# The result.


def test_a_cover_is_a_frozen_dataclass_with_the_python_protocols() -> None:
    cover = Cover.of([5, 1, 3], lower_bound=2)

    assert cover == Cover(beacons=(1, 3, 5), lower_bound=2)
    assert repr(cover) == "Cover(beacons=(1, 3, 5), lower_bound=2)"
    assert len(cover) == 3
    assert 3 in cover
    assert 2 not in cover
    assert list(cover) == [1, 3, 5]
    assert not cover.is_optimal
    assert Cover.of([1, 3], lower_bound=2).is_optimal
    with pytest.raises(dataclasses.FrozenInstanceError):
        cover.lower_bound = 3  # type: ignore[misc]


# The minimum cover.


def test_an_empty_graph_has_an_empty_cover() -> None:
    for cover in (GeometricGraph(2, 0).minimum_cover(), GeometricGraph(2, 0).greedy_cover()):
        assert cover == Cover((), lower_bound=0)
        assert cover.is_optimal


def test_a_graph_with_a_kernel_is_covered_by_its_smallest_kernel_vertex() -> None:
    assert bent_path().minimum_cover() == Cover((1,), lower_bound=1)
    assert bent_path().greedy_cover() == Cover((1,), lower_bound=1)


def test_a_disconnected_graph_gets_a_beacon_per_component() -> None:
    assert two_triangles().minimum_cover() == Cover((0, 3), lower_bound=2)
    greedy = two_triangles().greedy_cover()
    assert len(greedy) == 2
    assert greedy.is_optimal


def test_the_cut_wheel_needs_half_its_vertices_the_rim() -> None:
    cover = cut_wheel().minimum_cover()

    assert cover == Cover((0, 1, 2, 3, 4, 5), lower_bound=6)
    assert cover.is_optimal


def test_a_directed_out_star_needs_every_leaf() -> None:
    assert out_star().minimum_cover().beacons == (1, 2, 3, 4)


def test_with_no_time_to_search_the_cover_is_greedy_and_may_not_be_minimum() -> None:
    # conformance/covers, "search-beats-greedy".
    points = [
        (4, 0), (5, 1), (3, 0), (5, 2), (-1, 0), (-3, -1), (0, 2),
        (4, 3), (2, -2), (-2, -4), (2, 1), (-2, -3), (5, -1), (5, -4),
    ]  # fmt: skip
    edges = [
        (6, 9), (6, 12), (1, 5), (10, 4), (11, 12), (13, 6), (8, 11), (0, 9), (2, 3), (1, 4),
        (2, 10), (9, 5), (6, 4), (0, 7), (13, 8), (12, 0), (9, 4), (8, 0), (9, 3), (10, 1), (1, 6),
    ]  # fmt: skip
    g = GeometricGraph.from_points(points, edges=edges, decimals=0)

    unsearched = g.minimum_cover(time_limit=0)
    minimum = g.minimum_cover()

    assert (len(unsearched), unsearched.lower_bound) == (4, 2)
    assert not unsearched.is_optimal
    assert (len(minimum), minimum.lower_bound) == (3, 3)
    assert minimum.is_optimal


def test_a_time_limit_is_zero_or_more_seconds() -> None:
    g = bent_path()
    for cover in (g.minimum_cover, g.greedy_cover):
        with pytest.raises(ValueError):
            cover(-1)
        with pytest.raises(ValueError):
            cover(math.nan)
        assert cover(0.5) == cover(math.inf) == cover(None)


# The greedy cover.


def test_the_cut_wheel_is_small_so_its_greedy_cover_is_a_minimum_cover() -> None:
    # 12 vertices, at most 256: the exact cover, proven minimum.
    cover = cut_wheel().greedy_cover()

    assert cover == Cover((0, 1, 2, 3, 4, 5), lower_bound=6)


def test_the_greedy_lower_bound_counts_the_vertices_that_no_arc_leaves() -> None:
    cover = out_star().greedy_cover()

    assert cover == Cover((1, 2, 3, 4), lower_bound=4)
    assert cover.is_optimal


def test_the_greedy_set_cover_grows_its_pool_then_prunes_and_swaps() -> None:
    # Seven made-up sets; each element's known set is its own, and the seeds go 0 to 6.
    #   Round 1, seed 0: the draws bring in every set but 3. Sets 0, 1, 4, 5 and 6 each cover 2
    #     elements, so 0 wins the tie.
    #   Round 2, seed 1: the draws bring in 3, which covers only element 2 now. Set 1 wins.
    #   Rounds 3 to 5 take 2, 4 and 6, one element each: the greedy chose 0, 1, 2, 4, 6.
    #   Prune: 1 goes, since 6 covers element 1 and 4 covers 4.
    #   Swap: 3 covers 0, 2 and 3, so it replaces 0 and 2. The cover {3, 4, 6} is minimum: 6 alone
    #     covers element 6, and no other set covers 0, 2, 3, 4 and 5 together.
    elements = [[0, 3], [1, 4], [2], [0, 2, 3], [4, 5], [1, 5], [1, 6]]
    computed: list[list[int]] = []

    def compute_sets(batch: list[int]) -> list[list[int]]:
        computed.append(batch)
        return [elements[s] for s in batch]

    greedy = GreedySetCover(len(elements), range(7), lambda element: [element], compute_sets)

    assert greedy.run() == [3, 4, 6]
    assert computed[0] == [0, 2, 1, 4, 5, 6]
    assert computed[1] == [3]
    assert all(batch == [] for batch in computed[2:])  # every set is in the pool by then


# The set cover.


def test_the_reductions_can_decide_the_whole_problem() -> None:
    # A chain of sets: 0, 2, 4 and 6 are dominated by 1, 3 and 5, then elements 0 and 6 are left
    # with a single set each, 1 and 5, which cover everything.
    set_cover = SetCover(
        sets([0, 1, 2], [0, 1, 2, 3], [1, 2], [3, 4, 5], [3, 4], [4, 5, 6], [5, 6])
    )

    set_cover.reduce()

    assert set_cover.chosen == [1, 5]
    assert set_cover.to_cover == 0
    assert set_cover.parts() == []


def test_the_search_beats_the_greedy_cover() -> None:
    # No reduction applies. Greedy takes 3 (4 elements), then 0 and 1: three sets, which neither
    # the prune nor a swap makes fewer. The lower bound is 2: elements 0 and 1 share no set. The
    # search tries the sets that cover element 0, 2 first (it covers more), and then 4 covers the
    # rest: {2, 4}.
    set_cover = SetCover(sets([0, 4], [1, 2], [0, 2, 3], [2, 3, 4, 5], [1, 4, 5], [1, 3, 5]))
    set_cover.reduce()
    [(elements, part_sets)] = set_cover.parts()

    greedy = CoverSearch(set_cover, elements, part_sets, deadline=time.perf_counter()).run()
    minimum = CoverSearch(set_cover, elements, part_sets, deadline=math.inf).run()

    assert set_cover.chosen == []
    assert greedy == ([0, 1, 3], 2)
    assert minimum == ([2, 4], 2)


def test_the_starting_cover_is_pruned_and_swapped() -> None:
    # Not reduced, so the search starts from the greedy cover of the part of elements 0, 1, 3 and
    # 4. Greedy takes 1 (two elements, the smallest of the ties), then 0 and 3: three sets, none
    # redundant. Set 4 holds the elements that 0 and 1 cover alone, 0 and 4, so it replaces both:
    # {3, 4}, which meets the lower bound of 2, with no search.
    set_cover = SetCover(sets([0], [1, 4], [2], [1, 3], [0, 4]))
    elements, part_sets = set_cover.parts()[0]

    start = CoverSearch(set_cover, elements, part_sets, deadline=time.perf_counter()).run()

    assert list(members(elements)) == [0, 1, 3, 4]
    assert start == ([3, 4], 2)


def test_parts_share_no_set() -> None:
    # Elements 0 and 1 are covered only by sets 0 and 1, and 2 and 3 only by 2 and 3: two parts.
    set_cover = SetCover(sets([0, 1], [0, 1], [2, 3], [2, 3]))

    assert set_cover.parts() == [(0b0011, 0b0011), (0b1100, 0b1100)]


def test_bits_walk_their_members_in_ascending_order() -> None:
    bits = 1 << 129 | 1 << 64 | 1 << 63 | 1

    assert list(members(bits)) == [0, 63, 64, 129]
    assert list(members(0)) == []
    assert is_subset(1 << 64 | 1, bits)
    assert not is_subset(1 << 100, bits)
    assert is_subset(0, 0)
