"""One steepest step: what happens to an object at a vertex (MODEL.md §4, §5)."""

from enum import Enum


class StepKind(Enum):
    """The outcome of one steepest step from a vertex."""

    AT_BEACON = "at_beacon"
    """The vertex is the beacon (R7)."""
    MOVES = "moves"
    """The object reaches the step's next vertex, its steepest neighbor."""
    TIE = "tie"
    """Two steepest directions tie (R2)."""
    NO_DESCENT = "no_descent"
    """No direction decreases the distance (R3)."""
    DEAD_POINT = "dead_point"
    """The object leaves toward the step's next vertex and stops inside their segment (P3)."""


type Step = tuple[StepKind, int]
"""A step's kind, and its next vertex: the chosen neighbor for ``MOVES`` and ``DEAD_POINT``,
``-1`` otherwise."""

AT_BEACON: Step = (StepKind.AT_BEACON, -1)
TIE: Step = (StepKind.TIE, -1)
NO_DESCENT: Step = (StepKind.NO_DESCENT, -1)
