"""Properties of the predicates (conformance/PROPERTIES.md, "Predicates"), on the "Components"
recipe: vectors mixing small components, where ties and right angles are frequent, with
components far beyond any fixed-width integer."""

from fractions import Fraction

from hypothesis import assume, given
from hypothesis import strategies as st

from beacon_attraction._numerics.predicates import (
    P3Region,
    angular_order,
    face,
    face_coordinate_order,
    half_space_less_steep,
    p1,
    p2,
    p2_cosine,
    p2_tangent,
    p3,
)
from beacon_attraction._numerics.vectors import cross, dot

COMPONENTS = st.one_of(st.integers(-6, 6), st.integers(-(2**200), 2**200))


def vectors(dimension: int) -> st.SearchStrategy[tuple[int, ...]]:
    return st.tuples(*[COMPONENTS] * dimension)


def descending(pq: tuple[int, ...], pb: tuple[int, ...]) -> tuple[int, ...]:
    """``pq``, or its opposite, so that it passes P1; a direction at a right angle is skipped."""
    product = dot(pq, pb)
    assume(product != 0)
    if product < 0:
        return tuple(-x for x in pq)
    return pq


@given(vectors(2), vectors(2), vectors(2))
def test_p2_tangent_form_equals_cosine_form(
    pq: tuple[int, ...], pr: tuple[int, ...], pb: tuple[int, ...]
) -> None:
    pq, pr = descending(pq, pb), descending(pr, pb)
    tangent = p2_tangent(dot(pq, pb), abs(cross(pq, pb)), dot(pr, pb), abs(cross(pr, pb)))
    cosine = p2_cosine(dot(pq, pb), dot(pq, pq), dot(pr, pb), dot(pr, pr))
    assert tangent == cosine


@given(st.integers(1, 6).flatmap(lambda d: st.tuples(vectors(d), vectors(d), vectors(d))))
def test_p2_is_antisymmetric(
    vectors: tuple[tuple[int, ...], tuple[int, ...], tuple[int, ...]],
) -> None:
    pq, pr, pb = vectors
    pq, pr = descending(pq, pb), descending(pr, pb)
    assert p2(pq, pr, pb) == -p2(pr, pq, pb)


@given(st.integers(-(2**100), 2**100), st.integers(1, 2**100))
def test_p3_region_follows_t(n: int, m: int) -> None:
    t = Fraction(n, m)
    expected = P3Region.REACH_U if t <= 0 else P3Region.REACH_V if t >= 1 else P3Region.INTERIOR
    assert p3(n, m) is expected


def nonzero(pq: tuple[int, ...]) -> tuple[int, ...]:
    """``pq``, unless it is the zero vector, which has no direction: then it is skipped."""
    assume(any(pq))
    return pq


@given(vectors(2), vectors(2))
def test_angular_order_is_antisymmetric(pq: tuple[int, ...], pr: tuple[int, ...]) -> None:
    pq, pr = nonzero(pq), nonzero(pr)
    assert angular_order(pq, pr) == -angular_order(pr, pq)


def quarter_turns(pq: tuple[int, ...]) -> tuple[int, Fraction]:
    """An exact key for the angle of ``pq``, independent of the angular order's: the quarter
    turns clockwise that bring it to ``x > 0, y ≥ 0``, then its slope ``y/x`` there."""
    x, y = pq
    turns = 0
    while not (x > 0 and y >= 0):
        x, y = y, -x  # a quarter turn clockwise
        turns += 1
    return turns, Fraction(y, x)


@given(vectors(2), vectors(2))
def test_angular_order_follows_the_angle(pq: tuple[int, ...], pr: tuple[int, ...]) -> None:
    pq, pr = nonzero(pq), nonzero(pr)
    key_q, key_r = quarter_turns(pq), quarter_turns(pr)
    expected = (key_q > key_r) - (key_q < key_r)
    assert angular_order(pq, pr) == expected


@given(st.integers(3, 6).flatmap(lambda d: st.tuples(vectors(d), vectors(d))))
def test_a_direction_points_through_its_face(
    vectors: tuple[tuple[int, ...], tuple[int, ...]],
) -> None:
    """Every direction of face (i, s) has |pqⱼ| ≤ s·pqᵢ for every axis j, strictly below the
    lower axes (a tie goes to the lowest); and the face coordinate order is antisymmetric."""
    pq, pr = nonzero(vectors[0]), nonzero(vectors[1])
    on = face(pq)
    i, s = on
    assert all(abs(x) <= s * pq[i] for x in pq)
    assert all(abs(pq[j]) < s * pq[i] for j in range(i))
    if face(pr) == on:
        for axis in range(len(pq)):
            if axis != i:
                order = face_coordinate_order(pq, pr, on, axis)
                assert order == -face_coordinate_order(pr, pq, on, axis)


SMALL = st.integers(-4, 4)
SMALL_VECTORS = st.tuples(SMALL, SMALL, SMALL)


@given(SMALL_VECTORS, SMALL_VECTORS, SMALL_VECTORS, SMALL_VECTORS)
def test_the_half_space_test_rules_out_only_strictly_less_steep_directions(
    h: tuple[int, ...], pq: tuple[int, ...], pr: tuple[int, ...], pb: tuple[int, ...]
) -> None:
    """When the test rules the half-space ``h·pr ≥ 0`` out, every direction ``pr`` in it fails P1,
    or P2 prefers ``pq``. Small components make planes through ``pq`` and ties frequent."""
    pq = descending(pq, pb)
    pr = nonzero(pr)
    if dot(h, pr) < 0:
        pr = tuple(-x for x in pr)  # the opposite direction is in the half-space
    if half_space_less_steep(h, pq, pb):
        assert not p1(pr, pb) or p2(pq, pr, pb) > 0
