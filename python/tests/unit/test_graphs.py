"""The graph classes (docs/PYTHON-API.md, "Graph lifecycle"; MODEL.md §2): building, validating,
reading, copying and freezing."""

from decimal import Decimal

import pytest

from beacon_attraction import (
    CoincidentVertices,
    DirectedGeometricGraph,
    FrozenDirectedGeometricGraph,
    FrozenGeometricGraph,
    GeometricGraph,
    GraphValidationError,
    PrecisionExceeded,
    SelfLoop,
    VertexInsideSegment,
)


def path_graph() -> GeometricGraph:
    """(0,0) – (2,0) – (4,1)."""
    return GeometricGraph.from_points([(0, 0), (2, 0), (4, 1)], edges=[(0, 1), (1, 2)], decimals=0)


def test_construction_checks_its_arguments() -> None:
    with pytest.raises(ValueError):
        GeometricGraph(0, 0)
    with pytest.raises(ValueError):
        GeometricGraph(2, 29)
    with pytest.raises(TypeError):
        GeometricGraph(2.0, 0)  # type: ignore[arg-type]
    with pytest.raises(TypeError):
        DirectedGeometricGraph(2, True)


def test_vertices_get_the_next_id_and_keep_their_exact_coordinates() -> None:
    g = GeometricGraph(2, 2)

    assert [g.add_vertex(0, 0), g.add_vertex("2.25", 1.5), g.add_vertex(Decimal("-0.75"), 4)] == [
        0,
        1,
        2,
    ]
    assert g.vertex_count == 3
    assert g.coordinates(1) == (Decimal("2.25"), Decimal("1.5"))
    assert str(g.coordinates(2)[1]) == "4.00"  # k = 2 decimals
    assert (g.dimension, g.decimals) == (2, 2)


def test_usage_errors_raise_python_exceptions() -> None:
    g = path_graph()
    with pytest.raises(ValueError, match="Expected 2 coordinates"):
        g.add_vertex(1, 2, 3)
    with pytest.raises(TypeError):
        g.add_vertex(True, 1)
    with pytest.raises(ValueError):
        g.add_vertex(float("nan"), 1)
    with pytest.raises(IndexError):
        g.add_edge(0, 7)
    with pytest.raises(IndexError):
        g.coordinates(-1)
    with pytest.raises(TypeError):
        g.neighbors("0")  # type: ignore[arg-type]


def test_a_coordinate_with_too_many_decimals_is_a_violation_reported_alone() -> None:
    g = GeometricGraph(2, 1)
    g.add_vertex(0, 0)

    with pytest.raises(GraphValidationError) as error:
        g.add_vertex("0.25", 0)

    assert error.value.violations == (PrecisionExceeded(1),)
    assert g.vertex_count == 1


def test_a_rejected_vertex_lists_every_violation_and_changes_nothing() -> None:
    # Two crossing edges, and a vertex at their crossing (conformance: vertex-at-crossing).
    g = GeometricGraph.from_points(
        [(0, 0), (4, 4), (0, 4), (4, 0)], edges=[(0, 1), (2, 3)], decimals=0
    )

    with pytest.raises(GraphValidationError) as error:
        g.add_vertex(2, 2)

    assert set(error.value.violations) == {
        VertexInsideSegment(4, (0, 1)),
        VertexInsideSegment(4, (2, 3)),
    }
    assert "VertexInsideSegment" in str(error.value)
    assert g.vertex_count == 4


def test_coincident_vertices_are_rejected() -> None:
    g = path_graph()
    with pytest.raises(GraphValidationError) as error:
        g.add_vertex(2, 0)
    assert error.value.violations == (CoincidentVertices(1, 3),)


def test_collinear_vertices_outside_an_edge_are_allowed() -> None:
    g = GeometricGraph.from_points([(0, 0), (2, 0)], edges=[(0, 1)], decimals=0)
    assert g.add_vertex(4, 0) == 2
    assert g.add_edge(1, 2)  # a path along a line


def test_edges_are_a_set() -> None:
    g = path_graph()

    assert not g.add_edge(1, 0)  # exists, in either order
    assert g.add_edge(0, 2)
    assert list(g.edges()) == [(0, 1), (0, 2), (1, 2)]
    assert g.edge_count == 3
    assert sorted(g.neighbors(0)) == [1, 2]
    assert g.has_edge(2, 0)
    assert g.remove_edge(2, 0)
    assert not g.remove_edge(0, 2)
    assert g.edge_count == 2


def test_a_self_loop_is_rejected_alone() -> None:
    g = path_graph()
    with pytest.raises(GraphValidationError) as error:
        g.add_edge(1, 1)
    assert error.value.violations == (SelfLoop(1),)


def test_an_edge_through_a_vertex_is_rejected() -> None:
    g = GeometricGraph.from_points([(0, 0), (1, 0), (2, 0)], decimals=0)
    with pytest.raises(GraphValidationError) as error:
        g.add_edge(0, 2)
    assert error.value.violations == (VertexInsideSegment(1, (0, 2)),)
    assert g.edge_count == 0


def test_a_move_checks_the_vertex_and_its_edges() -> None:
    # Vertex 4 sits below vertex 2, so moving 3 under it would put 4 inside edge (2, 3).
    points = [(0, 0), (4, 0), (2, 2), (5, 5), (2, -1)]
    g = GeometricGraph.from_points(points, edges=[(0, 1), (2, 3)], decimals=0)
    rejected = [
        ((2, 2, 0), VertexInsideSegment(2, (0, 1))),  # vertex 2 into edge (0, 1)
        ((0, 2, 2), CoincidentVertices(0, 2)),  # vertex 0 onto vertex 2
        ((3, 2, -2), VertexInsideSegment(4, (2, 3))),  # edge (2, 3) through vertex 4
    ]
    for (vertex, x, y), violation in rejected:
        with pytest.raises(GraphValidationError) as error:
            g.move_vertex(vertex, x, y)
        assert error.value.violations == (violation,)
    assert [g.coordinates(v) for v in range(5)] == [tuple(map(Decimal, p)) for p in points]

    g.move_vertex(3, 1, 3)
    assert g.coordinates(3) == (Decimal(1), Decimal(3))


def test_without_validation_only_precision_and_self_loops_are_checked() -> None:
    g = GeometricGraph(2, 0, validate=False)
    g.add_vertex(0, 0)
    g.add_vertex(0, 0)  # coincident, not checked
    g.add_vertex(2, 0)
    assert g.add_edge(0, 2)
    with pytest.raises(GraphValidationError):
        g.add_vertex("0.5", 0)
    with pytest.raises(GraphValidationError):
        g.add_edge(1, 1)


def test_arcs_go_one_way_and_share_their_segment() -> None:
    d = DirectedGeometricGraph.from_points(
        [(0, 0), (2, 0), (4, 0)], arcs=[(0, 2)], decimals=0, validate=False
    )
    assert d.has_arc(0, 2)
    assert not d.has_arc(2, 0)

    d = DirectedGeometricGraph.from_points([(0, 0), (4, 0), (2, 2)], arcs=[(0, 1)], decimals=0)
    assert d.add_arc(1, 0)  # the opposite arc: its segment exists, so it is not checked
    assert not d.add_arc(0, 1)  # exists
    assert list(d.arcs()) == [(0, 1), (1, 0)]
    assert d.arc_count == 2
    assert d.out_neighbors(0) == (1,)
    assert d.in_neighbors(0) == (1,)

    # The segment stays until its last arc goes: a vertex inside it is rejected until then.
    assert d.remove_arc(0, 1)
    with pytest.raises(GraphValidationError):
        d.add_vertex(2, 0)
    assert d.remove_arc(1, 0)
    assert not d.remove_arc(1, 0)
    assert d.add_vertex(2, 0) == 3


def test_copies_keep_the_vertex_ids_and_validate_their_own_changes() -> None:
    g = path_graph()
    d = g.to_directed()

    assert sorted(d.arcs()) == [(0, 1), (1, 0), (1, 2), (2, 1)]
    assert list(d.to_undirected().edges()) == list(g.edges())

    g.add_vertex(9, 9)
    assert d.vertex_count == 3  # later changes to the source do not affect the copy
    with pytest.raises(GraphValidationError):
        d.add_vertex(1, 0)  # inside the segment of 0→1 and 1→0

    one_way = DirectedGeometricGraph.from_points(
        [(0, 0), (2, 0), (4, 1)], arcs=[(0, 1), (2, 1)], decimals=0
    )
    assert list(one_way.to_undirected().edges()) == [(0, 1), (1, 2)]


def test_a_frozen_copy_reads_like_its_source_and_cannot_change() -> None:
    g = path_graph()
    f = g.to_frozen()

    assert isinstance(f, FrozenGeometricGraph)
    assert list(f.edges()) == list(g.edges())
    assert set(f.neighbors(1)) == set(g.neighbors(1))  # in no particular order
    assert f.coordinates(2) == g.coordinates(2)
    assert not hasattr(f, "add_vertex")

    g.add_edge(0, 2)
    assert f.edge_count == 2  # frozen: the source's later changes do not reach it
    assert FrozenGeometricGraph(g).edge_count == 3

    fd = g.to_directed().to_frozen()
    assert isinstance(fd, FrozenDirectedGeometricGraph)
    assert fd.arc_count == 6
    assert not hasattr(fd, "add_arc")


def test_from_points_needs_a_point() -> None:
    with pytest.raises(ValueError):
        GeometricGraph.from_points([], decimals=0)


def test_repr() -> None:
    assert repr(path_graph()) == "GeometricGraph(dimension=2, decimals=0, vertices=3, edges=2)"
    assert repr(path_graph().to_directed().to_frozen()) == (
        "FrozenDirectedGeometricGraph(dimension=2, decimals=0, vertices=3, arcs=4)"
    )


def test_remove_vertex_shifts_the_ids_above_it() -> None:
    # MODEL.md §2's example: the path 0 (0,0), 1 (2,0), 2 (4,1), 3 (6,0).
    g = GeometricGraph.from_points(
        [(0, 0), (2, 0), (4, 1), (6, 0)], edges=[(0, 1), (1, 2), (2, 3)], decimals=0
    )
    frozen = g.to_frozen()

    g.remove_vertex(1)

    assert g.vertex_count == 3
    assert g.coordinates(1) == (Decimal(4), Decimal(1))  # was vertex 2
    assert list(g.edges()) == [(1, 2)]  # was {2, 3}
    assert g.edge_count == 1
    assert list(g.neighbors(0)) == []
    assert frozen.vertex_count == 4  # a copy made before keeps its numbering
    with pytest.raises(IndexError):
        g.remove_vertex(3)


def test_remove_vertex_the_validator_follows_the_new_ids() -> None:
    # The corners of a square, its bottom and top sides, and a vertex at its center.
    g = GeometricGraph.from_points(
        [(2, 2), (0, 0), (4, 0), (0, 4), (4, 4)], edges=[(1, 2), (3, 4), (0, 1)], decimals=0
    )

    g.remove_vertex(0)  # the center and its edge; the corners become 0 to 3

    assert g.add_vertex(2, 2) == 4  # the removed position is free
    with pytest.raises(GraphValidationError) as bottom:
        g.add_vertex(2, 0)
    assert bottom.value.violations == (VertexInsideSegment(5, (0, 1)),)
    with pytest.raises(GraphValidationError) as coincident:
        g.add_vertex(4, 4)
    assert coincident.value.violations == (CoincidentVertices(3, 5),)
    with pytest.raises(GraphValidationError) as diagonal:
        g.add_edge(0, 3)  # through (2, 2)
    assert diagonal.value.violations == (VertexInsideSegment(4, (0, 3)),)
    assert g.add_edge(3, 2) is False  # the top side, renumbered, exists


def test_directed_remove_vertex_removes_its_arcs_both_ways() -> None:
    d = DirectedGeometricGraph.from_points(
        [(0, 0), (4, 0), (2, 3), (6, 4)],
        arcs=[(0, 1), (1, 0), (2, 1), (1, 3), (3, 2), (2, 0)],
        decimals=0,
    )

    d.remove_vertex(1)

    assert d.vertex_count == 3
    assert d.arc_count == 2
    assert sorted(d.arcs()) == [(1, 0), (2, 1)]  # were 2→0 and 3→2
    assert list(d.out_neighbors(1)) == [0]
    assert list(d.in_neighbors(0)) == [1]
    assert d.add_arc(0, 1) is True  # the opposite of 1→0: its segment exists
