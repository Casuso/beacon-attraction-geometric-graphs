"""Vector arithmetic on integer coordinates (MODEL.md, Notation).

A direction is named by its two points, start first: ``uv = v − u``. Directions are never
normalized, so every value here is an exact integer.
"""

from collections.abc import Sequence
from operator import mul

type Vector = tuple[int, ...]


def direction(start: Sequence[int], end: Sequence[int]) -> Vector:
    """The direction from ``start`` toward ``end``: ``end − start``."""
    return tuple(e - s for s, e in zip(start, end, strict=True))


def dot(left: Sequence[int], right: Sequence[int]) -> int:
    """The dot product ``left·right``."""
    return sum(map(mul, left, right, strict=True))


def cross(left: Sequence[int], right: Sequence[int]) -> int:
    """The 2D cross product ``left × right``: positive when ``right`` is counterclockwise from
    ``left``."""
    return left[0] * right[1] - left[1] * right[0]
