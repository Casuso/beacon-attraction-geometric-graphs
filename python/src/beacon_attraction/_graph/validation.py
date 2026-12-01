"""The geometric checks of a graph (MODEL.md §2, M2 and "Validation"): coincident positions and
vertices inside segments, every decision an exact integer test."""

from collections.abc import Iterable, Sequence
from math import gcd

from beacon_attraction._graph.view import Position
from beacon_attraction._graph.violations import CoincidentVertices, VertexInsideSegment, Violation
from beacon_attraction._numerics.vectors import direction, dot


class PositionLattice:
    """The lattice, axis by axis, that holds every position a graph's vertices have had
    (MODEL.md §2, "A coarser lattice").

    On axis ``i``, each such coordinate is the first vertex's plus a multiple of ``gᵢ``, the gcd
    of their differences. A vertex strictly inside a segment sits on one of the segment's
    lattice points, so only those need to be looked up.
    """

    __slots__ = ("_origin", "_spacing")

    def __init__(self, dimension: int) -> None:
        self._origin: Position | None = None
        self._spacing = [0] * dimension  # gᵢ; 0 while every position has the origin's coordinate

    def extend(self, position: Position) -> None:
        """Makes the lattice hold ``position`` too. It only gets finer."""
        if self._origin is None:
            self._origin = position
            return
        for i, (x, o) in enumerate(zip(position, self._origin, strict=True)):
            self._spacing[i] = gcd(self._spacing[i], x - o)

    def points_inside(self, p: Position, q: Position) -> tuple[int, Position]:
        """The number of lattice points strictly inside the segment from ``p`` to ``q``, and the
        step between them: they are ``p + t·step`` for ``t = 1, 2, …``.

        One end must be on the lattice. The other may be off it (a moving vertex's new
        position), and then the points are those of a finer lattice through both ends, which
        still holds every vertex.
        """
        pq = direction(p, q)
        # On each axis, pq in units of h = gcd(g, |pq|), the spacing of the finer lattice; the
        # segment crosses m lattice cells, where m is the gcd of those units.
        m = 0
        for spacing, component in zip(self._spacing, pq, strict=True):
            h = gcd(spacing, component)
            if h != 0:
                m = gcd(m, component // h)
        if m == 0:
            return 0, pq  # p = q
        return m - 1, tuple(component // m for component in pq)


class GraphValidator:
    """The checks of one graph, against its current state.

    It keeps structures of its own over the positions and the segments, so the graph tells it
    when a vertex is added or moves, and when a segment is added or removed. A segment is where
    an edge lies, or one arc or two opposite arcs: the graph adds it with its first link and
    removes it with its last.

    A hash table of the vertices by position finds a coincident vertex, and with the lattice of
    the positions, the few vertices that can lie inside a segment: those at its lattice points.
    A vertex is checked against every segment, kept in a list of their own; a bounding-box test
    rejects most of them before the exact collinearity test.
    """

    __slots__ = ("_coordinates", "_lattice", "_segment_places", "_segments", "_vertex_at")

    def __init__(self, coordinates: Sequence[Position], dimension: int) -> None:
        self._coordinates = coordinates  # the graph's own list: it changes in place
        self._vertex_at: dict[Position, int] = {}
        self._lattice = PositionLattice(dimension)
        # Every segment, in no particular order, and the place of each one in that list, so a
        # segment is removed in O(1): the last segment takes its place.
        self._segments: list[tuple[int, int]] = []
        self._segment_places: dict[tuple[int, int], int] = {}

    def vertex_added(self, vertex: int) -> None:
        """The graph has stored a new vertex, at its position."""
        position = self._coordinates[vertex]
        self._vertex_at[position] = vertex
        self._lattice.extend(position)

    def vertex_moving(self, vertex: int) -> None:
        """A vertex is about to move: the graph still holds its old position."""
        del self._vertex_at[self._coordinates[vertex]]

    def vertex_moved(self, vertex: int) -> None:
        """A vertex has moved: the graph holds its new position."""
        self.vertex_added(vertex)

    def vertex_removed(self, vertex: int) -> None:
        """The graph has removed ``vertex``, whose segments were removed before, and the vertices
        above it have the id one below their own. The positions and the segments are kept by
        id, so both are built again. The lattice stays: it still holds every vertex."""
        self._vertex_at.clear()
        for v, position in enumerate(self._coordinates):
            self._vertex_at[position] = v
        self._segment_places.clear()
        for place, (u, w) in enumerate(self._segments):
            shifted = (u - 1 if u > vertex else u, w - 1 if w > vertex else w)
            self._segments[place] = shifted
            self._segment_places[shifted] = place

    def segment_added(self, segment: tuple[int, int]) -> None:
        """The graph has stored the first link on a new segment, smaller id first."""
        self._segment_places[segment] = len(self._segments)
        self._segments.append(segment)

    def segment_removed(self, segment: tuple[int, int]) -> None:
        """The graph has removed the last link on a segment."""
        place = self._segment_places.pop(segment)
        last = self._segments.pop()
        if last != segment:
            self._segments[place] = last
            self._segment_places[last] = place

    def check_add_vertex(self, position: Position, new_vertex: int) -> list[Violation]:
        """The violations of adding a vertex at ``position``, with id ``new_vertex``."""
        violations: list[Violation] = []
        other = self._vertex_at.get(position)
        if other is not None:
            violations.append(CoincidentVertices(other, new_vertex))
        coordinates = self._coordinates
        for u, v in self._segments:
            if inside(position, coordinates[u], coordinates[v]):
                violations.append(VertexInsideSegment(new_vertex, (u, v)))
        return violations

    def check_add_segment(self, u: int, v: int) -> list[Violation]:
        """The violations of adding the segment ``u–v``: every vertex inside it."""
        coordinates = self._coordinates
        pu, pv = coordinates[u], coordinates[v]
        segment = (min(u, v), max(u, v))
        return [
            VertexInsideSegment(w, segment)
            for w in self._candidates(pu, pv)
            if w != u and w != v and inside(coordinates[w], pu, pv)
        ]

    def check_move_vertex(
        self, vertex: int, position: Position, segment_neighbors: Iterable[int]
    ) -> list[Violation]:
        """The violations of moving ``vertex`` to ``position``; ``segment_neighbors`` are the
        other ends of its segments."""
        violations: list[Violation] = []
        other = self._vertex_at.get(position)
        if other is not None and other != vertex:
            violations.append(CoincidentVertices(min(other, vertex), max(other, vertex)))
        coordinates = self._coordinates
        # The moved vertex against the segments it is not an endpoint of.
        for u, v in self._segments:
            if vertex not in (u, v) and inside(position, coordinates[u], coordinates[v]):
                violations.append(VertexInsideSegment(vertex, (u, v)))
        # Its own segments, in their new place, against the other vertices. The candidates may
        # include the vertex itself, still at its old position.
        for u in segment_neighbors:
            pu = coordinates[u]
            segment = (min(vertex, u), max(vertex, u))
            for w in self._candidates(position, pu):
                if w != vertex and w != u and inside(coordinates[w], position, pu):
                    violations.append(VertexInsideSegment(w, segment))
        return violations

    def _candidates(self, p: Position, q: Position) -> list[int]:
        """The vertices that can lie strictly inside the segment from ``p`` to the vertex
        position ``q``, ascending: those at its lattice points, or every vertex when the segment
        has at least as many lattice points as the graph has vertices (MODEL.md §2)."""
        count, step = self._lattice.points_inside(p, q)
        vertex_count = len(self._coordinates)
        if count >= vertex_count:
            return list(range(vertex_count))
        candidates = []
        point = p
        for _ in range(count):
            point = tuple(x + s for x, s in zip(point, step, strict=True))
            w = self._vertex_at.get(point)
            if w is not None:
                candidates.append(w)
        candidates.sort()
        return candidates


def inside(w: Position, u: Position, v: Position) -> bool:
    """Whether ``w`` lies strictly inside the segment from ``u`` to ``v`` (MODEL.md §2, M2):
    collinear (every 2×2 minor of ``uv`` and ``uw`` is zero) and ``0 < uw·uv < uv·uv``."""
    for x, a, b in zip(w, u, v, strict=True):  # the bounding box: comparisons only
        if (x < a and x < b) or (x > a and x > b):
            return False
    uv, uw = direction(u, v), direction(u, w)
    dimension = len(uv)
    for i in range(dimension):
        for j in range(i + 1, dimension):
            if uv[i] * uw[j] != uv[j] * uw[i]:
                return False
    product = dot(uw, uv)
    return 0 < product < dot(uv, uv)
