"""What the algorithms ask a neighbor index for: the steepest step of any vertex toward one beacon
(MODEL.md §4, §5, §7). A geometric search computes each step from the coordinates
(``GeometricSearch``); a precomputed one looks it up (``PrecomputedSearch``)."""

from abc import ABC, abstractmethod

from beacon_attraction._indexes.steps import Step


class NeighborSearch(ABC):
    """The steepest step of each vertex toward one beacon. Not thread-safe: a search may keep
    state between steps, so each thread uses its own."""

    def __init__(self, beacon: int) -> None:
        self._beacon = beacon

    @abstractmethod
    def steepest(self, u: int) -> Step:
        """The steepest step from vertex ``u`` toward the beacon."""


class NeighborIndex(ABC):
    """How a graph finds its steps: one per graph view, creating a search per beacon."""

    @abstractmethod
    def search(self, beacon: int) -> NeighborSearch:
        """A search for the steps toward ``beacon``. A search serves one thread."""
