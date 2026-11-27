"""The steepest step, decided the same way by every neighbor index (MODEL.md §4, §5, §7)."""

from abc import ABC, abstractmethod

from beacon_attraction._graph.view import GraphView, Position
from beacon_attraction._indexes.steps import AT_BEACON, NO_DESCENT, TIE, Step, StepKind
from beacon_attraction._numerics.predicates import P3Region, p1_from_dot, p2_cosine, p2_tangent, p3
from beacon_attraction._numerics.vectors import Vector, cross, direction, dot


class NeighborSearch(ABC):
    """The steepest step of each vertex toward one beacon. An index's search writes only
    :meth:`_find_steepest`: a walk over its structure that calls :meth:`_consider` on every
    neighbor that can be the steepest. The selection (P1, P2, ties) and P3 are here, once.

    Each direction is measured once (MODEL.md §5): its number ``uv·ub`` serves P1, P2 and P3's
    ``n``, and P2's second number is ``|uv × ub|`` in 2D (the tangent form) or ``|uv|²``
    otherwise (the cosine form). Not thread-safe: it keeps the steepest neighbor so far.
    """

    def __init__(self, view: GraphView, beacon: int) -> None:
        self._view = view
        self._coordinates = view.coordinates
        self._beacon = beacon
        self._pb = view.coordinates[beacon]
        self._planar = view.dimension == 2
        # The current step: its vertex and ub = b − u.
        self._pu: Position = ()
        self._ub: Vector = ()
        # The steepest neighbor so far, -1 while none descends, with its numbers.
        self._steepest = -1
        self._tie = False  # another neighbor is exactly as steep
        self._dot = 0  # uv·ub: P1, P2, and P3's n
        self._term = 0  # P2's second number: |uv × ub| (2D) or |uv|²
        self._length = 0  # |uv|²: P3's m

    def steepest(self, u: int) -> Step:
        """R1–R3 and P1–P3 at vertex ``u``: the steepest neighbor, a tie, or none; then P3
        toward the chosen neighbor."""
        if u == self._beacon:
            return AT_BEACON
        self._pu = self._coordinates[u]
        self._ub = direction(self._pu, self._pb)
        self._steepest = -1
        self._tie = False
        self._find_steepest(u)
        if self._steepest < 0:
            return NO_DESCENT
        if self._tie:
            return TIE
        # P1 gave n > 0, so P3 is INTERIOR or REACH_V, never REACH_U.
        if p3(self._dot, self._length) is P3Region.INTERIOR:
            return (StepKind.DEAD_POINT, self._steepest)  # it stops inside the segment
        return (StepKind.MOVES, self._steepest)  # it reaches the neighbor

    @abstractmethod
    def _find_steepest(self, u: int) -> None:
        """The walk of the index: calls :meth:`_consider` on every neighbor of ``u`` that can be
        the steepest (at least those)."""

    def _consider(self, v: int) -> bool:
        """Offers neighbor ``v`` of the current vertex: P1, then P2 against the steepest so far,
        with ties (R2). The order of the offers does not matter, and a neighbor may be offered
        more than once. Returns whether ``v`` is now the steepest so far."""
        if v == self._steepest:
            return False  # comparing it with itself would look like a tie
        uv = direction(self._pu, self._coordinates[v])
        dot_v = dot(uv, self._ub)
        if not p1_from_dot(dot_v):
            return False  # moving toward v does not decrease the distance
        if self._planar:
            term = abs(cross(uv, self._ub))
        else:
            term = dot(uv, uv)
        if self._steepest >= 0:
            if self._planar:
                steeper = p2_tangent(dot_v, term, self._dot, self._term)
            else:
                steeper = p2_cosine(dot_v, term, self._dot, self._term)
            if steeper < 0:
                return False  # less steep than the steepest so far
            if steeper == 0:
                self._tie = (
                    True  # unless a later, steeper neighbor clears it (P2 is a strict weak order)
                )
                return False
        self._steepest = v
        self._tie = False
        self._dot = dot_v
        self._term = term
        if self._planar:
            self._length = dot(uv, uv)
        else:
            self._length = term
        return True


class NeighborIndex(ABC):
    """How a graph finds its steps: one per graph view, creating a search per beacon."""

    @abstractmethod
    def search(self, beacon: int) -> NeighborSearch:
        """A search for the steps toward ``beacon``. A search serves one thread."""
