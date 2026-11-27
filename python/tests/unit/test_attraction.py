"""The attraction queries and their results (MODEL.md §4–§6; docs/PYTHON-API.md, "Attraction")."""

import dataclasses
from fractions import Fraction

import pytest

from beacon_attraction import (
    AttractionEnd,
    BeaconEnd,
    DeadPointEnd,
    DeadVertexEnd,
    DirectedGeometricGraph,
    GeometricGraph,
    StuckReason,
)


def forest_example() -> GeometricGraph:
    """The forest example of MODEL.md §6: beacon 0, three trees."""
    points = [(0, 0), (2, 0), (4, 1), (-2, 4), (2, 4), (-4, 6), (6, -4), (8, -2)]
    return GeometricGraph.from_points(
        points, edges=[(0, 1), (1, 2), (3, 4), (5, 3), (6, 7)], decimals=0
    )


def test_the_paths_of_the_model_example() -> None:
    g = forest_example()

    assert g.attraction_path(0, 5).vertices == (5, 3)
    assert g.attraction_path(0, 5).end == DeadPointEnd((3, 4), (Fraction(0), Fraction(4)))
    assert g.attraction_path(0, 2).vertices == (2, 1, 0)
    assert g.attraction_path(0, 2).end == BeaconEnd(0)
    assert g.attraction_path(0, 7).end == DeadVertexEnd(6, StuckReason.NO_DESCENT)
    assert g.attraction_path(0, 0).vertices == (0,)  # a vertex at the beacon is attracted (R7)


def test_a_tree_reads_bottom_up_and_supports_the_python_protocols() -> None:
    t = forest_example().attraction_tree(0, 5)

    assert t.end == DeadPointEnd((3, 4), (Fraction(0), Fraction(4)))
    assert t.vertices == (3, 4, 5)
    assert t.nexts == (-1, -1, 3)  # 3 and 4 slide into the dead point, 5 moves to 3
    assert t.next_of(5) == 3
    assert 5 in t
    assert 0 not in t
    assert "5" not in t
    assert len(t) == 3
    assert list(t) == [3, 4, 5]
    with pytest.raises(ValueError):
        t.next_of(0)


def test_a_forest_builds_its_trees_on_demand() -> None:
    f = forest_example().attraction_forest(0)

    assert f.ends == (
        BeaconEnd(0),
        DeadPointEnd((3, 4), (Fraction(0), Fraction(4))),
        DeadVertexEnd(6, StuckReason.NO_DESCENT),
    )
    assert f.nexts == (-1, 0, 1, -1, -1, 3, -1, 6)
    assert f.end_of(5) == f.ends[1]
    assert isinstance(f.end_of(2), BeaconEnd)  # 2 is attracted
    assert f.build_tree(5) == forest_example().attraction_tree(0, 4)
    assert f.build_tree(5) is not f.build_tree(5)  # a new tree on each call
    with pytest.raises(IndexError):
        f.end_of(8)


def test_ends_are_matched_by_kind() -> None:
    def describe(end: AttractionEnd) -> str:
        match end:
            case BeaconEnd(vertex):
                return f"attracted, at {vertex}"
            case DeadVertexEnd(vertex, StuckReason.TIE):
                return f"tied at {vertex}"
            case DeadVertexEnd(vertex, _):
                return f"stuck at {vertex}"
            case DeadPointEnd(segment, point):
                return f"stopped on {segment} at {point}"
        return "unknown"

    f = forest_example().attraction_forest(0)
    assert [describe(end) for end in f.ends] == [
        "attracted, at 0",
        "stopped on (3, 4) at (Fraction(0, 1), Fraction(4, 1))",
        "stuck at 6",
    ]


def test_a_dead_point_is_identified_by_its_segment() -> None:
    a = DeadPointEnd((3, 4), (Fraction(0), Fraction(4)))
    b = DeadPointEnd((3, 4), (Fraction(1), Fraction(1)))

    assert a == b
    assert hash(a) == hash(b)
    assert a != DeadPointEnd((3, 5), (Fraction(0), Fraction(4)))
    assert a != BeaconEnd(3)


def test_results_are_immutable() -> None:
    path = forest_example().attraction_path(0, 2)
    with pytest.raises(dataclasses.FrozenInstanceError):
        path.end = BeaconEnd(1)  # type: ignore[misc]


def test_a_tie_stops_the_object() -> None:
    # R2: from (0,0), both (3,1) and (3,-1) are equally steep toward (4,0).
    g = GeometricGraph.from_points(
        [(0, 0), (4, 0), (3, 1), (3, -1)], edges=[(0, 2), (0, 3), (2, 1), (3, 1)], decimals=0
    )
    assert g.attraction_path(1, 0).end == DeadVertexEnd(0, StuckReason.TIE)
    assert g.attraction_beacon_tree(1).vertices == (1, 2, 3)


def test_a_right_angle_is_no_descent() -> None:
    # R3: the only edge of (0,1) points along x, at 90° from the beacon (0,0).
    g = GeometricGraph.from_points([(0, 0), (0, 1), (2, 1)], edges=[(1, 2)], decimals=0)
    assert g.attraction_path(0, 1).end == DeadVertexEnd(1, StuckReason.NO_DESCENT)


def test_the_foot_of_the_perpendicular_on_the_far_endpoint_still_reaches_it() -> None:
    # R9: with the angle at v exactly 90°, the object reaches v (t = 1).
    g = GeometricGraph.from_points([(0, 0), (4, 0), (4, 3)], edges=[(0, 1), (1, 2)], decimals=0)
    assert g.attraction_path(2, 0).vertices == (0, 1, 2)


def test_a_crossing_is_not_a_junction() -> None:
    # M3: edge 0–1 crosses edge 2–3 at (2,2). Under beacon 1, the object at 0 passes straight
    # through the crossing to 1. The object at 2 stops at (2,2), the foot of the perpendicular
    # on its own edge: it does not turn onto edge 0–1 there.
    points = [(0, 0), (4, 4), (0, 4), (4, 0)]
    g = GeometricGraph.from_points(points, edges=[(0, 1), (2, 3)], decimals=0)
    assert g.attraction_path(1, 0).vertices == (0, 1)
    end = g.attraction_path(1, 2).end
    assert end == DeadPointEnd((2, 3), (Fraction(2), Fraction(2)))
    assert isinstance(end, DeadPointEnd)
    assert end.point == (Fraction(2), Fraction(2))


def test_an_object_moves_only_along_the_arcs_that_leave_its_vertex() -> None:
    # MODEL.md §6, result 5: from 1 the only arc leads to 2, away from 0.
    d = DirectedGeometricGraph.from_points(
        [(0, 0), (4, 0), (8, 0)], arcs=[(0, 1), (1, 2), (2, 1)], decimals=0
    )
    assert d.attraction_beacon_tree(0).vertices == (0,)
    assert d.attraction_path(0, 1).end == DeadVertexEnd(1, StuckReason.NO_DESCENT)
    assert d.attraction_beacon_tree(2).vertices == (0, 1, 2)


def test_queries_check_their_vertex_ids() -> None:
    g = forest_example()
    with pytest.raises(IndexError):
        g.attraction_path(0, 8)
    with pytest.raises(IndexError):
        g.attraction_forest(-1)
    with pytest.raises(TypeError):
        g.attraction_beacon_tree(1.0)  # type: ignore[arg-type]


def test_a_dead_point_in_original_units() -> None:
    # MODEL.md §5: u = (0,0), v = (4,1), b = (1,0): the dead point is (16/17, 4/17), here at
    # one decimal, so the coordinates are tenths.
    g = GeometricGraph.from_points(
        [("0", "0"), ("0.4", "0.1"), ("0.1", "0")], edges=[(0, 1)], decimals=1
    )
    end = g.attraction_path(2, 0).end
    assert end == DeadPointEnd((0, 1), (Fraction(16, 170), Fraction(4, 170)))
    assert isinstance(end, DeadPointEnd)
    assert end.point == (Fraction(16, 170), Fraction(4, 170))
