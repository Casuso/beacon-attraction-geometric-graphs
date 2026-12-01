"""The vertex kernel of a graph and of a component (MODEL.md §6, §9), by the early-exit test:
``b`` is in the kernel when every other vertex (of the graph, or of its component) has a steepest
step that reaches its neighbor (MODEL.md §6, result 3). No tree is built.

In a directed graph, a kernel vertex must be reached by every vertex, which only the vertices
of one strongly connected part can be, so the kernels test only the vertices reached by all of
the component: its kernel candidates (MODEL.md §6, result 5).

A frozen copy keeps its components and the vertices reached by all of each (``ComponentTable``),
so its kernel queries make no graph search, and the single tests return ``False`` at once for a
beacon that is not a candidate. A mutable graph searches its components on each call.
"""

from collections.abc import Iterable, Sequence

from beacon_attraction._graph.components import component, reached_by_all
from beacon_attraction._graph.view import GraphView, by_out_degree
from beacon_attraction._indexes.search import NeighborSearch
from beacon_attraction._indexes.steps import StepKind
from beacon_attraction._kernel.witness_order import WitnessOrder


def kernel(view: GraphView) -> tuple[int, ...]:
    """The vertex kernel, ascending: empty when the graph is disconnected, or when no vertex is
    reached from every vertex."""
    if view.vertex_count == 0:
        return ()
    vertices = component(view, 0)
    if len(vertices) < view.vertex_count:
        return ()  # disconnected (M4)
    return _kernel(view, vertices)


def component_kernel(view: GraphView, vertex: int) -> tuple[int, ...]:
    """The kernel of the component containing ``vertex``, ascending: the component treated as a
    graph of its own, since attraction never leaves it."""
    return _kernel(view, component(view, vertex))


def is_in_kernel(view: GraphView, beacon: int) -> bool:
    """Whether ``beacon`` is in the vertex kernel. It needs no connectivity check: a vertex with
    no path to the beacon cannot step closer, so the test fails on its own (MODEL.md §9). With
    kept components, ``False`` at once when the graph is disconnected or some vertex does not
    reach the beacon."""
    kept = view.kept_components
    if kept is not None and (kept.component_count > 1 or not kept._is_reached_by_all(beacon)):
        return False  # disconnected, or some vertex does not reach the beacon
    return _passes(view.index.search(beacon), beacon, view.vertices_by_out_degree())


def is_in_component_kernel(view: GraphView, beacon: int) -> bool:
    """Whether ``beacon`` is in the kernel of its own component. With kept components, ``False``
    at once when some vertex of its component does not reach the beacon."""
    kept = view.kept_components
    if kept is not None and not kept._is_reached_by_all(beacon):
        return False  # some vertex of its component does not reach the beacon
    witnesses = by_out_degree(view.out_neighbors, component(view, beacon))
    return _passes(view.index.search(beacon), beacon, witnesses)


def smallest_kernel_vertex(view: GraphView, vertices: Sequence[int]) -> int:
    """The smallest vertex in the kernel of the component ``vertices``, or -1 when its kernel is
    empty. The candidates are tested in ascending order, and the first that passes is the
    answer: the rest are not tested. Each candidate tries the witnesses in their order by
    out-degree; a move-to-front order would cost graph-sized lists, which a small component of a
    large graph should not pay."""
    witnesses = _witnesses(view, vertices)
    for candidate in sorted(_candidates(view, vertices)):
        if _passes(view.index.search(candidate), candidate, witnesses):
            return candidate
    return -1


def _kernel(view: GraphView, vertices: Sequence[int]) -> tuple[int, ...]:
    """The kernel of the component ``vertices``: its candidates get the early-exit test, with the
    witnesses in move-to-front order. The order changes the number of steps, not the result."""
    candidates = _candidates(view, vertices)
    order = WitnessOrder(_witnesses(view, vertices))
    inside = [b for b in candidates if _passes_in_order(view.index.search(b), b, order)]
    return tuple(sorted(inside))


def _passes(search: NeighborSearch, beacon: int, witnesses: Iterable[int]) -> bool:
    """The early-exit test for ``beacon``: no witness fails."""
    return not any(_fails(search, beacon, v) for v in witnesses)


def _passes_in_order(search: NeighborSearch, beacon: int, order: WitnessOrder) -> bool:
    """The early-exit test, witnesses in move-to-front order: the witness that eliminates the
    beacon moves to the front."""
    v = order.first
    while v >= 0:
        if _fails(search, beacon, v):
            order.move_to_front(v)
            return False
        v = order.next(v)
    return True


def _fails(search: NeighborSearch, beacon: int, v: int) -> bool:
    """Whether witness ``v`` keeps ``beacon`` out of the kernel: its steepest step does not reach a
    neighbor."""
    return v != beacon and search.steepest(v)[0] is not StepKind.MOVES


def _witnesses(view: GraphView, vertices: Sequence[int]) -> Sequence[int]:
    """The vertices of a component by out-degree, fewest first: their dead zones are the largest
    (MODEL.md §9). The whole graph's order is the graph's own (a frozen copy keeps it)."""
    if len(vertices) == view.vertex_count:
        return view.vertices_by_out_degree()
    return by_out_degree(view.out_neighbors, vertices)


def _candidates(view: GraphView, vertices: Sequence[int]) -> Sequence[int]:
    """The vertices of a component that can attract all of it: those every vertex of it reaches.
    In an undirected graph that is all of it, since it is connected. A frozen directed copy
    keeps them; otherwise three graph searches find them."""
    if not view.directed:
        return vertices
    kept = view.kept_components
    if kept is not None:
        component_number = kept.component_number(vertices[0])
        return kept._reached_by_all_of(component_number)
    found: set[int] = set()
    reaching_last: set[int] = set()
    reached_from_last: set[int] = set()
    return reached_by_all(view, vertices, found, reaching_last, reached_from_last)
