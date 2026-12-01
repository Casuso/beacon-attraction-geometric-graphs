"""The four public graph classes (docs/PYTHON-API.md, "Graph lifecycle"): undirected or directed,
mutable or frozen, and the base classes they share.

Every class reads its graph through a ``GraphView``. The mutable classes keep a ``MutableGraph``
engine and forward their operations to it; a frozen copy keeps an immutable view of its own.
The queries live on ``AttractionGraph``, so all four graphs answer them alike.
"""

from collections.abc import Iterable, Iterator, Sequence
from decimal import Decimal
from typing import Self, final

from beacon_attraction._attraction import queries
from beacon_attraction._attraction.results import AttractionForest, AttractionPath, AttractionTree
from beacon_attraction._cover import covers
from beacon_attraction._cover.cover import Cover
from beacon_attraction._graph.component_table import ComponentTable
from beacon_attraction._graph.frozen import freeze
from beacon_attraction._graph.index_kind import NeighborIndexKind
from beacon_attraction._graph.mutable import MutableGraph
from beacon_attraction._graph.view import GraphView
from beacon_attraction._kernel import kernels
from beacon_attraction._numerics.precision import Coordinate


class AttractionGraph:
    """What every graph offers: its vertices and the queries of MODEL.md §6. Code can take a
    graph or its frozen copy alike. Not created directly: use one of the four graph classes."""

    __slots__ = ("_view",)

    _view: GraphView

    @property
    def dimension(self) -> int:
        """The dimension of every vertex position."""
        return self._view.dimension

    @property
    def decimals(self) -> int:
        """``k``: the number of decimals every coordinate may have (MODEL.md §8.1)."""
        return self._view.precision.decimals

    @property
    def vertex_count(self) -> int:
        """The number of vertices; their ids are ``0`` to ``vertex_count − 1``."""
        return self._view.vertex_count

    def coordinates(self, vertex: int) -> tuple[Decimal, ...]:
        """The position of ``vertex`` in original units, exactly."""
        self._view.check_vertex(vertex)
        to_decimal = self._view.precision.to_decimal
        return tuple(map(to_decimal, self._view.coordinates[vertex]))

    def attraction_path(self, beacon: int, vertex: int) -> AttractionPath:
        """The path of ``vertex`` under ``beacon``: the vertices it visits, in travel order, then
        its end (MODEL.md §6). Only that vertex's steps are computed."""
        self._view.check_vertex(beacon)
        self._view.check_vertex(vertex)
        return queries.path(self._view, beacon, vertex)

    def attraction_tree(self, beacon: int, vertex: int) -> AttractionTree:
        """The tree ``vertex`` belongs to under ``beacon``: every vertex with the same end. It
        costs that tree and its neighbors only."""
        self._view.check_vertex(beacon)
        self._view.check_vertex(vertex)
        return queries.tree(self._view, beacon, vertex)

    def attraction_beacon_tree(self, beacon: int) -> AttractionTree:
        """The tree of ``beacon`` itself: its vertices are the attracted set ``A_V(b)``. It costs
        that tree and its neighbors only, at most ``O(E)``."""
        self._view.check_vertex(beacon)
        return queries.beacon_tree(self._view, beacon)

    def attraction_forest(self, beacon: int) -> AttractionForest:
        """Every vertex's next vertex and end under ``beacon``: one steepest step per vertex,
        ``O(E)``. Its trees cover every vertex once."""
        self._view.check_vertex(beacon)
        return queries.forest(self._view, beacon)

    def components(self) -> ComponentTable:
        """The components (MODEL.md §6), weakly connected in a directed graph: numbered from 0 in
        the order of their smallest vertex, each with its vertices ascending. A frozen copy gives
        the table it keeps, in ``O(1)``; a mutable graph finds them on each call, in
        ``O(V + E)``, and later changes leave its table as it was."""
        kept = self._view.kept_components
        if kept is not None:
            return kept
        return ComponentTable(self._view)

    def kernel(self) -> tuple[int, ...]:
        """The vertex kernel, ascending: the vertices that attract every vertex (MODEL.md §6).
        Empty when the graph is disconnected, or is directed with two or more sink parts. It
        costs up to ``V²`` steps, but tests each candidate only until a vertex fails."""
        return kernels.kernel(self._view)

    def is_in_kernel(self, beacon: int) -> bool:
        """Whether ``beacon`` attracts every vertex. Cheaper than ``beacon in g.kernel()``: it
        tests ``beacon`` only, and stops at the first vertex that fails."""
        self._view.check_vertex(beacon)
        return kernels.is_in_kernel(self._view, beacon)

    def component_kernel(self, vertex: int) -> tuple[int, ...]:
        """The kernel of the component containing ``vertex``, ascending: the component treated as
        a graph of its own, since attraction never leaves it."""
        self._view.check_vertex(vertex)
        return kernels.component_kernel(self._view, vertex)

    def is_in_component_kernel(self, beacon: int) -> bool:
        """Whether ``beacon`` attracts every vertex of its own component."""
        self._view.check_vertex(beacon)
        return kernels.is_in_component_kernel(self._view, beacon)

    def minimum_cover(self, time_limit: float | None = None) -> Cover:
        """A minimum cover (MODEL.md §6, "Cover"): the fewest beacons that together attract every
        vertex. Finding one is NP-hard, so this is meant for small graphs: it computes the
        attracted set of every vertex of each component without a kernel vertex (quadratic in the
        component's size), then searches. Large graphs need ``greedy_cover``.

        ``time_limit``: ``None`` (the default) searches until the cover is proven minimum. With a
        limit in seconds, the search stops once that much time has passed since the call began
        and returns the best cover found, with a lower bound; ``is_optimal`` tells whether it is
        minimum. The attracted sets are always computed in full first, so a call can take longer
        than the limit. ``0`` skips the search. A negative or NaN limit raises ``ValueError``.
        """
        return covers.minimum_cover(self._view, time_limit)

    def greedy_cover(self, time_limit: float | None = None) -> Cover:
        """A greedy cover (MODEL.md §9, "Greedy cover algorithm"): beacons that together attract
        every vertex, for graphs too large for ``minimum_cover``. A component of at most 256
        vertices gets a minimum cover, as from ``minimum_cover``. A larger one with a kernel
        vertex gets its smallest one; any other, a greedy over a pool of beacon trees, computed
        as it goes, that then loses its redundant beacons and swaps two or more of them for one
        tree of the pool. Its cost follows the trees computed, typically linear in the graph's
        size. A large component's cover is usually larger than a minimum one, and its share of
        ``lower_bound`` is weak: two, or its vertices that no arc leaves if more.

        ``time_limit``: ``None`` (the default) searches each small component until its cover is
        proven minimum. With a limit in seconds, those searches stop once that much time has
        passed since the call began, and keep the best covers found; the greedy on the larger
        components always runs in full, so a call can take longer than the limit. A negative or
        NaN limit raises ``ValueError``.
        """
        return covers.greedy_cover(self._view, time_limit)


class UndirectedGraph(AttractionGraph):
    """A graph whose links are edges: ``GeometricGraph`` and its frozen copy."""

    __slots__ = ()

    @property
    def edge_count(self) -> int:
        """The number of edges."""
        return self._view.arc_count // 2  # an edge is two arcs, one each way

    def edges(self) -> Iterator[tuple[int, int]]:
        """Every edge once, smaller id first, in order of that id."""
        for u, neighbors in enumerate(self._view.out_neighbors):
            for v in neighbors:
                if u < v:
                    yield (u, v)

    def neighbors(self, vertex: int) -> tuple[int, ...]:
        """The neighbors of ``vertex``, in no particular order."""
        self._view.check_vertex(vertex)
        return tuple(self._view.out_neighbors[vertex])

    def has_edge(self, u: int, v: int) -> bool:
        """Whether ``u–v`` is an edge, in either order."""
        self._view.check_vertex(u)
        self._view.check_vertex(v)
        return self._view.has_arc(u, v)

    def __repr__(self) -> str:
        return (
            f"{type(self).__name__}(dimension={self.dimension}, decimals={self.decimals}, "
            f"vertices={self.vertex_count}, edges={self.edge_count})"
        )


class DirectedGraph(AttractionGraph):
    """A graph whose links are arcs (MODEL.md §2, M1): ``DirectedGeometricGraph`` and its frozen
    copy. An object moves along an arc only toward its head."""

    __slots__ = ()

    @property
    def arc_count(self) -> int:
        """The number of arcs: a two-way link counts twice."""
        return self._view.arc_count

    def arcs(self) -> Iterator[tuple[int, int]]:
        """Every arc once, as ``(tail, head)``, in order of the tail."""
        for u, heads in enumerate(self._view.out_neighbors):
            for v in heads:
                yield (u, v)

    def out_neighbors(self, vertex: int) -> tuple[int, ...]:
        """The heads of the arcs that leave ``vertex``: where an object there can move."""
        self._view.check_vertex(vertex)
        return tuple(self._view.out_neighbors[vertex])

    def in_neighbors(self, vertex: int) -> tuple[int, ...]:
        """The tails of the arcs into ``vertex``."""
        self._view.check_vertex(vertex)
        return tuple(self._view.in_neighbors[vertex])

    def has_arc(self, u: int, v: int) -> bool:
        """Whether ``u→v`` is an arc; ``v→u`` is another one."""
        self._view.check_vertex(u)
        self._view.check_vertex(v)
        return self._view.has_arc(u, v)

    def __repr__(self) -> str:
        return (
            f"{type(self).__name__}(dimension={self.dimension}, decimals={self.decimals}, "
            f"vertices={self.vertex_count}, arcs={self.arc_count})"
        )


@final
class GeometricGraph(UndirectedGraph):
    """A mutable undirected geometric graph (MODEL.md §2). Every operation is validated when it
    is made, and a rejected one raises ``GraphValidationError`` and leaves the graph unchanged.

    Build it by adding the vertices first, then the edges: a new edge is checked cheaply, but a
    new vertex is checked against every edge so far (MODEL.md §2, "Validation").
    """

    __slots__ = ("_graph",)

    def __init__(self, dimension: int, decimals: int, *, validate: bool = True) -> None:
        """An empty graph of the given dimension and fixed number of decimals ``k``, both
        required (MODEL.md §8.1). ``validate=False`` skips the geometric checks, for trusted
        input; results on a graph that breaks them are unspecified."""
        self._graph = MutableGraph(dimension, decimals, directed=False, validate=validate)
        self._view = self._graph.view

    @classmethod
    def from_points(
        cls,
        points: Iterable[Sequence[Coordinate]],
        edges: Iterable[tuple[int, int]] = (),
        *,
        decimals: int,
        validate: bool = True,
    ) -> Self:
        """A graph with these vertices, in order, and these edges: the vertices first, then the
        edges, which is the cheap order to validate. The dimension is that of the points."""
        points = list(points)
        if not points:
            raise ValueError(
                "from_points needs at least one point; build an empty graph with the constructor."
            )
        graph = cls(len(points[0]), decimals, validate=validate)
        for point in points:
            graph.add_vertex(*point)
        for u, v in edges:
            graph.add_edge(u, v)
        return graph

    @classmethod
    def _of(cls, engine: MutableGraph) -> Self:
        """A graph around an engine already built, such as an undirected copy."""
        graph = cls.__new__(cls)
        graph._graph = engine
        graph._view = engine.view
        return graph

    def add_vertex(self, *coordinates: Coordinate) -> int:
        """Adds a vertex and returns its id, the next one (0, 1, 2, …)."""
        return self._graph.add_vertex(coordinates)

    def move_vertex(self, vertex: int, *to: Coordinate) -> None:
        """Moves a vertex to a new position."""
        self._graph.move_vertex(vertex, to)

    def remove_vertex(self, vertex: int) -> None:
        """Removes a vertex and its edges. Every vertex above it takes the id one below its own,
        and every edge follows its vertices, so the ids stay ``0`` to ``vertex_count − 1``
        (MODEL.md §2, "Removing a vertex"). An id kept from before may name another vertex
        after it, or none; results and frozen copies made before keep their numbering.

        A costly operation: every id above the vertex stored in the graph changes, so it costs
        ``O(V·d + E)``, where adding or removing an edge costs its degree. A graph that loses many
        vertices is cheaper built again without them. Never rejected: removing a vertex cannot
        make the graph invalid."""
        self._graph.remove_vertex(vertex)

    def add_edge(self, u: int, v: int) -> bool:
        """Adds the edge ``u–v``. Returns ``False`` if it already exists, in either order."""
        return self._graph.add_arc(u, v)

    def remove_edge(self, u: int, v: int) -> bool:
        """Removes the edge ``u–v``. Returns ``False`` if there was none."""
        return self._graph.remove_arc(u, v)

    def to_directed(self) -> DirectedGeometricGraph:
        """A directed copy with the same vertex ids: each edge becomes its two arcs, and every
        query gives the same result. Later changes to this graph do not affect it."""
        return DirectedGeometricGraph._of(self._graph.to_directed())

    def to_frozen(
        self, *, index: NeighborIndexKind = NeighborIndexKind.AUTOMATIC
    ) -> FrozenGeometricGraph:
        """An immutable copy with the same vertex ids, ready for fast queries from any number of
        threads. Its results never go stale; later changes to this graph do not affect it.

        ``index=NeighborIndexKind.PRECOMPUTED`` computes every vertex's step toward every
        beacon now, ``V²`` steps, and keeps them: ``4·V²`` bytes for as long as the copy lives.
        Every query then looks its steps up. It pays when one copy answers many queries that
        share steps, such as several kernel queries; a single query is cheaper on the
        ``AUTOMATIC`` copy, which computes only the steps it needs. The results are the
        same."""
        return FrozenGeometricGraph(self, index=index)


@final
class DirectedGeometricGraph(DirectedGraph):
    """A mutable directed geometric graph (MODEL.md §2, M1): its links are arcs. Validity is that
    of the segments, so an arc whose opposite arc exists is never rejected."""

    __slots__ = ("_graph",)

    def __init__(self, dimension: int, decimals: int, *, validate: bool = True) -> None:
        """An empty directed graph; the arguments are those of ``GeometricGraph``."""
        self._graph = MutableGraph(dimension, decimals, directed=True, validate=validate)
        self._view = self._graph.view

    @classmethod
    def from_points(
        cls,
        points: Iterable[Sequence[Coordinate]],
        arcs: Iterable[tuple[int, int]] = (),
        *,
        decimals: int,
        validate: bool = True,
    ) -> Self:
        """A directed graph with these vertices, in order, and these arcs ``(tail, head)``."""
        points = list(points)
        if not points:
            raise ValueError(
                "from_points needs at least one point; build an empty graph with the constructor."
            )
        graph = cls(len(points[0]), decimals, validate=validate)
        for point in points:
            graph.add_vertex(*point)
        for u, v in arcs:
            graph.add_arc(u, v)
        return graph

    @classmethod
    def _of(cls, engine: MutableGraph) -> Self:
        """A graph around an engine already built, such as a directed copy."""
        graph = cls.__new__(cls)
        graph._graph = engine
        graph._view = engine.view
        return graph

    def add_vertex(self, *coordinates: Coordinate) -> int:
        """Adds a vertex and returns its id, the next one (0, 1, 2, …)."""
        return self._graph.add_vertex(coordinates)

    def move_vertex(self, vertex: int, *to: Coordinate) -> None:
        """Moves a vertex to a new position."""
        self._graph.move_vertex(vertex, to)

    def remove_vertex(self, vertex: int) -> None:
        """Removes a vertex and its arcs both ways. Every vertex above it takes the id one below
        its own, and every arc follows its vertices, so the ids stay ``0`` to ``vertex_count − 1``
        (MODEL.md §2, "Removing a vertex"). An id kept from before may name another vertex
        after it, or none; results and frozen copies made before keep their numbering.

        A costly operation: every id above the vertex stored in the graph changes, so it costs
        ``O(V·d + E)``, where adding or removing an arc costs its degree. A graph that loses many
        vertices is cheaper built again without them. Never rejected: removing a vertex cannot
        make the graph invalid."""
        self._graph.remove_vertex(vertex)

    def add_arc(self, u: int, v: int) -> bool:
        """Adds the arc ``u→v``. Returns ``False`` if it already exists."""
        return self._graph.add_arc(u, v)

    def remove_arc(self, u: int, v: int) -> bool:
        """Removes the arc ``u→v``; the arc ``v→u``, if any, stays. Returns ``False`` if there
        was none."""
        return self._graph.remove_arc(u, v)

    def to_undirected(self) -> GeometricGraph:
        """An undirected copy with the same vertex ids: an edge on each segment, whether one arc
        lies on it or two. It loses the directions."""
        return GeometricGraph._of(self._graph.to_undirected())

    def to_frozen(
        self, *, index: NeighborIndexKind = NeighborIndexKind.AUTOMATIC
    ) -> FrozenDirectedGeometricGraph:
        """An immutable copy with the same vertex ids, and ``index`` as in
        ``GeometricGraph.to_frozen``."""
        return FrozenDirectedGeometricGraph(self, index=index)


@final
class FrozenGeometricGraph(UndirectedGraph):
    """An immutable copy of a ``GeometricGraph``, with the same vertex ids: ``g.to_frozen()``, or
    ``FrozenGeometricGraph(g)``, as ``frozenset(s)`` freezes a set. It has no operations, its
    results never go stale, and any number of threads can query it at once. Its steps search an
    index of each vertex's neighbors (MODEL.md §7), which reorders them: in 2D they are in
    angular order, and from 3D a vertex with many neighbors has them arranged as its cone k-d
    tree. With ``index=NeighborIndexKind.PRECOMPUTED`` it computes every step once, as
    ``GeometricGraph.to_frozen`` describes."""

    __slots__ = ()

    def __init__(
        self, source: GeometricGraph, *, index: NeighborIndexKind = NeighborIndexKind.AUTOMATIC
    ) -> None:
        self._view = freeze(source._view, index)


@final
class FrozenDirectedGeometricGraph(DirectedGraph):
    """An immutable copy of a ``DirectedGeometricGraph``: ``d.to_frozen()``, or
    ``FrozenDirectedGeometricGraph(d)``. Its steps search an index of each vertex's
    out-neighbors, which reorders them, as ``FrozenGeometricGraph`` does its neighbors, and it
    takes the same ``index``."""

    __slots__ = ()

    def __init__(
        self,
        source: DirectedGeometricGraph,
        *,
        index: NeighborIndexKind = NeighborIndexKind.AUTOMATIC,
    ) -> None:
        self._view = freeze(source._view, index)
