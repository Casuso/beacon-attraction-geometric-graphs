"""The components of a graph (MODEL.md §6), and those a frozen copy keeps, with the vertices
reached by all of each (§9, "Components")."""

import pytest

from beacon_attraction import DirectedGeometricGraph
from beacon_attraction._graph.component_table import ComponentTable
from beacon_attraction._graph.components import component, components
from beacon_attraction._graph.view import GraphView


def three_components() -> DirectedGeometricGraph:
    """Three components with interleaved ids, the table's example: ``{0, 2, 5}`` with the arcs
    ``0→2``, ``2→5``, ``5→2``; ``{1, 4}`` with ``1→4``; and ``{3, 6, 7}`` with ``6→3``, ``6→7``."""
    points = [(0, 0), (10, 0), (2, 4), (20, 0), (12, 5), (4, 9), (24, 6), (30, 1)]
    arcs = [(0, 2), (2, 5), (5, 2), (1, 4), (6, 3), (6, 7)]
    return DirectedGeometricGraph.from_points(points, arcs=arcs, decimals=0)


def kept(view: GraphView) -> ComponentTable:
    """The components ``view`` keeps, which a frozen copy always has."""
    table = view.kept_components
    assert table is not None
    return table


def test_directed_each_component_keeps_its_sink_part_or_none_when_it_has_two() -> None:
    table = kept(three_components().to_frozen()._view)

    assert table.component_count == 3
    # Numbered in the order of their smallest vertex.
    assert [table.component_number(v) for v in range(8)] == [0, 1, 0, 2, 1, 0, 2, 2]
    assert table.component_vertices(0) == (0, 2, 5)
    assert table.component_vertices(1) == (1, 4)
    assert table.component_vertices(2) == (3, 6, 7)
    assert table._reached_by_all_of(0) == (2, 5)  # 0 reaches 2, and no arc leaves {2, 5}
    assert table._reached_by_all_of(1) == (4,)
    assert table._reached_by_all_of(2) == ()  # {3} and {7} are both sink parts
    assert [v for v in range(8) if table._is_reached_by_all(v)] == [2, 4, 5]


def test_undirected_every_vertex_is_reached_by_all() -> None:
    table = kept(three_components().to_undirected().to_frozen()._view)

    assert [table.component_number(v) for v in range(8)] == [0, 1, 0, 2, 1, 0, 2, 2]
    assert table.component_vertices(2) == (3, 6, 7)
    assert table._reached_by_all_of(2) is table.component_vertices(2)  # one tuple for both
    assert all(table._is_reached_by_all(v) for v in range(8))


def test_a_strongly_connected_component_keeps_one_tuple_for_both() -> None:
    cycle = DirectedGeometricGraph.from_points(
        [(0, 0), (4, 0), (2, 3)], arcs=[(0, 1), (1, 2), (2, 0)], decimals=0
    )
    table = kept(cycle.to_frozen()._view)

    assert table._reached_by_all_of(0) is table.component_vertices(0)


def test_empty_graph_has_no_components() -> None:
    table = kept(DirectedGeometricGraph(2, 0).to_frozen()._view)

    assert table.component_count == 0


def test_mutable_graph_keeps_no_components_and_searches_the_same_ones() -> None:
    d = three_components()
    frozen = d.to_frozen()._view

    assert d._view.kept_components is None
    assert [tuple(c) for c in components(d._view)] == list(components(frozen))
    assert sorted(component(d._view, 6)) == list(component(frozen, 6))
    assert component(frozen, 6) is kept(frozen).component_vertices(2)  # no copy


def test_components_give_a_frozen_copys_own_table_and_a_new_one_from_a_mutable_graph() -> None:
    d = three_components()
    f = d.to_frozen()

    assert f.components() is kept(f._view)
    table = d.components()
    assert table is not d.components()
    assert [table.component_vertices(c) for c in range(table.component_count)] == [
        (0, 2, 5),
        (1, 4),
        (3, 6, 7),
    ]
    assert [table.component_number(v) for v in range(8)] == [0, 1, 0, 2, 1, 0, 2, 2]


def test_a_mutable_graphs_table_stays_as_it_was_when_the_graph_changes() -> None:
    d = three_components()
    table = d.components()

    d.add_arc(5, 1)  # joins the first two components
    d.add_vertex(40, 40)

    assert table.component_count == 3
    assert table.component_vertices(1) == (1, 4)
    assert d.components().component_count == 3  # {0, 1, 2, 4, 5}, {3, 6, 7} and {8}
    assert d.components().component_vertices(0) == (0, 1, 2, 4, 5)


@pytest.mark.parametrize("vertex", [-1, 8])
def test_an_unknown_vertex_is_rejected(vertex: int) -> None:
    with pytest.raises(IndexError):
        three_components().components().component_number(vertex)


@pytest.mark.parametrize("component_number", [-1, 3])
def test_an_unknown_component_number_is_rejected(component_number: int) -> None:
    with pytest.raises(IndexError):
        three_components().to_frozen().components().component_vertices(component_number)


def test_frozen_copy_answers_the_kernel_tests_as_the_mutable_graph() -> None:
    # The street of MODEL.md §6, result 5, with a fourth vertex joined to it by an arc out of
    # it: the sink part is then {3}, so a frozen copy answers False at once for the street's
    # vertices, and the mutable graph, which tests them, agrees.
    d = DirectedGeometricGraph.from_points(
        [(0, 0), (4, 0), (8, 0), (4, 3)], arcs=[(0, 1), (1, 2), (2, 1), (1, 3)], decimals=0
    )
    f = d.to_frozen()

    assert kept(f._view)._reached_by_all_of(0) == (3,)
    for b in range(d.vertex_count):
        assert d.is_in_kernel(b) is f.is_in_kernel(b)
        assert d.is_in_component_kernel(b) is f.is_in_component_kernel(b)
    assert d.kernel() == f.kernel()
