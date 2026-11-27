"""The kernels (conformance/PROPERTIES.md, "Attraction and kernels"; MODEL.md §6): the vertex kernel
and each component kernel are exactly the vertices whose attracted set is the whole graph, or the
whole component, and the yes-or-no queries agree. Checked on random small graphs, undirected and
directed, against attracted sets and components computed here independently."""

import pytest
from hypothesis import given

from beacon_attraction import AttractionGraph, DirectedGraph, GeometricGraph
from tests.support.graphs import small, small_directed


def components_by_vertex(graph: AttractionGraph) -> list[frozenset[int]]:
    """Each vertex's component, with the links taken either way (MODEL.md M4)."""
    links: list[tuple[int, int]]
    if isinstance(graph, DirectedGraph):
        links = list(graph.arcs())
    else:
        assert isinstance(graph, GeometricGraph)
        links = list(graph.edges())
    joined: dict[int, set[int]] = {v: set() for v in range(graph.vertex_count)}
    for u, v in links:
        joined[u].add(v)
        joined[v].add(u)
    result: list[frozenset[int]] = []
    for v in range(graph.vertex_count):
        seen, stack = {v}, [v]
        while stack:
            for w in joined[stack.pop()]:
                if w not in seen:
                    seen.add(w)
                    stack.append(w)
        result.append(frozenset(seen))
    return result


def check_kernels_follow_the_definition(graph: AttractionGraph) -> None:
    n = graph.vertex_count
    attracted = [frozenset(graph.attraction_beacon_tree(b).vertices) for b in range(n)]
    everything = frozenset(range(n))
    component = components_by_vertex(graph)

    assert graph.kernel() == tuple(b for b in range(n) if attracted[b] == everything)
    for v in range(n):
        assert graph.is_in_kernel(v) is (attracted[v] == everything)
        assert graph.component_kernel(v) == tuple(
            b for b in sorted(component[v]) if attracted[b] == component[v]
        )
        assert graph.is_in_component_kernel(v) is (attracted[v] == component[v])


@pytest.mark.parametrize("dimension", [2, 3])
def test_kernels_follow_the_definition(dimension: int) -> None:
    given(small(dimension))(check_kernels_follow_the_definition)()


@pytest.mark.parametrize("dimension", [2, 3])
def test_kernels_follow_the_definition_directed(dimension: int) -> None:
    given(small_directed(dimension))(check_kernels_follow_the_definition)()
