"""Components and reachability (MODEL.md §2, M4): attraction never leaves a component, so the
kernels and the covers work one component at a time. A frozen copy finds its components once and
keeps them (``ComponentTable``); a mutable graph searches them on each call."""

from collections.abc import Iterator, Sequence

from beacon_attraction._graph.view import GraphView


def component(view: GraphView, start: int) -> Sequence[int]:
    """The component of ``start``: its connected component, or in a directed graph its weakly
    connected one (the arcs taken either way). A frozen copy gives the tuple it keeps,
    ascending, with no copy; a mutable graph searches it, and gives its vertices in no
    particular order."""
    kept = view.kept_components
    if kept is not None:
        component_number = kept.component_number(start)
        return kept.component_vertices(component_number)
    found: set[int] = set()
    return add_reachable(view, start, forward=True, backward=view.directed, found=found)


def components(view: GraphView) -> Iterator[Sequence[int]]:
    """Every component, each with its vertices ascending, in the order of their smallest vertex.
    A frozen copy gives the tuples it keeps, with no copy."""
    kept = view.kept_components
    if kept is not None:
        yield from map(kept.component_vertices, range(kept.component_count))
        return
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
) -> list[int]:
    """Adds ``start`` to ``found``, which does not hold it yet, with every vertex it reaches
    through vertices not in it: along the arcs when ``forward``, against them when ``backward``,
    or both ways (in an undirected graph the two are the same). Returns the vertices it added,
    ``start`` first."""
    found.add(start)
    reached = [start]
    # A breadth-first search whose queue is the list itself: it grows as it is read.
    for u in reached:
        if forward:
            _visit(view.out_neighbors[u], found, reached)
        if backward:
            _visit(view.in_neighbors[u], found, reached)
    return reached


def reached_by_all(
    view: GraphView,
    vertices: Sequence[int],
    found: set[int],
    reaching_last: set[int],
    reached_from_last: set[int],
) -> tuple[int, ...]:
    """The vertices of ``vertices``, a weakly connected component of a directed graph, that every
    vertex of it reaches, ascending: its strongly connected part that no arc leaves (its sink
    part, MODEL.md §6, result 5), when it has just one; otherwise none.

    The component is searched backward, against the arcs, from each vertex not found yet. If
    some vertex ``m`` is reached by every vertex, the last search starts at one too: the search
    that finds ``m`` starts at a vertex that ``m`` reaches, which every vertex then reaches, so
    that search finds every vertex not found before. One more backward search tells whether
    every vertex reaches that start. If so, the vertices that every vertex reaches are those the
    start reaches: each of them reaches the start back, so they are its strongly connected part.
    Three searches, linear in the component's size (MODEL.md §9).

    Each search marks what it finds in a set of its own: ``found``, ``reaching_last`` and
    ``reached_from_last``, which must hold no vertex of the component yet. A search never leaves
    the component, so a caller that runs this on every component of a graph can pass the same
    three sets for all of them.
    """
    last = vertices[0]
    for v in vertices:
        if v not in found:
            last = v
            add_reachable(view, v, forward=False, backward=True, found=found)
    reaching = add_reachable(view, last, forward=False, backward=True, found=reaching_last)
    if len(reaching) < len(vertices):
        return ()  # two or more parts that no arc leaves
    part = add_reachable(view, last, forward=True, backward=False, found=reached_from_last)
    return tuple(sorted(part))


def _visit(neighbors: Sequence[int], found: set[int], reached: list[int]) -> None:
    for v in neighbors:
        if v not in found:
            found.add(v)
            reached.append(v)
