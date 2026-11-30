"""The components a frozen copy keeps (conformance/PROPERTIES.md, "Frozen copies and neighbor
indexes"; MODEL.md §9, "Components") match their definition on random small graphs, and the
mutable graph's searches find the same ones. A vertex's component is every vertex joined to it,
the arcs taken either way; the vertices reached by all of a component are those of it that every
vertex of it reaches along the arcs."""

from collections.abc import Callable, Iterable

import pytest
from hypothesis import given

from beacon_attraction import DirectedGeometricGraph, GeometricGraph
from beacon_attraction._graph.components import component, components
from tests.support.graphs import small, small_directed


def reached(start: int, linked: Callable[[int], Iterable[int]]) -> set[int]:
    """Every vertex reached from ``start`` along ``linked``, ``start`` included."""
    seen, stack = {start}, [start]
    while stack:
        for w in linked(stack.pop()):
            if w not in seen:
                seen.add(w)
                stack.append(w)
    return seen


def check_kept_components_match_their_definition(
    graph: GeometricGraph | DirectedGeometricGraph,
) -> None:
    mutable = graph._view
    frozen = graph.to_frozen()._view
    table = frozen.kept_components
    assert table is not None
    assert mutable.kept_components is None

    n = graph.vertex_count
    out_neighbors, in_neighbors = mutable.out_neighbors, mutable.in_neighbors
    reached_from = [reached(u, lambda w: out_neighbors[w]) for u in range(n)]
    found: list[tuple[int, ...]] = []
    for v in range(n):
        vertices = sorted(reached(v, lambda w: [*out_neighbors[w], *in_neighbors[w]]))
        by_all = tuple(w for w in vertices if all(w in reached_from[u] for u in vertices))
        component_number = table.component_number(v)
        assert table.component_vertices(component_number) == tuple(vertices)
        assert table.reached_by_all(component_number) == by_all
        assert table.is_reached_by_all(v) is (v in by_all)
        if vertices[0] == v:
            found.append(tuple(vertices))

    # Numbered in the order of their smallest vertex.
    assert table.component_count == len(found)
    assert [table.component_vertices(c) for c in range(table.component_count)] == found

    # The mutable graph's searches find the same components.
    assert [tuple(c) for c in components(mutable)] == list(components(frozen))
    for v in range(n):
        assert sorted(component(mutable, v)) == list(component(frozen, v))


@pytest.mark.parametrize("dimension", [2, 3])
def test_kept_components_match_their_definition(dimension: int) -> None:
    given(small(dimension))(check_kept_components_match_their_definition)()


@pytest.mark.parametrize("dimension", [2, 3])
def test_kept_components_match_their_definition_directed(dimension: int) -> None:
    given(small_directed(dimension))(check_kept_components_match_their_definition)()
