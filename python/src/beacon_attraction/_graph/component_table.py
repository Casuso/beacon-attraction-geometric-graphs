"""The components of a graph, which ``components()`` gives and a frozen copy keeps: the counterpart
of C#'s ``ComponentTable``."""

from bisect import bisect_left
from collections.abc import Sequence

from beacon_attraction._graph import components
from beacon_attraction._graph.view import GraphView


class ComponentTable:
    """The components of a graph (MODEL.md §6, "Components"): the number of each vertex's
    component, and the vertices of each component. A component is a connected component, or in
    a directed graph a weakly connected one (the arcs taken either way). ``components()`` gives
    a frozen copy's own table, which it finds once and keeps (MODEL.md §9), and builds a new one
    from a mutable graph on each call, which later changes to the graph leave as it was. Not
    created directly.

    The components are numbered from 0, in the order of their smallest vertex, and the table is
    read by component number: ``component_number`` gives a vertex's, and ``component_vertices``
    gives a component's vertices, ascending. Two vertices are in the same component exactly
    when their numbers are equal, and the graph is connected when it has one component.

    The table also keeps the vertices reached by all of each component, those that every vertex
    of it reaches, for the kernel queries: ``_reached_by_all_of`` and ``_is_reached_by_all``,
    internal.

    Each component keeps its vertices in a tuple of its own, which the table returns itself: a
    tuple cannot change, so the caller gets it with no copy, and copies it only if it needs a
    list of its own. (C# packs every component into one array and returns views of it; in
    Python a slice of a tuple is a copy, so each component has its own tuple instead.)

    In a directed graph, the vertices reached by all of a component are its sink part (its
    strongly connected part that no arc leaves, MODEL.md §6, result 5) when it has just one, and
    none when it has two or more, since nothing outside a sink part is reached from inside it.
    In an undirected graph every vertex of a component reaches every other, so all its vertices
    are reached by all: there both are the same tuple, as for a directed component that is
    strongly connected.

    For example, the directed graph with the arcs ``0→2``, ``2→5``, ``5→2``, ``1→4``, ``6→3`` and
    ``6→7`` has three components. The third has two sink parts, ``{3}`` and ``{7}``, so none of its
    vertices is reached by all::

        component_of   = (0, 1, 0, 2, 1, 0, 2, 2)
        vertices       = ((0, 2, 5), (1, 4), (3, 6, 7))
        reached_by_all = ((2, 5), (4,), ())

    Vertex 6 is in component 2, whose vertices are ``(3, 6, 7)``, and none of them is reached by
    all.
    """

    __slots__ = ("_component_of", "_reached_by_all", "_vertices")

    def __init__(self, view: GraphView) -> None:
        """Finds the components of ``view`` in ``O(V + E)``: one graph search per component, and
        in a directed graph three more for the vertices reached by all of it."""
        # Number the components in the order of their smallest vertex: the search from each
        # vertex not numbered yet finds its whole component. The numbers are the search's own
        # marks: -1 for a vertex not found yet.
        component_of = [-1] * view.vertex_count
        count = 0
        for v in range(view.vertex_count):
            if component_of[v] >= 0:
                continue
            _number_component(view, v, count, component_of)
            count += 1

        # Each component's vertices: every vertex, in increasing order, appended to its
        # component's list, so each list is ascending.
        vertices: list[list[int]] = [[] for _ in range(count)]
        for v, number in enumerate(component_of):
            vertices[number].append(v)

        self._component_of = tuple(component_of)
        self._vertices = tuple(map(tuple, vertices))
        self._reached_by_all = self._vertices
        if view.directed:
            self._reached_by_all = _find_reached_by_all(view, self._vertices)

    @property
    def component_count(self) -> int:
        """The number of components; they are numbered from 0 to this, exclusive."""
        return len(self._vertices)

    def component_number(self, vertex: int) -> int:
        """The number of the component of ``vertex``. Raises ``IndexError`` when there is no such
        vertex."""
        if not 0 <= vertex < len(self._component_of):
            raise IndexError(
                f"There is no vertex {vertex}; the graph has {len(self._component_of)}."
            )
        return self._component_of[vertex]

    def component_vertices(self, component_number: int) -> tuple[int, ...]:
        """The vertices of component ``component_number``, ascending: the table's own tuple.
        Raises ``IndexError`` when there is no such component."""
        if not 0 <= component_number < len(self._vertices):
            raise IndexError(
                f"There is no component {component_number}; the graph has {len(self._vertices)}."
            )
        return self._vertices[component_number]

    def _reached_by_all_of(self, component_number: int) -> tuple[int, ...]:
        """The vertices that every vertex of component ``component_number`` reaches, ascending:
        the table's own tuple."""
        return self._reached_by_all[component_number]

    def _is_reached_by_all(self, vertex: int) -> bool:
        """Whether every vertex of its component reaches ``vertex``: a binary search of the
        component's tuple."""
        component_number = self._component_of[vertex]
        reached_by_all = self._reached_by_all[component_number]
        i = bisect_left(reached_by_all, vertex)
        return i < len(reached_by_all) and reached_by_all[i] == vertex


def _number_component(view: GraphView, start: int, number: int, component_of: list[int]) -> None:
    """Gives ``number`` to every vertex of the component of ``start``, which has none yet: a
    graph search, the arcs taken either way, whose marks are the numbers."""
    component_of[start] = number
    stack = [start]
    while stack:
        u = stack.pop()
        _number_neighbors(view.out_neighbors[u], number, component_of, stack)
        if view.directed:
            _number_neighbors(view.in_neighbors[u], number, component_of, stack)


def _number_neighbors(
    neighbors: Sequence[int], number: int, component_of: list[int], stack: list[int]
) -> None:
    for v in neighbors:
        if component_of[v] < 0:
            component_of[v] = number
            stack.append(v)


def _find_reached_by_all(
    view: GraphView, vertices: tuple[tuple[int, ...], ...]
) -> tuple[tuple[int, ...], ...]:
    """The vertices reached by all of every component of a directed graph, each found by
    ``components.reached_by_all``. The components share no vertex, so three sets serve the
    searches of all of them. A component whose vertices are all reached by all keeps one tuple
    for both."""
    found: set[int] = set()
    reaching_last: set[int] = set()
    reached_from_last: set[int] = set()
    result: list[tuple[int, ...]] = []
    for component in vertices:
        reached_by_all = components.reached_by_all(
            view, component, found, reaching_last, reached_from_last
        )
        if len(reached_by_all) == len(component):
            reached_by_all = component
        result.append(reached_by_all)
    return tuple(result)
