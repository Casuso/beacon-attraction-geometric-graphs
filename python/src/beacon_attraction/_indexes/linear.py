"""The linear scan (MODEL.md §7): every neighbor, ``O(deg u)`` per step, in any dimension. The
only index of a mutable graph, which changes too often to keep a structure."""

from beacon_attraction._graph.view import GraphView
from beacon_attraction._indexes.geometric import GeometricSearch
from beacon_attraction._indexes.search import NeighborIndex, NeighborSearch


class LinearSearch(GeometricSearch):
    """The steepest neighbor by considering every out-neighbor."""

    def _find_steepest(self, u: int) -> None:
        for v in self._view.out_neighbors[u]:
            self._consider(v)


class LinearIndex(NeighborIndex):
    """The linear scan's index: no structure, a search per beacon."""

    __slots__ = ("_view",)

    def __init__(self, view: GraphView) -> None:
        self._view = view

    def search(self, beacon: int) -> NeighborSearch:
        return LinearSearch(self._view, beacon)
