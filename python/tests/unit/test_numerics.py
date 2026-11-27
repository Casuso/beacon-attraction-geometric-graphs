"""The exact arithmetic (MODEL.md §5, §8): vectors, predicates and the precision of a graph."""

from decimal import Decimal
from fractions import Fraction

import pytest

from beacon_attraction._numerics.precision import Precision
from beacon_attraction._numerics.predicates import P3Region, p1, p2, p2_cosine, p2_tangent, p3
from beacon_attraction._numerics.vectors import cross, direction, dot


def test_vectors() -> None:
    assert direction((1, 2), (4, 6)) == (3, 4)
    assert dot((3, 4), (2, -1)) == 2
    assert cross((1, 0), (0, 1)) == 1  # counterclockwise
    assert cross((0, 1), (1, 0)) == -1


def test_p1_is_a_positive_dot_product() -> None:
    assert p1((3, 0), (4, 3))
    assert not p1((0, 0), (4, 3))  # no move
    assert not p1((-3, 4), (4, 3))  # a right angle: zero rate (R3)


def test_p2_example_of_the_explainer() -> None:
    # pb = (4,3): (2,2) beats (3,0), since 14²·9 = 1764 > 12²·8 = 1152.
    assert p2((2, 2), (3, 0), (4, 3)) == 1
    assert p2((3, 0), (2, 2), (4, 3)) == -1


def test_p2_tie_in_both_forms() -> None:
    # (1,1) and (1,-1) are both 45° from (1,0).
    assert p2((1, 1), (1, -1), (1, 0)) == 0
    assert p2_tangent(1, 1, 1, 1) == 0
    assert p2_cosine(1, 2, 1, 2) == 0


def test_p2_requires_p1() -> None:
    with pytest.raises(ValueError, match="P1"):
        p2_cosine(0, 1, 1, 1)
    with pytest.raises(ValueError, match="P1"):
        p2_tangent(1, 0, -1, 0)


def test_p3_example_of_the_model() -> None:
    # MODEL.md §5: u = (0,0), v = (4,1), b = (1,0) gives n = 4, m = 17, and f = (16, 4)/17.
    u, v, b = (0, 0), (4, 1), (1, 0)
    uv, ub = direction(u, v), direction(u, b)
    n, m = dot(ub, uv), dot(uv, uv)

    assert (n, m) == (4, 17)
    assert p3(n, m) is P3Region.INTERIOR
    numerators = [m * ui + n * uvi for ui, uvi in zip(u, uv, strict=True)]
    assert Precision(0).to_fractions(numerators, m) == (Fraction(16, 17), Fraction(4, 17))


def test_p3_regions_and_bounds() -> None:
    assert p3(0, 4) is P3Region.REACH_U
    assert p3(-1, 4) is P3Region.REACH_U
    assert p3(3, 4) is P3Region.INTERIOR
    assert p3(4, 4) is P3Region.REACH_V  # t = 1: R9's closed boundary
    with pytest.raises(ValueError):
        p3(1, 0)


@pytest.mark.parametrize(
    ("value", "scaled"),
    [
        (4, 400),
        ("2.25", 225),
        (2.25, 225),
        (Decimal("-0.75"), -75),
        (0.1, 10),
        ("1e2", 10_000),
        ("-0", 0),
    ],
)
def test_precision_scales_every_input_type(value: int | Decimal | str | float, scaled: int) -> None:
    assert Precision(2).scale(value) == scaled


def test_precision_reports_too_many_decimals() -> None:
    assert Precision(2).scale("0.125") is None
    assert Precision(0).scale(0.5) is None
    assert Precision(1).scale(1 / 3) is None  # read as 0.3333333333333333


def test_precision_rejects_what_is_not_a_coordinate() -> None:
    precision = Precision(2)
    with pytest.raises(TypeError):
        precision.scale(True)
    with pytest.raises(TypeError):
        precision.scale(None)  # type: ignore[arg-type]
    not_numbers: list[float | str] = [float("nan"), float("inf"), "NaN", "not a number"]
    for value in not_numbers:
        with pytest.raises(ValueError):
            precision.scale(value)


def test_precision_bounds() -> None:
    assert Precision(0).decimals == 0
    assert Precision(28).decimals == 28
    for bad in [-1, 29]:
        with pytest.raises(ValueError):
            Precision(bad)
    for wrong in [True, 2.0]:
        with pytest.raises(TypeError):
            Precision(wrong)  # type: ignore[arg-type]


def test_precision_outputs_are_exact() -> None:
    precision = Precision(2)
    assert precision.to_decimal(225) == Decimal("2.25")
    assert precision.to_decimal(-75) == Decimal("-0.75")
    assert str(precision.to_decimal(400)) == "4.00"
    big = 10**40 + 1  # more digits than a default Decimal context keeps
    assert Fraction(Precision(28).to_decimal(big)) == Fraction(big, 10**28)
