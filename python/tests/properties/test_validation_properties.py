"""Validation (conformance/PROPERTIES.md, "Validation"; MODEL.md §2, M2), on the "Operations"
recipe: random sequences of operations on small grids, where collinear triples and coincidences
are frequent.

An independent brute force decides which violations each operation must report: those of the
graph it would make, from the definition, with the ``|r|²|s|² = (r·s)²`` form of collinearity
(the library uses 2×2 minors). None means the operation is accepted. Removing a vertex is never
rejected; the operations after it are checked against the graph it leaves, renumbered, which
tests that the validator follows.
"""

from dataclasses import dataclass, field
from decimal import Decimal

import pytest
from hypothesis import given
from hypothesis import strategies as st

from beacon_attraction import (
    CoincidentVertices,
    DirectedGeometricGraph,
    GeometricGraph,
    GraphValidationError,
    SelfLoop,
    VertexInsideSegment,
    Violation,
)
from tests.support.graphs import sized_lists

type Point = tuple[int, ...]

# (dimension, decimals, spacing): round data at six decimals is spacing 10⁶.
SETTINGS = [(2, 0, 1), (3, 0, 1), (2, 0, 6), (3, 0, 6), (2, 6, 10**6), (3, 6, 10**6)]


@dataclass
class Model:
    """A plain model of the graph: its scaled positions and its links."""

    points: list[Point] = field(default_factory=list)
    links: set[tuple[int, int]] = field(default_factory=set)
    directed: bool = False

    def segments(self) -> set[tuple[int, int]]:
        return {(min(u, v), max(u, v)) for u, v in self.links}


def inside(w: Point, u: Point, v: Point) -> bool:
    """MODEL.md M2, from the definition: collinear and strictly between."""
    uv = [b - a for a, b in zip(u, v, strict=True)]
    uw = [c - a for a, c in zip(u, w, strict=True)]
    dot_uv_uw = sum(x * y for x, y in zip(uv, uw, strict=True))
    collinear = sum(x * x for x in uv) * sum(y * y for y in uw) == dot_uv_uw**2
    return collinear and 0 < dot_uv_uw < sum(x * x for x in uv)


def vertex_violations(model: Model, vertex: int, position: Point) -> set[Violation]:
    """What a vertex at ``position`` would violate: coincidences and the segments it is not an
    endpoint of."""
    violations: set[Violation] = set()
    for other, point in enumerate(model.points):
        if other != vertex and point == position:
            violations.add(CoincidentVertices(min(other, vertex), max(other, vertex)))
    for u, v in model.segments():
        if vertex not in (u, v) and inside(position, model.points[u], model.points[v]):
            violations.add(VertexInsideSegment(vertex, (u, v)))
    return violations


def segment_violations(model: Model, u: int, v: int, pu: Point, pv: Point) -> set[Violation]:
    """What the segment from ``pu`` to ``pv`` would violate: the vertices inside it."""
    return {
        VertexInsideSegment(w, (min(u, v), max(u, v)))
        for w, point in enumerate(model.points)
        if w not in (u, v) and inside(point, pu, pv)
    }


def text(scaled: int, decimals: int) -> str:
    """A scaled coordinate as the input string of its original value."""
    return f"{scaled}e-{decimals}"


def coordinates(spacing: int) -> st.SearchStrategy[int]:
    """Mostly on a grid of the given spacing, sometimes anywhere between, which makes the
    graph's lattice finer (MODEL.md §2, "A coarser lattice")."""
    on_grid = st.integers(-3, 3).map(lambda n: n * spacing)
    anywhere = st.integers(-3 * spacing, 3 * spacing)
    return st.one_of(on_grid, on_grid, on_grid, on_grid, on_grid, on_grid, anywhere)


def operations(dimension: int, spacing: int, arcs: bool) -> st.SearchStrategy[list[tuple]]:  # type: ignore[type-arg]
    point = st.tuples(*[coordinates(spacing)] * dimension)
    ids = st.integers(0, 3) if arcs else st.integers(0, 9)
    add_vertex = st.tuples(st.just("vertex"), point)
    add_link = st.tuples(st.just("link"), ids, ids, st.booleans())
    move = st.tuples(st.just("move"), st.integers(0, 9), point)
    remove = st.tuples(st.just("remove"), ids, ids)
    removals = [remove] * (4 if arcs else 1)
    remove_vertex = st.tuples(st.just("remove_vertex"), st.integers(0, 9))
    return sized_lists(
        st.one_of(*[add_vertex] * 4, *[add_link] * 5, *[move] * 2, *removals, remove_vertex), 1, 30
    )


def run(dimension: int, decimals: int, ops: list[tuple], directed: bool) -> None:  # type: ignore[type-arg]
    graph: GeometricGraph | DirectedGeometricGraph
    graph = (
        DirectedGeometricGraph(dimension, decimals)
        if directed
        else GeometricGraph(dimension, decimals)
    )
    model = Model(directed=directed)
    for op in ops:
        expected: set[Violation] = set()
        before = (list(model.points), set(model.links))
        try:
            match op:
                case ("vertex", position):
                    expected = vertex_violations(model, len(model.points), position)
                    graph.add_vertex(*(text(x, decimals) for x in position))
                    model.points.append(position)
                case ("link", u, v, both_ways):
                    if u >= len(model.points) or v >= len(model.points):
                        continue
                    expected = link_violations(model, u, v)
                    add_links(graph, model, u, v, both_ways and directed)
                case ("move", vertex, position):
                    if vertex >= len(model.points):
                        continue
                    expected = move_violations(model, vertex, position)
                    graph.move_vertex(vertex, *(text(x, decimals) for x in position))
                    model.points[vertex] = position
                case ("remove", u, v):
                    if u >= len(model.points) or v >= len(model.points):
                        continue
                    removed = remove_link(graph, u, v)
                    assert removed == (link(model, u, v) in model.links)
                    model.links.discard(link(model, u, v))
                case ("remove_vertex", vertex):
                    if vertex >= len(model.points):
                        continue
                    graph.remove_vertex(vertex)
                    model.points.pop(vertex)
                    model.links = without(model.links, vertex)
            assert not expected, f"{op} was accepted, but should report {expected}"
        except GraphValidationError as error:
            assert set(error.violations) == expected
            assert len(error.violations) == len(expected), "a violation reported twice"
            model.points, model.links = before
        assert_same(graph, model, decimals)


def without(links: set[tuple[int, int]], removed: int) -> set[tuple[int, int]]:
    """The links once ``removed`` is gone (MODEL.md §2, "Removing a vertex"): its own go, and every
    id above it takes the id one below its own."""

    def shifted(v: int) -> int:
        return v - 1 if v > removed else v

    return {(shifted(u), shifted(v)) for u, v in links if removed not in (u, v)}


def link(model: Model, u: int, v: int) -> tuple[int, int]:
    if model.directed:
        return (u, v)
    return (min(u, v), max(u, v))


def link_violations(model: Model, u: int, v: int) -> set[Violation]:
    if u == v:
        return {SelfLoop(u)}
    if link(model, u, v) in model.links:
        return set()
    if (min(u, v), max(u, v)) in model.segments():
        return set()  # an arc beside its opposite arc: the segment is already valid
    return segment_violations(model, u, v, model.points[u], model.points[v])


def add_links(
    graph: GeometricGraph | DirectedGeometricGraph, model: Model, u: int, v: int, both_ways: bool
) -> None:
    if isinstance(graph, GeometricGraph):
        changed = graph.add_edge(u, v)
    else:
        changed = graph.add_arc(u, v)
    assert changed == (link(model, u, v) not in model.links)
    model.links.add(link(model, u, v))
    if both_ways and isinstance(graph, DirectedGeometricGraph):
        changed = graph.add_arc(v, u)  # its segment exists now: never rejected
        assert changed == ((v, u) not in model.links)
        model.links.add((v, u))


def remove_link(graph: GeometricGraph | DirectedGeometricGraph, u: int, v: int) -> bool:
    if isinstance(graph, GeometricGraph):
        return graph.remove_edge(u, v)
    return graph.remove_arc(u, v)


def move_violations(model: Model, vertex: int, position: Point) -> set[Violation]:
    violations = vertex_violations(model, vertex, position)
    for u, v in model.segments():
        if vertex in (u, v):
            other = v if u == vertex else u
            for w, point in enumerate(model.points):
                if w not in (vertex, other) and inside(point, position, model.points[other]):
                    violations.add(VertexInsideSegment(w, (u, v)))
    return violations


def assert_same(
    graph: GeometricGraph | DirectedGeometricGraph, model: Model, decimals: int
) -> None:
    """The graph has the model's positions, in order, and its links."""
    assert graph.vertex_count == len(model.points)
    for v, point in enumerate(model.points):
        assert graph.coordinates(v) == tuple(Decimal(text(x, decimals)) for x in point)
    if isinstance(graph, GeometricGraph):
        assert set(graph.edges()) == model.links
    else:
        assert set(graph.arcs()) == model.links


@pytest.mark.parametrize(("dimension", "decimals", "spacing"), SETTINGS)
def test_every_operation_reports_exactly_the_violations_of_the_graph_it_would_make(
    dimension: int, decimals: int, spacing: int
) -> None:
    @given(operations(dimension, spacing, arcs=False))
    def check(ops: list[tuple]) -> None:  # type: ignore[type-arg]
        run(dimension, decimals, ops, directed=False)

    check()


@pytest.mark.parametrize(("dimension", "decimals", "spacing"), SETTINGS)
def test_every_arc_operation_reports_exactly_the_violations_of_the_graph_it_would_make(
    dimension: int, decimals: int, spacing: int
) -> None:
    @given(operations(dimension, spacing, arcs=True))
    def check(ops: list[tuple]) -> None:  # type: ignore[type-arg]
        run(dimension, decimals, ops, directed=True)

    check()
