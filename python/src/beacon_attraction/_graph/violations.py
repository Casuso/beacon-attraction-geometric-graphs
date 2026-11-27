"""Why a graph operation is rejected (MODEL.md §2, M2): the violations it would cause."""

from collections.abc import Iterable
from dataclasses import dataclass


@dataclass(frozen=True, slots=True)
class Violation:
    """One way an operation would make a graph invalid. A vertex being added is referred to by
    the id it would get."""


@dataclass(frozen=True, slots=True)
class CoincidentVertices(Violation):
    """Two vertices at the same position, ``first < second``."""

    first: int
    second: int


@dataclass(frozen=True, slots=True)
class VertexInsideSegment(Violation):
    """A vertex in the interior of a segment it is not an endpoint of: an edge's or an arc's,
    smaller id first."""

    vertex: int
    segment: tuple[int, int]


@dataclass(frozen=True, slots=True)
class PrecisionExceeded(Violation):
    """A coordinate of the vertex has more decimals than the graph allows (MODEL.md §8.1).
    Reported alone: nothing else is checked."""

    vertex: int


@dataclass(frozen=True, slots=True)
class SelfLoop(Violation):
    """A link from a vertex to itself. Reported alone."""

    vertex: int


class GraphValidationError(ValueError):
    """An operation that would make the graph invalid; the graph is unchanged."""

    def __init__(self, violations: Iterable[Violation]) -> None:
        self.violations: tuple[Violation, ...] = tuple(violations)
        """Every violation the operation would cause."""
        listed = "; ".join(map(repr, self.violations))
        super().__init__(f"The operation would make the graph invalid: {listed}.")
