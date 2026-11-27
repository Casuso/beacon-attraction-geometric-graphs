"""The random graphs of the property tests (conformance/PROPERTIES.md, "Recipes"), as Hypothesis
strategies. Small integer coordinates make collinear points, ties, right angles and dead points
frequent, which is where exact arithmetic matters. They are built with validation, so they are
valid: a link the graph rejects is skipped."""

import math
import random
from contextlib import suppress
from itertools import combinations

from hypothesis import strategies as st

from beacon_attraction import DirectedGeometricGraph, GeometricGraph, GraphValidationError

type Point = tuple[int, ...]
type Link = tuple[int, int]


def distinct_points(
    dimension: int, side: int, min_size: int, max_size: int
) -> st.SearchStrategy[list[Point]]:
    coordinates = st.integers(-side, side)
    return st.lists(
        st.tuples(*[coordinates] * dimension), min_size=min_size, max_size=max_size, unique=True
    )


def undirected(points: list[Point], links: list[Link]) -> GeometricGraph:
    """A graph with these points and the links among them that it accepts."""
    graph = GeometricGraph(len(points[0]), 0)
    for point in points:
        graph.add_vertex(*point)
    for u, v in links:
        if u < len(points) and v < len(points):
            with suppress(GraphValidationError):
                graph.add_edge(u, v)
    return graph


def directed(points: list[Point], links: list[tuple[int, int, bool]]) -> DirectedGeometricGraph:
    """A directed graph with these points and the links it accepts: one arc, or both ways."""
    graph = DirectedGeometricGraph(len(points[0]), 0)
    for point in points:
        graph.add_vertex(*point)
    for u, v, both_ways in links:
        if u < len(points) and v < len(points):
            with suppress(GraphValidationError):
                graph.add_arc(u, v)
                if both_ways:
                    graph.add_arc(v, u)
    return graph


def small(dimension: int) -> st.SearchStrategy[GeometricGraph]:
    """Small: 1 to 9 distinct points of [−3, 3]^d and up to 20 random edges."""
    edges = st.lists(st.tuples(st.integers(0, 8), st.integers(0, 8)), max_size=20)
    return st.builds(undirected, distinct_points(dimension, 3, 1, 9), edges)


def small_directed(dimension: int) -> st.SearchStrategy[DirectedGeometricGraph]:
    """Small, directed: up to 24 random links, about a third of them two-way."""
    two_way = st.sampled_from([False, False, True])
    links = st.lists(st.tuples(st.integers(0, 8), st.integers(0, 8), two_way), max_size=24)
    return st.builds(directed, distinct_points(dimension, 3, 1, 9), links)


def medium(dimension: int) -> st.SearchStrategy[GeometricGraph]:
    """Medium: 12 to 20 distinct points of [−4, 4]^d and 30 to 90 random edges."""
    edges = st.lists(st.tuples(st.integers(0, 19), st.integers(0, 19)), min_size=30, max_size=90)
    return st.builds(undirected, distinct_points(dimension, 4, 12, 20), edges)


def medium_directed(dimension: int) -> st.SearchStrategy[DirectedGeometricGraph]:
    """Medium, directed: each edge's two arcs, then each arc removed with probability 0.3."""

    def remove_some(graph: GeometricGraph, removals: list[bool]) -> DirectedGeometricGraph:
        d = graph.to_directed()
        for (u, v), remove in zip(list(d.arcs()), removals, strict=False):
            if remove:
                d.remove_arc(u, v)
        return d

    removals = st.lists(st.sampled_from([False] * 7 + [True] * 3), min_size=180, max_size=180)
    return st.builds(remove_some, medium(dimension), removals)


def random_geometric(dimension: int, n: int, degree: int, seed: int) -> GeometricGraph:
    """Random geometric: ``n`` distinct random points of [0, 10 000]^d, each joined to the points
    within the radius whose ball holds ``degree`` points on average. Too large for the brute force,
    and with components of more than 256 vertices, which the greedy cover does not hand to the
    exact one. The radius is a float: it only picks the pairs to join."""
    extent = 10_000
    generator = random.Random(seed)
    points: dict[Point, None] = {}  # distinct, in the order drawn
    while len(points) < n:
        points[tuple(generator.randint(0, extent) for _ in range(dimension))] = None
    vertices = list(points)
    unit_ball = math.pi if dimension == 2 else 4 * math.pi / 3
    radius = extent * (degree / (n * unit_ball)) ** (1 / dimension)
    edges = [
        (u, v)
        for u, v in combinations(range(n), 2)
        if math.dist(vertices[u], vertices[v]) <= radius
    ]
    return undirected(vertices, edges)


def without_some_arcs(
    graph: DirectedGeometricGraph, seed: int, chance: float
) -> DirectedGeometricGraph:
    """``graph``, with each arc removed with probability ``chance``."""
    generator = random.Random(seed)
    for u, v in list(graph.arcs()):
        if generator.random() < chance:
            graph.remove_arc(u, v)
    return graph
