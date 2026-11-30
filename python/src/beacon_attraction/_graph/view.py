"""What the algorithms read from a graph: the counterpart of C#'s ``IGraphView``."""

from collections.abc import Sequence
from typing import TYPE_CHECKING

from beacon_attraction._numerics.precision import Precision

if TYPE_CHECKING:
    from beacon_attraction._graph.component_table import ComponentTable
    from beacon_attraction._indexes.search import NeighborIndex

type Position = tuple[int, ...]
"""A vertex position in scaled coordinates, ``value × 10ᵏ`` (MODEL.md §8.1)."""


class GraphView:
    """The vertices and links of a graph, mutable or frozen, undirected or directed.

    The algorithms work on arcs: a step from ``u`` follows an arc ``u→v``. An undirected graph
    has both arcs of every edge, so its in-neighbors are its out-neighbors, the same lists. A
    mutable graph keeps one view and changes its lists in place; a frozen copy's view holds
    tuples, and keeps the vertices in order of out-degree and its components. Its ``index``
    finds the steps: the graph sets it right after creating the view, since the index reads the
    view, and a frozen copy sets its ``kept_components`` the same way.
    """

    __slots__ = (
        "_by_out_degree",
        "arc_count",
        "coordinates",
        "dimension",
        "directed",
        "in_neighbors",
        "index",
        "kept_components",
        "out_neighbors",
        "precision",
    )

    index: NeighborIndex
    kept_components: ComponentTable | None

    def __init__(
        self,
        dimension: int,
        precision: Precision,
        directed: bool,
        coordinates: Sequence[Position],
        out_neighbors: Sequence[Sequence[int]],
        in_neighbors: Sequence[Sequence[int]],
        arc_count: int,
        by_out_degree: Sequence[int] | None = None,
    ) -> None:
        self.dimension = dimension
        self.precision = precision
        self.directed = directed
        self.coordinates = coordinates
        """Each vertex's position, scaled, by vertex id."""
        self.out_neighbors = out_neighbors
        """Where a step from each vertex can move: the heads of its arcs, its neighbors."""
        self.in_neighbors = in_neighbors
        """The tails of the arcs into each vertex; in an undirected graph, the same lists."""
        self.arc_count = arc_count
        """The number of arcs: two per edge in an undirected graph."""
        self._by_out_degree = by_out_degree
        self.kept_components = None
        """The components a frozen copy finds once and keeps (MODEL.md §9, "Components");
        ``None`` for a mutable graph, whose components change with every link, so its queries
        search them on each call."""

    @property
    def vertex_count(self) -> int:
        return len(self.coordinates)

    def check_vertex(self, vertex: int) -> None:
        """Raises unless ``vertex`` is the id of a vertex of the graph."""
        if isinstance(vertex, bool) or not isinstance(vertex, int):
            raise TypeError(f"A vertex id must be an int, not {type(vertex).__name__}.")
        if not 0 <= vertex < len(self.coordinates):
            raise IndexError(f"There is no vertex {vertex}; the graph has {len(self.coordinates)}.")

    def has_arc(self, u: int, v: int) -> bool:
        """Whether ``u→v`` is an arc (``u–v`` an edge, when undirected), by searching the shorter
        list: the out-neighbors of ``u`` or the in-neighbors of ``v``."""
        out_of_u = self.out_neighbors[u]
        into_v = self.in_neighbors[v]
        if len(out_of_u) <= len(into_v):
            return v in out_of_u
        return u in into_v

    def vertices_by_out_degree(self) -> Sequence[int]:
        """Every vertex, fewest out-neighbors first, ties in no particular order: the witness
        order of the kernel tests. A frozen copy keeps it; a mutable graph sorts on each call."""
        if self._by_out_degree is not None:
            return self._by_out_degree
        return by_out_degree(self.out_neighbors, range(self.vertex_count))


def by_out_degree(out_neighbors: Sequence[Sequence[int]], vertices: Sequence[int]) -> list[int]:
    """``vertices`` by number of out-neighbors, fewest first, ties in no particular order."""
    return sorted(vertices, key=lambda v: len(out_neighbors[v]))
