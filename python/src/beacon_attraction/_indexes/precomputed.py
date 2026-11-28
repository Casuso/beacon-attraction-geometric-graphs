"""Every steepest step, computed once (MODEL.md §7, "Precomputed"): for each beacon, a row with
the step of every vertex toward it, found by the index the copy would use otherwise. A step is
then a lookup, ``O(1)``. It holds ``V²`` steps of 4 bytes each.

A row stores each step as its number in the graph's list of the ``2V + 3`` steps there can be:
``v`` for a move to ``v``, ``V + v`` for a dead point on the segment toward ``v``, then
``2V``, ``2V + 1`` and ``2V + 2`` for the beacon, a tie and no descent. A lookup then reads two
lists and builds nothing: every search hands out the same step tuples.
"""

from array import array
from collections.abc import Sequence

from beacon_attraction._indexes.search import NeighborIndex, NeighborSearch
from beacon_attraction._indexes.steps import AT_BEACON, NO_DESCENT, TIE, Step, StepKind

ROW_TYPECODE = "i"
"""A row's entries: C ``int``s, 4 bytes on every platform CPython supports."""


def all_steps(vertex_count: int) -> tuple[Step, ...]:
    """Every step a graph of ``vertex_count`` vertices can have, each at its number."""
    moves = [(StepKind.MOVES, v) for v in range(vertex_count)]
    dead_points = [(StepKind.DEAD_POINT, v) for v in range(vertex_count)]
    return (*moves, *dead_points, AT_BEACON, TIE, NO_DESCENT)


def step_number(step: Step, vertex_count: int) -> int:
    """The number of ``step`` in :func:`all_steps`: what a row stores."""
    kind, next_vertex = step
    match kind:
        case StepKind.MOVES:
            return next_vertex
        case StepKind.DEAD_POINT:
            return vertex_count + next_vertex
        case StepKind.AT_BEACON:
            return 2 * vertex_count
        case StepKind.TIE:
            return 2 * vertex_count + 1
        case StepKind.NO_DESCENT:
            return 2 * vertex_count + 2
    raise ValueError(f"Unknown step kind {kind!r}.")


class PrecomputedSearch(NeighborSearch):
    """The steps toward one beacon, looked up in its row. It computes nothing."""

    def __init__(self, beacon: int, row: Sequence[int], steps: Sequence[Step]) -> None:
        super().__init__(beacon)
        self._row = row
        self._steps = steps

    def steepest(self, u: int) -> Step:
        return self._steps[self._row[u]]


class PrecomputedIndex(NeighborIndex):
    """Every step of a frozen copy, one row per beacon, computed by ``computed``: the index the
    copy would search otherwise, which the copy keeps its neighbor order for."""

    __slots__ = ("_rows", "_steps")

    def __init__(self, vertex_count: int, computed: NeighborIndex) -> None:
        self._steps = all_steps(vertex_count)
        self._rows = [self._row(computed, b, vertex_count) for b in range(vertex_count)]

    @staticmethod
    def _row(computed: NeighborIndex, beacon: int, vertex_count: int) -> array[int]:
        """Every vertex's step toward ``beacon``, by number: ``V`` steps."""
        search = computed.search(beacon)
        return array(
            ROW_TYPECODE,
            (step_number(search.steepest(u), vertex_count) for u in range(vertex_count)),
        )

    def search(self, beacon: int) -> NeighborSearch:
        return PrecomputedSearch(beacon, self._rows[beacon], self._steps)
