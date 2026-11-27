"""The results of the attraction queries (MODEL.md §6; docs/PYTHON-API.md, "Attraction"): ends,
paths, trees and forests. They are computed eagerly and never consult the graph again.

Results are read bottom-up, the way they are computed: each vertex has a next vertex, the one
its steepest step moves to, and every path ends at an end. There are no node objects.
"""

from bisect import bisect_left
from collections.abc import Iterator
from dataclasses import dataclass, field
from enum import Enum
from fractions import Fraction


class StuckReason(Enum):
    """Why an object stops at a vertex (MODEL.md §4)."""

    TIE = "tie"
    """Two or more directions are equally steepest (R2)."""
    NO_DESCENT = "no_descent"
    """No direction decreases the distance to the beacon (R3)."""


@dataclass(frozen=True, slots=True)
class AttractionEnd:
    """Where an object stops: one of three kinds, so match on them.

    Two vertices are in the same tree exactly when their ends are equal.
    """


@dataclass(frozen=True, slots=True)
class BeaconEnd(AttractionEnd):
    """The object reaches the beacon: its vertex is attracted."""

    vertex: int


@dataclass(frozen=True, slots=True)
class DeadVertexEnd(AttractionEnd):
    """The object stops at a vertex, the dead vertex."""

    vertex: int
    reason: StuckReason


@dataclass(frozen=True, slots=True, eq=False)
class DeadPointEnd(AttractionEnd):
    """The object stops inside a segment, at the foot of the perpendicular from the beacon.

    A dead point is identified by its segment, smaller id first, so it compares and hashes by
    the segment alone; in a directed graph, the two arcs of a segment share its dead point. The
    point is exact, in original units (MODEL.md §8.3).
    """

    segment: tuple[int, int]
    point: tuple[Fraction, ...]

    def __eq__(self, other: object) -> bool:
        if not isinstance(other, DeadPointEnd):
            return NotImplemented
        return self.segment == other.segment

    def __hash__(self) -> int:
        return hash((DeadPointEnd, self.segment))


@dataclass(frozen=True, slots=True)
class AttractionPath:
    """The path of one vertex: the vertices it visits, in travel order, then its end."""

    beacon: int
    vertices: tuple[int, ...]
    """The start first, the last vertex reached last. A ``BeaconEnd`` or ``DeadVertexEnd`` is at
    that last vertex; a ``DeadPointEnd`` comes after it, on a segment of it."""
    end: AttractionEnd


@dataclass(frozen=True, slots=True)
class AttractionTree:
    """The vertices with the same end, each with its next vertex: the tree is read from any vertex
    up to its end. Supports ``v in tree``, ``len(tree)`` and iteration over its vertices.

    To walk it top-down, group the vertices by their next vertex: the vertices directly under the
    end are the group ``-1``.
    """

    beacon: int
    end: AttractionEnd
    vertices: tuple[int, ...]
    """The tree's vertices, ascending."""
    nexts: tuple[int, ...]
    """By position: ``nexts[i]`` is where ``vertices[i]`` moves, or ``-1`` where its path ends (at
    the end's vertex, or into the dead point)."""

    def next_of(self, vertex: int) -> int:
        """The next vertex of ``vertex``, which must be in the tree, or ``-1`` where its path
        ends. A binary search."""
        i = bisect_left(self.vertices, vertex)
        if i == len(self.vertices) or self.vertices[i] != vertex:
            raise ValueError(f"Vertex {vertex} is not in the tree.")
        return self.nexts[i]

    def __contains__(self, vertex: object) -> bool:
        if not isinstance(vertex, int):
            return False
        i = bisect_left(self.vertices, vertex)
        return i < len(self.vertices) and self.vertices[i] == vertex

    def __len__(self) -> int:
        return len(self.vertices)

    def __iter__(self) -> Iterator[int]:
        return iter(self.vertices)


@dataclass(frozen=True, slots=True)
class AttractionForest:
    """Every vertex's next vertex and end: the attraction trees of one beacon, covering every
    vertex once. It stores no trees; :meth:`build_tree` builds one."""

    beacon: int
    ends: tuple[AttractionEnd, ...]
    """One per tree: the beacon's first, then the others in the order of their tree's smallest
    vertex."""
    nexts: tuple[int, ...]
    """By vertex id: where each vertex moves, or ``-1`` where its path ends."""
    _end_index: tuple[int, ...] = field(repr=False)
    """By vertex id: the index of the vertex's end in ``ends``."""

    def end_of(self, vertex: int) -> AttractionEnd:
        """Where the path of ``vertex`` ends."""
        self._check(vertex)
        return self.ends[self._end_index[vertex]]

    def build_tree(self, vertex: int) -> AttractionTree:
        """The tree that contains ``vertex``, built from the forest: a new tree on each call,
        ``O(V)``. Keep the result if you need it more than once."""
        self._check(vertex)
        end = self._end_index[vertex]
        members = [u for u, index in enumerate(self._end_index) if index == end]  # ascending
        return AttractionTree(
            self.beacon, self.ends[end], tuple(members), tuple(self.nexts[u] for u in members)
        )

    def _check(self, vertex: int) -> None:
        if not 0 <= vertex < len(self.nexts):
            raise IndexError(f"There is no vertex {vertex}; the forest has {len(self.nexts)}.")
