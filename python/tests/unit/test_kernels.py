"""The kernel queries (MODEL.md §6; docs/PYTHON-API.md, "Kernel")."""

import pytest

from beacon_attraction import DirectedGeometricGraph, GeometricGraph
from beacon_attraction._kernel.witness_order import WitnessOrder


def test_degenerate_graphs_follow_the_definitions() -> None:
    # MODEL.md §2: the empty graph has an empty kernel; a single vertex is its own kernel; two
    # vertices with no edge form a disconnected graph, whose kernel is empty.
    assert GeometricGraph(2, 0).kernel() == ()
    assert GeometricGraph.from_points([(3, 3)], decimals=0).kernel() == (0,)
    two = GeometricGraph.from_points([(0, 0), (4, 0)], decimals=0)
    assert two.kernel() == ()
    assert two.component_kernel(1) == (1,)
    assert not two.is_in_kernel(0)
    assert two.is_in_component_kernel(0)


def test_only_the_middle_of_a_bent_path_attracts_both_ends() -> None:
    g = GeometricGraph.from_points([(0, 0), (2, 3), (4, 0)], edges=[(0, 1), (1, 2)], decimals=0)
    assert g.kernel() == (1,)
    assert [g.is_in_kernel(v) for v in range(3)] == [False, True, False]


def test_a_component_kernel_treats_the_component_as_a_graph() -> None:
    # Two separate acute triangles: each is its own component kernel, the graph's is empty.
    points = [(0, 0), (4, 0), (2, 3), (10, 0), (14, 0), (12, 3)]
    g = GeometricGraph.from_points(
        points, edges=[(0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3)], decimals=0
    )
    assert g.kernel() == ()
    assert g.component_kernel(0) == (0, 1, 2)
    assert g.component_kernel(5) == (3, 4, 5)


def test_a_directed_kernel_lies_in_the_sink_part() -> None:
    # MODEL.md §6, result 5: the arcs 0→1, 1→2 and 2→1 on a line; the sink part is {1, 2}.
    street = DirectedGeometricGraph.from_points(
        [(0, 0), (4, 0), (8, 0)], arcs=[(0, 1), (1, 2), (2, 1)], decimals=0
    )
    assert street.kernel() == (1, 2)
    assert street.to_undirected().kernel() == (0, 1, 2)
    # With only 1→0 and 1→2, the parts {0} and {2} are both sink parts: no kernel.
    two_sinks = DirectedGeometricGraph.from_points(
        [(0, 0), (4, 0), (8, 0)], arcs=[(1, 0), (1, 2)], decimals=0
    )
    assert two_sinks.kernel() == ()
    assert two_sinks.component_kernel(1) == ()


def test_kernel_queries_check_their_vertex_ids() -> None:
    g = GeometricGraph.from_points([(0, 0)], decimals=0)
    with pytest.raises(IndexError):
        g.is_in_kernel(1)
    with pytest.raises(IndexError):
        g.component_kernel(-1)


def test_the_witness_order_moves_a_witness_to_the_front() -> None:
    order = WitnessOrder([4, 2, 7, 1])

    def walk() -> list[int]:
        found, v = [], order.first
        while v >= 0:
            found.append(v)
            v = order.next(v)
        return found

    order.move_to_front(7)
    assert walk() == [7, 4, 2, 1]
    order.move_to_front(1)
    assert walk() == [1, 7, 4, 2]
    order.move_to_front(1)
    assert walk() == [1, 7, 4, 2]
    assert WitnessOrder([]).first == -1
