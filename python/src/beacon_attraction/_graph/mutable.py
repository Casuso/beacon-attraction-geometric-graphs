"""The engine of the mutable graphs: their storage, their operations, and their validation."""

from collections.abc import Iterable, Sequence

from beacon_attraction._graph.validation import GraphValidator
from beacon_attraction._graph.view import GraphView, Position
from beacon_attraction._graph.violations import GraphValidationError, PrecisionExceeded, SelfLoop
from beacon_attraction._indexes.linear import LinearIndex
from beacon_attraction._numerics.precision import Coordinate, Precision


class MutableGraph:
    """A graph that changes one validated operation at a time (MODEL.md §2, "Validation"),
    undirected or directed. ``GeometricGraph`` and ``DirectedGeometricGraph`` keep one and
    forward their operations to it.

    Links are stored as arcs: one list of out-neighbors and one of in-neighbors per vertex. An
    undirected graph keeps a single set of lists for both, so an edge is stored at both ends.
    Every operation is checked before anything changes, so a rejected one leaves the graph as
    it was.
    """

    __slots__ = ("_coordinates", "_in_neighbors", "_out_neighbors", "_validator", "view")

    def __init__(self, dimension: int, decimals: int, directed: bool, validate: bool) -> None:
        if isinstance(dimension, bool) or not isinstance(dimension, int):
            raise TypeError(f"dimension must be an int, not {type(dimension).__name__}.")
        if dimension < 1:
            raise ValueError(f"dimension must be at least 1, not {dimension}.")
        self._coordinates: list[Position] = []
        self._out_neighbors: list[list[int]] = []
        self._in_neighbors: list[list[int]] = [] if directed else self._out_neighbors
        self._validator = GraphValidator(self._coordinates, dimension) if validate else None
        self.view = GraphView(
            dimension,
            Precision(decimals),
            directed,
            self._coordinates,
            self._out_neighbors,
            self._in_neighbors,
            arc_count=0,
        )
        self.view.index = LinearIndex(self.view)  # a mutable graph changes too often to index

    @property
    def validates(self) -> bool:
        """Whether the geometric checks run (MODEL.md §2: validation can be disabled)."""
        return self._validator is not None

    def add_vertex(self, coordinates: Sequence[Coordinate]) -> int:
        """Adds a vertex and returns its id, the next one (0, 1, 2, …)."""
        vertex = len(self._coordinates)
        position = self._position(coordinates, vertex)
        if self._validator is not None:
            violations = self._validator.check_add_vertex(position, vertex)
            if violations:
                raise GraphValidationError(violations)
        self._coordinates.append(position)
        self._out_neighbors.append([])
        if self.view.directed:
            self._in_neighbors.append([])
        if self._validator is not None:
            self._validator.vertex_added(vertex)
        return vertex

    def move_vertex(self, vertex: int, coordinates: Sequence[Coordinate]) -> None:
        """Moves a vertex to a new position."""
        self.view.check_vertex(vertex)
        position = self._position(coordinates, vertex)
        if self._validator is None:
            self._coordinates[vertex] = position
            return
        violations = self._validator.check_move_vertex(
            vertex, position, self.segment_neighbors(vertex)
        )
        if violations:
            raise GraphValidationError(violations)
        # The validator finds vertices by position, so it hears before and after the move.
        self._validator.vertex_moving(vertex)
        self._coordinates[vertex] = position
        self._validator.vertex_moved(vertex)

    def add_arc(self, u: int, v: int) -> bool:
        """Adds the arc ``u→v``, the edge ``u–v`` in an undirected graph. Returns ``False`` if it
        already exists, and nothing changes then."""
        self.view.check_vertex(u)
        self.view.check_vertex(v)
        if u == v:
            raise GraphValidationError([SelfLoop(u)])
        if self.view.has_arc(u, v):
            return False
        # The segment is new unless the opposite arc lies on it already; an undirected graph
        # never has that arc here, since it is this one.
        new_segment = not self.view.directed or not self.view.has_arc(v, u)
        if new_segment and self._validator is not None:
            violations = self._validator.check_add_segment(u, v)
            if violations:
                raise GraphValidationError(violations)
        self._out_neighbors[u].append(v)
        self._in_neighbors[v].append(u)
        if new_segment and self._validator is not None:
            self._validator.segment_added((min(u, v), max(u, v)))
        self.view.arc_count += 1 if self.view.directed else 2
        return True

    def remove_arc(self, u: int, v: int) -> bool:
        """Removes the arc ``u→v``, the edge ``u–v`` in an undirected graph. Returns ``False`` if
        there was none. Removing a link never makes a graph invalid."""
        self.view.check_vertex(u)
        self.view.check_vertex(v)
        if not self.view.has_arc(u, v):
            return False
        self._out_neighbors[u].remove(v)
        self._in_neighbors[v].remove(u)
        # The segment goes with its last arc.
        if self._validator is not None and (not self.view.directed or not self.view.has_arc(v, u)):
            self._validator.segment_removed((min(u, v), max(u, v)))
        self.view.arc_count -= 1 if self.view.directed else 2
        return True

    def remove_vertex(self, vertex: int) -> None:
        """Removes a vertex and its links; every vertex above it takes the id one below its own,
        and every link follows its vertices (MODEL.md §2, "Removing a vertex"). ``O(V·d + E)``:
        every id above it stored in the graph changes. Never rejected."""
        self.view.check_vertex(vertex)
        # Its links first, as any removal of a link: the arc count and the validator's segments
        # follow. In an undirected graph the in-neighbor lists are the out-neighbor lists, so the
        # second loop finds none left.
        for v in list(self._out_neighbors[vertex]):
            self.remove_arc(vertex, v)
        for u in list(self._in_neighbors[vertex]):
            self.remove_arc(u, vertex)
        # Then the vertex itself: the vertices above it move down one place. The lists are
        # changed in place, since the view holds them.
        del self._coordinates[vertex]
        del self._out_neighbors[vertex]
        _renumber(self._out_neighbors, vertex)
        if self.view.directed:
            del self._in_neighbors[vertex]
            _renumber(self._in_neighbors, vertex)
        if self._validator is not None:
            self._validator.vertex_removed(vertex)

    def segment_neighbors(self, vertex: int) -> Iterable[int]:
        """The other end of each segment at ``vertex``, once each: its neighbors, or in a directed
        graph the vertices joined to it by an arc either way."""
        if not self.view.directed:
            return self._out_neighbors[vertex]
        return set(self._out_neighbors[vertex]).union(self._in_neighbors[vertex])

    def to_directed(self) -> MutableGraph:
        """A directed copy of this undirected graph, with the same vertex ids: each edge becomes
        its two arcs, one each way. It has the same positions and segments, so nothing is
        checked again."""
        copy = self._copy_positions(directed=True)
        for neighbors in self._out_neighbors:
            # Each neighbor is at the head of one of the edge's arcs and at the tail of the other.
            copy._out_neighbors.append(list(neighbors))
            copy._in_neighbors.append(list(neighbors))
        copy.view.arc_count = self.view.arc_count
        copy._learn_as_valid()
        return copy

    def to_undirected(self) -> MutableGraph:
        """An undirected copy of this directed graph, with the same vertex ids: an edge on each
        segment, whether one arc lies on it or two. It loses the directions."""
        copy = self._copy_positions(directed=False)
        for v in range(len(self._coordinates)):
            # The other end of each segment at v, once: the out-neighbors, then the in-neighbors
            # with no arc back, so the undirected copy of a directed copy has the original lists.
            neighbors = list(self._out_neighbors[v])
            listed = set(neighbors)
            for u in self._in_neighbors[v]:
                if u not in listed:
                    listed.add(u)
                    neighbors.append(u)
            copy._out_neighbors.append(neighbors)
            copy.view.arc_count += len(neighbors)
        copy._learn_as_valid()
        return copy

    def _position(self, coordinates: Sequence[Coordinate], vertex: int) -> Position:
        """The scaled position of ``coordinates``, for vertex ``vertex``. A coordinate with too
        many decimals is a violation, reported alone (MODEL.md §2)."""
        dimension = self.view.dimension
        if len(coordinates) != dimension:
            raise ValueError(f"Expected {dimension} coordinates, got {len(coordinates)}.")
        position: list[int] = []
        for coordinate in coordinates:
            scaled = self.view.precision.scale(coordinate)
            if scaled is None:
                raise GraphValidationError([PrecisionExceeded(vertex)])
            position.append(scaled)
        return tuple(position)

    def _copy_positions(self, directed: bool) -> MutableGraph:
        """A graph of the given kind with this graph's positions and no vertex lists yet, which
        validates when this graph does."""
        view = self.view
        copy = MutableGraph(view.dimension, view.precision.decimals, directed, self.validates)
        copy._coordinates.extend(self._coordinates)
        return copy

    def _learn_as_valid(self) -> None:
        """Tells the validator, if any, the vertices and segments as they are, without checking
        them: a copy is exactly as valid as its source."""
        if self._validator is None:
            return
        for v in range(len(self._coordinates)):
            self._validator.vertex_added(v)
        for u in range(len(self._coordinates)):
            for v in self.segment_neighbors(u):
                if v > u:
                    self._validator.segment_added((u, v))


def _renumber(lists: list[list[int]], removed: int) -> None:
    """Lowers by one every id above ``removed`` in ``lists``."""
    for neighbors in lists:
        neighbors[:] = [v - 1 if v > removed else v for v in neighbors]
