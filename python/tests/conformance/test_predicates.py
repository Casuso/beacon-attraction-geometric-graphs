"""conformance/predicates: P1, P2 and P3 on explicit integer vectors (MODEL.md §5), and the
predicates of the neighbor indexes (MODEL.md §7): the angular order of the circular index, and the
cube face and the half-space test of the cone k-d tree."""

from fractions import Fraction

import pytest

from beacon_attraction._numerics.predicates import (
    CubeFace,
    P3Region,
    angular_order,
    face,
    half_space_less_steep,
    p1,
    p2,
    p2_cosine,
    p2_tangent,
    p3,
)
from beacon_attraction._numerics.vectors import cross, direction, dot
from tests.support.conformance import case, case_names, integers

pytestmark = pytest.mark.conformance


@pytest.mark.parametrize("name", case_names("predicates/p1.json"))
def test_p1(name: str) -> None:
    c = case("predicates/p1.json", name)
    assert p1(integers(c["pq"]), integers(c["pb"])) is c["expected"]


@pytest.mark.parametrize("name", case_names("predicates/p2.json"))
def test_p2(name: str) -> None:
    c = case("predicates/p2.json", name)
    pq, pr, pb = integers(c["pq"]), integers(c["pr"]), integers(c["pb"])

    assert p2(pq, pr, pb) == c["expected"]
    # Every dimension has the cosine form; in 2D, the tangent form must agree with it.
    assert p2_cosine(dot(pq, pb), dot(pq, pq), dot(pr, pb), dot(pr, pr)) == c["expected"]
    if len(pb) == 2:
        assert (
            p2_tangent(dot(pq, pb), abs(cross(pq, pb)), dot(pr, pb), abs(cross(pr, pb)))
            == c["expected"]
        )


@pytest.mark.parametrize("name", case_names("predicates/p3.json"))
def test_p3(name: str) -> None:
    c = case("predicates/p3.json", name)
    u, v, b = integers(c["u"]), integers(c["v"]), integers(c["b"])
    uv, ub = direction(u, v), direction(u, b)
    n, m = dot(ub, uv), dot(uv, uv)

    assert p3(n, m) is P3Region(c["expected"]["region"])
    assert Fraction(n, m) == Fraction(c["expected"]["t"])


@pytest.mark.parametrize("name", case_names("predicates/angular-order.json"))
def test_angular_order(name: str) -> None:
    c = case("predicates/angular-order.json", name)
    pq, pr = integers(c["pq"]), integers(c["pr"])

    assert angular_order(pq, pr) == c["expected"]


@pytest.mark.parametrize("name", case_names("predicates/cube-face.json"))
def test_cube_face(name: str) -> None:
    c = case("predicates/cube-face.json", name)
    expected = CubeFace(c["expected"]["axis"], c["expected"]["sign"])

    assert face(integers(c["pq"])) == expected


@pytest.mark.parametrize("name", case_names("predicates/half-space.json"))
def test_half_space(name: str) -> None:
    c = case("predicates/half-space.json", name)
    h, pq, pb = integers(c["h"]), integers(c["pq"]), integers(c["pb"])

    assert half_space_less_steep(h, pq, pb) is c["expected"]
