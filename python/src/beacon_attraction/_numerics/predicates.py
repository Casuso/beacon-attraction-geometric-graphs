"""The exact predicates P1–P3 (MODEL.md §5): every decision of the model is one of them. The
neighbor indexes add their own, which only choose the neighbors a step considers (MODEL.md §7):
the angular order of the circular index.

An object at ``p`` may move along ``pq`` (or ``pr``), and ``pb`` points to the beacon. Python
integers are unbounded (MODEL.md §8.3), so every predicate is exact with no size limit.

Each of P1 and P2 has two forms: one from the vectors, and one from the numbers a search measures
once per direction (``pq·pb``, and ``|pq × pb|`` or ``|pq|²``), so that a step computes each
number once (MODEL.md §5, P2).
"""

from collections.abc import Sequence
from enum import Enum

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
