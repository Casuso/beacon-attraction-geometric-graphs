"""The four attraction queries (MODEL.md §6): a path, the tree of a vertex, the beacon's tree, and
the forest. They share one steepest step, and their results agree: every path is the branch of
its vertex's tree, and every tree is a tree of the forest."""

from collections.abc import Callable, MutableMapping

from beacon_attraction._attraction.results import (
    AttractionEnd,
    AttractionForest,
    AttractionPath,
    AttractionTree,
    BeaconEnd,
    DeadPointEnd,
    DeadVertexEnd,
    StuckReason,
)
from beacon_attraction._graph.view import GraphView
from beacon_attraction._indexes.precomputed import PrecomputedIndex
from beacon_attraction._indexes.search import NeighborSearch
from beacon_attraction._indexes.steps import Step, StepKind
from beacon_attraction._numerics.vectors import direction, dot


def path(view: GraphView, beacon: int, vertex: int) -> AttractionPath:
    """The path of ``vertex``: its steepest steps, from it to its end."""
    search = view.index.search(beacon)
    motion, step = _follow(search, vertex, known=None)
    end = _end_for(view, beacon, motion[-1], step)
    return AttractionPath(beacon, tuple(motion), end)


def tree(view: GraphView, beacon: int, vertex: int) -> AttractionTree:
    """The tree ``vertex`` belongs to: up its path to the end, then a reverse search down from
    that end. The steps computed on the way up are kept, so the search reuses them."""
    search = view.index.search(beacon)
    known = _step_cache(view)
    motion, step = _follow(search, vertex, known)
    end = _end_for(view, beacon, motion[-1], step)
    return _reverse_search(view, search, beacon, end, known)


def beacon_tree(view: GraphView, beacon: int) -> AttractionTree:
    """The beacon's tree, whose vertices are the attracted set ``A_V(b)``: a reverse search from
    the beacon, at most ``O(E)``."""
    search = view.index.search(beacon)
    return _reverse_search(view, search, beacon, BeaconEnd(beacon), _step_cache(view))


def forest(view: GraphView, beacon: int) -> AttractionForest:
    """Every vertex's next vertex and end: one steepest step per vertex, ``O(E)``."""
    search = view.index.search(beacon)
    steps = [search.steepest(v) for v in range(view.vertex_count)]
    nexts = [next_vertex if kind is StepKind.MOVES else -1 for kind, next_vertex in steps]

    # Each vertex's end: follow its path to a vertex whose end is known, or to where it ends, and
    # give every vertex passed the same end. The beacon's end is index 0. Going up the ids, the
    # first vertex met in a tree is its smallest, so the other ends get their indices in the
    # order of their trees' smallest vertices.
    ends: list[AttractionEnd] = [BeaconEnd(beacon)]
    end_index = [-1] * view.vertex_count
    end_index[beacon] = 0
    dead_points: dict[tuple[int, int], int] = {}  # both endpoints of a segment share its dead point

    def new_end(u: int) -> int:
        kind, next_vertex = steps[u]
        if kind is StepKind.DEAD_POINT:
            segment = (min(u, next_vertex), max(u, next_vertex))
            shared = dead_points.get(segment)
            if shared is not None:
                return shared
            dead_points[segment] = len(ends)
        ends.append(_end_for(view, beacon, u, steps[u]))
        return len(ends) - 1

    for v in range(view.vertex_count):
        if end_index[v] >= 0:
            continue
        passed = []
        u = v
        while end_index[u] < 0 and nexts[u] >= 0:
            passed.append(u)
            u = nexts[u]
        if end_index[u] < 0:
            end_index[u] = new_end(u)  # u is where the path ends, and its end is new
        for w in passed:
            end_index[w] = end_index[u]

    return AttractionForest(beacon, tuple(ends), tuple(nexts), tuple(end_index))


def _step_cache(view: GraphView) -> dict[int, Step] | None:
    """Where a tree keeps the steps it computes, so that it computes each once; ``None`` for a
    precomputed copy, whose steps are lookups already, cheaper than the cache."""
    if isinstance(view.index, PrecomputedIndex):
        return None
    return {}


def _follow(
    search: NeighborSearch, vertex: int, known: MutableMapping[int, Step] | None
) -> tuple[list[int], Step]:
    """Follows the steps from ``vertex`` while it moves: the vertices in the order visited, and
    the step that ends the motion. The distance to the beacon strictly decreases, so no vertex
    repeats. ``known``, if given, keeps each step computed."""
    motion = [vertex]
    step = search.steepest(vertex)
    if known is not None:
        known[vertex] = step
    while step[0] is StepKind.MOVES:
        motion.append(step[1])
        step = search.steepest(step[1])
        if known is not None:
            known[motion[-1]] = step
    return motion, step


def _end_for(view: GraphView, beacon: int, last: int, step: Step) -> AttractionEnd:
    """The end of a motion whose last vertex is ``last``, which stops with ``step``."""
    kind, next_vertex = step
    match kind:
        case StepKind.AT_BEACON:
            return BeaconEnd(last)
        case StepKind.TIE:
            return DeadVertexEnd(last, StuckReason.TIE)
        case StepKind.NO_DESCENT:
            return DeadVertexEnd(last, StuckReason.NO_DESCENT)
        case StepKind.DEAD_POINT:
            return _dead_point_end(view, beacon, last, next_vertex)
    raise ValueError("A step that moves does not end a motion.")


def _dead_point_end(view: GraphView, beacon: int, u: int, v: int) -> DeadPointEnd:
    """The dead point on the segment from ``u`` toward ``v``: the foot of the perpendicular from
    the beacon, ``f = (m·u + n·uv) / m`` with P3's integers ``n = ub·uv`` and ``m = |uv|²``."""
    pu = view.coordinates[u]
    uv = direction(pu, view.coordinates[v])
    ub = direction(pu, view.coordinates[beacon])
    n, m = dot(ub, uv), dot(uv, uv)
    numerators = [m * x + n * component for x, component in zip(pu, uv, strict=True)]
    return DeadPointEnd((min(u, v), max(u, v)), view.precision.to_fractions(numerators, m))


def _reverse_search(
    view: GraphView,
    search: NeighborSearch,
    beacon: int,
    end: AttractionEnd,
    known: dict[int, Step] | None,
) -> AttractionTree:
    """Every vertex that ends at ``end``, with its next vertex: a search down from the end, level
    by level. An in-neighbor ``v`` of a tree vertex ``u`` joins the tree with next vertex ``u``
    when its step moves to ``u``. A vertex's step never changes, so it joins at most once.
    ``known`` holds the steps already computed, and the search adds the ones it computes; with
    ``None`` it looks every step up in the search instead."""
    step_of: Callable[[int], Step] = search.steepest
    if known is not None:
        cache = known

        def step_of(v: int) -> Step:  # computed once, then kept
            step = cache.get(v)
            if step is None:
                step = search.steepest(v)
                cache[v] = step
            return step

    # The tree's vertices with their next vertices, in the order found; the first level is the
    # vertices directly under the end, whose paths end there (-1).
    level = _under_end(end, step_of)
    vertices = list(level)
    nexts = [-1] * len(level)
    in_neighbors = view.in_neighbors
    while level:
        children = []
        for u in level:
            for v in in_neighbors[u]:
                kind, next_vertex = step_of(v)
                if kind is StepKind.MOVES and next_vertex == u:
                    children.append(v)
                    vertices.append(v)
                    nexts.append(u)
        level = children

    order = sorted(range(len(vertices)), key=vertices.__getitem__)
    return AttractionTree(
        beacon, end, tuple(vertices[i] for i in order), tuple(nexts[i] for i in order)
    )


def _under_end(end: AttractionEnd, step_of: Callable[[int], Step]) -> list[int]:
    """The vertices directly under ``end``: the beacon or the dead vertex itself, or the
    endpoints that slide into the dead point (one or two)."""
    match end:
        case BeaconEnd(vertex) | DeadVertexEnd(vertex, _):
            return [vertex]
        case DeadPointEnd((u, v), _):
            under = []
            for p, q in ((u, v), (v, u)):
                kind, next_vertex = step_of(p)
                if kind is StepKind.DEAD_POINT and next_vertex == q:
                    under.append(p)
            return under
    raise ValueError(f"Unknown end {end!r}.")
