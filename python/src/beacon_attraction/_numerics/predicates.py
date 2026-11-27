"""The exact predicates P1–P3 (MODEL.md §5): every decision of the model is one of them. The
neighbor indexes add their own, which only choose the neighbors a step considers (MODEL.md §7):
the angular order of the circular index, and the cube face, the face coordinate order and the
half-space test of the cone k-d tree.

An object at ``p`` may move along ``pq`` (or ``pr``), and ``pb`` points to the beacon. Python
integers are unbounded (MODEL.md §8.3), so every predicate is exact with no size limit.

Each of P1 and P2 has two forms: one from the vectors, and one from the numbers a search measures
once per direction (``pq·pb``, and ``|pq × pb|`` or ``|pq|²``), so that a step computes each
number once (MODEL.md §5, P2).
"""

from collections.abc import Sequence
from enum import Enum
from typing import NamedTuple

from beacon_attraction._numerics.vectors import cross, dot


class P3Region(Enum):
    """Where the interior points of an edge from ``u`` to ``v`` go (MODEL.md §5, P3)."""

    REACH_U = "reach_u"
    """``t ≤ 0``: they reach ``u``."""
    INTERIOR = "interior"
    """``0 < t < 1``: they stop at the dead point, the foot of the perpendicular from ``b``."""
    REACH_V = "reach_v"
    """``t ≥ 1``: they reach ``v``."""


def p1(pq: Sequence[int], pb: Sequence[int]) -> bool:
    """P1: moving along ``pq`` decreases the distance to the beacon, ``pq·pb > 0``."""
    return p1_from_dot(dot(pq, pb))


def p1_from_dot(dot_q: int) -> bool:
    """P1 from the direction's number ``pq·pb``, which a search also needs for P2 and P3."""
    return dot_q > 0


def p2_tangent(dot_q: int, cross_q: int, dot_r: int, cross_r: int) -> int:
    """P2, tangent form (2D only), from each direction's numbers ``pq·pb`` and ``|pq × pb|``.

    Returns 1 if ``pq`` is strictly steeper (a smaller angle to ``pb``), -1 if ``pr`` is, and
    0 on a tie (R2). Both directions must pass P1.
    """
    _require_p1(dot_q, dot_r)
    # pq steeper ⇔ |pq × pb|·(pr·pb) < |pr × pb|·(pq·pb)
    return _sign(cross_r * dot_q - cross_q * dot_r)


def p2_cosine(dot_q: int, squared_length_q: int, dot_r: int, squared_length_r: int) -> int:
    """P2, cosine form (any dimension), from each direction's numbers ``pq·pb`` and ``|pq|²``.

    Same answer as :func:`p2_tangent` in 2D. Both directions must pass P1.
    """
    _require_p1(dot_q, dot_r)
    # pq steeper ⇔ (pq·pb)²·|pr|² > (pr·pb)²·|pq|²
    return _sign(dot_q * dot_q * squared_length_r - dot_r * dot_r * squared_length_q)


def p2(pq: Sequence[int], pr: Sequence[int], pb: Sequence[int]) -> int:
    """P2 from the vectors, in the form the dimension calls for (MODEL.md §5): the tangent
    form in 2D, the cosine form otherwise."""
    if len(pb) == 2:
        return p2_tangent(dot(pq, pb), abs(cross(pq, pb)), dot(pr, pb), abs(cross(pr, pb)))
    return p2_cosine(dot(pq, pb), dot(pq, pq), dot(pr, pb), dot(pr, pr))


def p3(n: int, m: int) -> P3Region:
    """P3 from its integers, for the edge from ``u`` to ``v``: ``n = ub·uv`` and ``m = |uv|²``.

    ``t = n / m`` is never computed: the region follows from comparing ``n`` with 0 and ``m``.
    """
    if m <= 0:
        raise ValueError("m = |uv|² must be positive.")
    if n <= 0:
        return P3Region.REACH_U
    if n >= m:
        return P3Region.REACH_V
    return P3Region.INTERIOR


def angular_order(pq: Sequence[int], pr: Sequence[int]) -> int:
    """The angular order of two nonzero 2D directions, counterclockwise from the positive x axis
    (MODEL.md §7): -1 if ``pq`` comes first, 1 if ``pr`` does, and 0 if they point the same way.

    The upper half (angles in [0°, 180°)) comes first; within a half, ``pq`` comes first when
    ``pr`` is counterclockwise from it, ``pq × pr > 0``.
    """
    pq_upper = _in_upper_half(pq)
    if pq_upper != _in_upper_half(pr):
        if pq_upper:
            return -1
        return 1
    return -_sign(cross(pq, pr))


class CubeFace(NamedTuple):
    """A face of the cube centered at a vertex (MODEL.md §7, cone k-d tree): face ``(i, s)`` holds
    the directions whose largest component in absolute value is on axis ``i``, with sign ``s``."""

    axis: int
    sign: int
    """1 or -1."""

    @property
    def number(self) -> int:
        """The face's number, from 0 to ``2d − 1``: ``2i``, plus 1 on the negative side."""
        return 2 * self.axis + (self.sign < 0)

    @classmethod
    def from_number(cls, number: int) -> CubeFace:
        """The face numbered ``number``."""
        axis, negative = divmod(number, 2)
        return cls(axis, 1 - 2 * negative)


def face(pq: Sequence[int]) -> CubeFace:
    """The face of the cube that the nonzero direction ``pq`` points through (MODEL.md §7): the
    axis of its largest component in absolute value, the lowest such axis on ties, and that
    component's sign."""
    magnitudes = [abs(x) for x in pq]
    axis = magnitudes.index(max(magnitudes))  # the first: the lowest axis on ties
    if pq[axis] > 0:
        return CubeFace(axis, 1)
    return CubeFace(axis, -1)


def face_coordinate_order(pq: Sequence[int], pr: Sequence[int], on: CubeFace, axis: int) -> int:
    """The order of two directions of face ``on`` by their face coordinate on ``axis``
    (MODEL.md §7): ``pqⱼ / (s·pqᵢ)`` against ``prⱼ / (s·prᵢ)``. -1 if ``pq``'s is smaller, 1 if
    ``pr``'s is, 0 if they are equal. Both denominators are positive (``s·pqᵢ = |pqᵢ|`` on the
    face), so cross-multiplying keeps the order."""
    return _sign(pq[axis] * abs(pr[on.axis]) - pr[axis] * abs(pq[on.axis]))


def half_space_less_steep(h: Sequence[int], pq: Sequence[int], pb: Sequence[int]) -> bool:
    """The half-space test (MODEL.md §7, cone k-d tree): whether every direction ``pr`` with
    ``h·pr ≥ 0`` is strictly less steep than ``pq``, which must pass P1."""
    dot_q = dot(pq, pb)
    if not p1_from_dot(dot_q):
        raise ValueError("The half-space test compares with a direction that passes P1.")
    squared_length = dot(pq, pq)
    sine_term = squared_length * dot(pb, pb) - dot_q * dot_q
    return half_space_less_steep_from_terms(dot(h, pb), dot(h, h), squared_length, sine_term)


def half_space_less_steep_from_terms(
    h_dot: int, h_squared_length: int, squared_length: int, sine_term: int
) -> bool:
    """The half-space test from its numbers: ``h·pb`` and ``|h|²`` for the half-space, then
    ``|pq|²`` and ``sine_term = |pq|²·|pb|² − (pq·pb)²`` for a ``pq`` that passes P1. A search
    keeps ``sine_term`` while its steepest neighbor so far stays the same."""
    if h_dot >= 0:
        return False  # pb is in the half-space, or on its plane
    # sin² of the angle from pb to the half-space against sin² of the angle from pb to pq, both
    # multiplied by |h|²·|pq|²·|pb|²: (h·pb)²·|pq|² > |h|²·(|pq|²·|pb|² − (pq·pb)²).
    return h_dot * h_dot * squared_length > h_squared_length * sine_term


def _in_upper_half(pq: Sequence[int]) -> bool:
    """Angles in [0°, 180°): ``y > 0``, or ``y = 0`` and ``x > 0``."""
    x, y = pq
    return y > 0 or (y == 0 and x > 0)


def _require_p1(dot_q: int, dot_r: int) -> None:
    """P2 is defined only for directions that pass P1: squaring would lose the sign."""
    if dot_q <= 0 or dot_r <= 0:
        raise ValueError("P2 compares only directions that pass P1 (pq·pb > 0 and pr·pb > 0).")


def _sign(value: int) -> int:
    """-1, 0 or 1, as ``value`` is negative, zero or positive."""
    if value > 0:
        return 1
    if value < 0:
        return -1
    return 0
