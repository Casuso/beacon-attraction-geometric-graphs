"""Components and reachability (MODEL.md §2, M4): attraction never leaves a component, so the
kernels and the covers work one component at a time."""

from collections.abc import Iterator, Sequence

from beacon_attraction._graph.view import GraphView


def component(view: GraphView, start: int) -> list[int]:
    """The component of ``start``, in no particular order: its connected component, or in a
    directed graph its weakly connected one (the arcs taken either way)."""
    found: set[int] = set()
    add_reachable(view, start, forward=True, backward=view.directed, found=found)
    return list(found)


def components(view: GraphView) -> Iterator[list[int]]:
    """Every component, each with its vertices ascending, in the order of their smallest vertex."""
    found = [False] * view.vertex_count
    for v in range(view.vertex_count):
        if found[v]:
            continue
        vertices = sorted(component(view, v))
        for u in vertices:
            found[u] = True
        yield vertices


def add_reachable(
    view: GraphView, start: int, forward: bool, backward: bool, found: set[int]
) -> None:
    """Adds ``start`` to ``found``, which does not hold it yet, with every vertex it reaches
    through vertices not in it: along the arcs when ``forward``, against them when ``backward``,
    or both ways (in an undirected graph the two are the same)."""
    found.add(start)
    stack = [start]
    while stack:
        u = stack.pop()
        if forward:
            _visit(view.out_neighbors[u], found, stack)
        if backward:
            _visit(view.in_neighbors[u], found, stack)


def _visit(neighbors: Sequence[int], found: set[int], stack: list[int]) -> None:
    for v in neighbors:
        if v not in found:
            found.add(v)
            stack.append(v)
