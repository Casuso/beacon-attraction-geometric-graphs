"""The cone k-d tree (MODEL.md §7), from 3D: each vertex's neighbors grouped by the face of the cube
their direction points through, and each face's neighbors arranged as a k-d tree on their face
coordinates. A step goes down toward ``ub``, then back up, skipping every face and every side of
a cut that the half-space test proves strictly less steep than the steepest neighbor so far:
usually ``O(log deg u)``, ``O(deg u)`` at worst.

The tree needs no nodes: every part of it is a range of a vertex's out-neighbors. A part that is
not a leaf has its cut's neighbor ``w`` in the middle, the lower part before it and the upper
part after it, on the axis its depth gives (:func:`cut_axis`). So the index holds only where
each face's range starts.
"""

from collections.abc import Sequence
from functools import cmp_to_key

from beacon_attraction._graph.view import GraphView, Position
from beacon_attraction._indexes.geometric import GeometricSearch
from beacon_attraction._indexes.search import NeighborIndex, NeighborSearch
from beacon_attraction._numerics.predicates import (
    CubeFace,
    face,
    face_coordinate_order,
    half_space_less_steep_from_terms,
)
from beacon_attraction._numerics.vectors import Vector, direction, dot

type FaceStarts = tuple[int, ...]
"""Where each face's neighbors start in a vertex's out-neighbors: face ``f`` is
``[starts[f], starts[f + 1])``, and the last entry is the out-degree."""


def default_scan_out_degree(dimension: int) -> int:
    """A vertex with at most this many out-neighbors is scanned instead of searched: ``d·(d + 1)``,
    12, 20, 30 and 42 in 3D to 6D, as in C#. The scan is faster up to about 10, 18, 30 and 48
    neighbors there (benchmarks/neighbor_search.py), so at these values the two differ by at
    most about 6%."""
    return dimension * (dimension + 1)


def default_leaf_size(dimension: int) -> int:
    """A part with at most this many neighbors is a leaf, its neighbors considered one by one: 4
    in 3D and 8 above, the fastest measured (benchmarks/neighbor_search.py), as in C#. In 4D, 4
    and 8 tie."""
    if dimension == 3:
        return 4
    return 8


def cut_axis(on: CubeFace, depth: int, dimension: int) -> int:
    """The axis of a cut at ``depth`` (0 for a face's first cut): the axes other than the face's
    own, in increasing order, then again (MODEL.md §7)."""
    axis = depth % (dimension - 1)
    if axis < on.axis:
        return axis
    return axis + 1


def arrange_all(
    view: GraphView, scan_out_degree: int, leaf_size: int
) -> tuple[tuple[tuple[int, ...], ...], tuple[FaceStarts, ...]]:
    """Every vertex's out-neighbors in the order of its cone k-d tree, and where each face
    starts: the trees of the vertices with more than ``scan_out_degree`` out-neighbors. The other
    vertices are scanned, so they keep the source's order and have no face starts (``()``)."""
    if scan_out_degree < 0:
        raise ValueError("The scan out-degree cannot be negative.")
    if leaf_size < 1:
        raise ValueError("A leaf holds at least one neighbor.")
    out_neighbors: list[tuple[int, ...]] = []
    face_starts: list[FaceStarts] = []
    for u, neighbors in enumerate(view.out_neighbors):
        if len(neighbors) <= scan_out_degree:
            out_neighbors.append(tuple(neighbors))
            face_starts.append(())
        else:
            arranged, starts = arrange(view.coordinates, u, neighbors, leaf_size)
            out_neighbors.append(arranged)
            face_starts.append(starts)
    return tuple(out_neighbors), tuple(face_starts)


def arrange(
    coordinates: Sequence[Position], u: int, neighbors: Sequence[int], leaf_size: int
) -> tuple[tuple[int, ...], FaceStarts]:
    """The ``neighbors`` of ``u`` arranged as its cone k-d tree, and where each face starts: grouped
    by face, in their order within each, then each face sorted part by part."""
    pu = coordinates[u]
    dimension = len(pu)
    by_face: list[list[tuple[int, Vector]]] = [[] for _ in range(2 * dimension)]
    for v in neighbors:
        uv = direction(pu, coordinates[v])
        by_face[face(uv).number].append((v, uv))

    arranged: list[int] = []
    starts = [0]
    for number, part in enumerate(by_face):
        _arrange_part(part, 0, len(part), CubeFace.from_number(number), 0, leaf_size)
        arranged.extend(v for v, _ in part)
        starts.append(len(arranged))
    return tuple(arranged), tuple(starts)


def _arrange_part(
    part: list[tuple[int, Vector]], low: int, high: int, on: CubeFace, depth: int, leaf_size: int
) -> None:
    """Arranges ``part[low:high]``, a part of face ``on``: sorted by the face coordinate of its
    cut, so the middle neighbor ``w`` has those at most its coordinate before it, and those at
    least its coordinate after it. ``w`` stays in place, and the parts before and after it are
    arranged the same way one level deeper. The search reads the part the same way."""
    if high - low <= leaf_size:
        return
    axis = cut_axis(on, depth, len(part[low][1]))

    def order(a: tuple[int, Vector], b: tuple[int, Vector]) -> int:
        return face_coordinate_order(a[1], b[1], on, axis)

    part[low:high] = sorted(part[low:high], key=cmp_to_key(order))
    middle = low + (high - low) // 2
    _arrange_part(part, low, middle, on, depth + 1, leaf_size)
    _arrange_part(part, middle + 1, high, on, depth + 1, leaf_size)


class KDTreeSearch(GeometricSearch):
    """The steepest neighbor by searching the cone k-d tree. A vertex with few out-neighbors is
    scanned instead, and has no tree."""

    def __init__(self, view: GraphView, beacon: int, index: KDTreeIndex) -> None:
        super().__init__(view, beacon)
        self._index = index
        self._faces = [CubeFace.from_number(f) for f in range(2 * view.dimension)]
        self._ub_squared_length = 0  # |ub|², for the half-space test
        self._sine_term = 0  # |uv|²·|ub|² − (uv·ub)² of the steepest so far
        self._sine_term_stale = True  # the steepest changed since _sine_term was computed

    def _find_steepest(self, u: int) -> None:
        neighbors = self._view.out_neighbors[u]
        if len(neighbors) <= self._index.scan_out_degree:
            for v in neighbors:
                self._consider(v)  # few neighbors: the linear scan is faster
            return

        self._ub_squared_length = dot(self._ub, self._ub)
        self._sine_term_stale = True
        starts = self._index.face_starts[u]

        # The face of ub first: its neighbors are the closest to ub, so they give a steepest
        # neighbor that rules out the most.
        first = face(self._ub)
        self._search_part(neighbors, starts[first.number], starts[first.number + 1], first, 0)
        for on in self._faces:
            low, high = starts[on.number], starts[on.number + 1]
            if on != first and low < high and self._face_may_hold_steepest(on):
                self._search_part(neighbors, low, high, on, 0)

    def _search_part(
        self, neighbors: Sequence[int], low: int, high: int, on: CubeFace, depth: int
    ) -> None:
        """Searches ``neighbors[low:high]``, one part of face ``on``'s tree: a leaf is scanned.
        Otherwise its cut's neighbor is considered, then the side of the cut that holds ``ub``,
        then the other side unless the half-space test rules it out."""
        if high - low <= self._index.leaf_size:
            for k in range(low, high):
                if self._consider(neighbors[k]):
                    self._sine_term_stale = True
            return

        # The cut through the middle neighbor w, on axis j of face (i, s): the plane h·up = 0
        # with h = |uwᵢ|·eⱼ − s·uwⱼ·eᵢ. The lower part, before w, lies in h·up ≤ 0, and the upper
        # part, after w, in h·up ≥ 0 (arrange() made them so).
        middle = low + (high - low) // 2
        w = neighbors[middle]
        if self._consider(w):
            self._sine_term_stale = True

        i, j = on.axis, cut_axis(on, depth, self._view.dimension)
        uw = direction(self._pu, self._coordinates[w])
        uw_i = abs(uw[i])
        signed_uw_j = uw[j] * on.sign  # s·uwⱼ
        h_dot = uw_i * self._ub[j] - signed_uw_j * self._ub[i]  # h·ub
        h_squared_length = uw_i * uw_i + uw[j] * uw[j]  # |h|²

        if h_dot >= 0:  # ub is on the upper side
            near, far = (middle + 1, high), (low, middle)
        else:
            near, far = (low, middle), (middle + 1, high)
        self._search_part(neighbors, *near, on, depth + 1)

        # The other side lies in the half-space on the other side of the cut, whose normal's dot
        # with ub is −|h·ub|.
        if self._may_hold_steepest(-abs(h_dot), h_squared_length):
            self._search_part(neighbors, *far, on, depth + 1)

    def _face_may_hold_steepest(self, on: CubeFace) -> bool:
        """Whether face ``(i, s)`` may hold a neighbor at least as steep as the steepest so far:
        false when the half-space test rules out one of its bounding half-spaces, ``s·upᵢ ≥ 0``,
        and ``s·upᵢ − upⱼ ≥ 0``, ``s·upᵢ + upⱼ ≥ 0`` for every other axis ``j``."""
        ub = self._ub
        signed_ub_i = ub[on.axis] * on.sign  # s·ubᵢ
        if not self._may_hold_steepest(signed_ub_i, 1):
            return False
        for j in range(self._view.dimension):
            if j == on.axis:
                continue
            if not self._may_hold_steepest(signed_ub_i - ub[j], 2):
                return False
            if not self._may_hold_steepest(signed_ub_i + ub[j], 2):
                return False
        return True

    def _may_hold_steepest(self, h_dot: int, h_squared_length: int) -> bool:
        """Whether the half-space ``h·up ≥ 0``, given ``h·ub`` and ``|h|²``, may hold a neighbor
        at least as steep as the steepest so far. Before any neighbor descends, nothing is ruled
        out. The steepest neighbor's part of the test is computed once per steepest neighbor,
        when a test first needs it."""
        if self._steepest < 0 or h_dot >= 0:
            return True  # nothing descends yet, or ub is in the half-space or on its plane
        if self._sine_term_stale:
            self._sine_term = self._length * self._ub_squared_length - self._dot * self._dot
            self._sine_term_stale = False
        return not half_space_less_steep_from_terms(
            h_dot, h_squared_length, self._length, self._sine_term
        )


class KDTreeIndex(NeighborIndex):
    """The cone k-d tree's index, over a graph of dimension 3 or more whose out-neighbors are
    arranged by :func:`arrange_all` with the same scan out-degree and leaf size: the frozen
    copy's. It holds where each face starts, for each vertex with more than the scan
    out-degree."""

    __slots__ = ("_view", "face_starts", "leaf_size", "scan_out_degree")

    def __init__(
        self,
        view: GraphView,
        face_starts: Sequence[FaceStarts],
        scan_out_degree: int,
        leaf_size: int,
    ) -> None:
        """``face_starts[u]``: where each face starts in ``u``'s out-neighbors, ``()`` for a
        vertex that is scanned."""
        if view.dimension < 3:
            raise ValueError("The cone k-d tree is for graphs of dimension 3 or more.")
        self._view = view
        self.face_starts = face_starts
        self.scan_out_degree = scan_out_degree
        self.leaf_size = leaf_size

    def search(self, beacon: int) -> NeighborSearch:
        return KDTreeSearch(self._view, beacon, self)
