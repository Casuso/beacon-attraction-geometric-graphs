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


def sized_lists[T](
    elements: st.SearchStrategy[T], fewest: int, most: int, unique: bool = False
) -> st.SearchStrategy[list[T]]:
    """Lists of ``fewest`` to ``most`` elements, every length about as likely. Hypothesis's own
    lists favor short ones, and its bounded integers their lower bound, which would leave many
    graphs with a vertex or two; ``sampled_from`` draws the length evenly and still shrinks it
    toward ``fewest``."""
    return st.sampled_from(range(fewest, most + 1)).flatmap(
        lambda n: st.lists(elements, min_size=n, max_size=n, unique=unique)
    )


def distinct_points(
    dimension: int, side: int, fewest: int, most: int
) -> st.SearchStrategy[list[Point]]:
    """``fewest`` to ``most`` distinct points of [−side, side]^d."""
    coordinates = st.integers(-side, side)
    return sized_lists(st.tuples(*[coordinates] * dimension), fewest, most, unique=True)


def links(n: int, fewest: int, most: int) -> st.SearchStrategy[list[Link]]:
    """``fewest`` to ``most`` random links among ``n`` vertices."""
    vertex = st.integers(0, n - 1)
    return sized_lists(st.tuples(vertex, vertex), fewest, most)


def undirected(points: list[Point], edges: list[Link]) -> GeometricGraph:
    """A graph with these points and the edges among them that it accepts."""
    graph = GeometricGraph(len(points[0]), 0)
    for point in points:
        graph.add_vertex(*point)
    for u, v in edges:
        with suppress(GraphValidationError):
            graph.add_edge(u, v)
    return graph


def directed(points: list[Point], chosen: list[tuple[int, int, bool]]) -> DirectedGeometricGraph:
    """A directed graph with these points and the links it accepts: one arc, or both ways."""
    graph = DirectedGeometricGraph(len(points[0]), 0)
    for point in points:
        graph.add_vertex(*point)
    for u, v, both_ways in chosen:
        with suppress(GraphValidationError):
            graph.add_arc(u, v)
            if both_ways:
                graph.add_arc(v, u)
    return graph


@st.composite
def small(draw: st.DrawFn, dimension: int) -> GeometricGraph:
    """Small: 1 to 9 distinct points of [−3, 3]^d and up to 20 random edges."""
    points = draw(distinct_points(dimension, 3, 1, 9))
    return undirected(points, draw(links(len(points), 0, 20)))


@st.composite
def small_directed(draw: st.DrawFn, dimension: int) -> DirectedGeometricGraph:
    """Small, directed: up to 24 random links, about a third of them two-way."""
    points = draw(distinct_points(dimension, 3, 1, 9))
    vertex = st.integers(0, len(points) - 1)
    two_way = st.sampled_from([False, False, True])
    return directed(points, draw(sized_lists(st.tuples(vertex, vertex, two_way), 0, 24)))


@st.composite
def medium(draw: st.DrawFn, dimension: int) -> GeometricGraph:
    """Medium: 12 to 20 distinct points of [−4, 4]^d and 30 to 90 random edges."""
    points = draw(distinct_points(dimension, 4, 12, 20))
    return undirected(points, draw(links(len(points), 30, 90)))


@st.composite
def medium_directed(draw: st.DrawFn, dimension: int) -> DirectedGeometricGraph:
    """Medium, directed: each edge's two arcs, then each arc removed with probability 0.3."""
    graph = draw(medium(dimension)).to_directed()
    removed = st.sampled_from([False] * 7 + [True] * 3)
    for u, v in list(graph.arcs()):
        if draw(removed):
            graph.remove_arc(u, v)
    return graph


@st.composite
def grid(draw: st.DrawFn, dimension: int) -> GeometricGraph:
    """Grid: up to 20 distinct points of [−4, 4]² with up to 80 random edges (2D), or up to 40
    points of [−3, 3]^d with up to 300 (from 3D). Many edges per vertex, so the indexes search
    rather than scan. Each graph is also scaled by 2^40: no result may change."""
    if dimension == 2:
        side, most_points, most_edges = 4, 20, 80
    else:
        side, most_points, most_edges = 3, 40, 300
    points = draw(distinct_points(dimension, side, 1, most_points))
    scale = draw(st.sampled_from([1, 2**40]))
    scaled = [tuple(x * scale for x in p) for p in points]
    return undirected(scaled, draw(links(len(points), 0, most_edges)))


@st.composite
def hub(draw: st.DrawFn, dimension: int) -> GeometricGraph:
    """Hub: vertex 0 at the origin with 20 to 80 neighbors at random points of [−1000, 1000]^d,
    and up to 20 more vertices as beacons. Deep trees and few ties. Points and edges the graph
    rejects are skipped."""
    point = st.tuples(*[st.integers(-1000, 1000)] * dimension)
    neighbor_points = draw(sized_lists(point, 20, 80))
    beacon_points = draw(sized_lists(point, 1, 20))
    graph = GeometricGraph(dimension, 0)
    graph.add_vertex(*[0] * dimension)
    neighbors = []
    for p in neighbor_points:
        with suppress(GraphValidationError):
            neighbors.append(graph.add_vertex(*p))
    for p in beacon_points:
        with suppress(GraphValidationError):
            graph.add_vertex(*p)
    for v in neighbors:
        with suppress(GraphValidationError):
            graph.add_edge(0, v)
    return graph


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
