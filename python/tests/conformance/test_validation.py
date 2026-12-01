"""conformance/validation: a valid graph and one operation on it (MODEL.md §2, M2). The runner
applies the operation and checks whether it is accepted, which violations it reports, and that a
rejected or unchanging operation leaves the graph as it was."""

from typing import Any

import pytest

from beacon_attraction import (
    CoincidentVertices,
    DirectedGeometricGraph,
    GeometricGraph,
    GraphValidationError,
    PrecisionExceeded,
    SelfLoop,
    VertexInsideSegment,
    Violation,
)
from tests.support.conformance import MutableGraphs, build_mutable, case, case_names

pytestmark = pytest.mark.conformance

FILE = "validation/validity.json"


@pytest.mark.parametrize("name", case_names(FILE))
def test_operation(name: str) -> None:
    c = case(FILE, name)
    graph = build_mutable(c["graph"])
    before = snapshot(graph)
    expected = c["expected"]

    violations: tuple[Violation, ...] = ()
    changed = None
    try:
        changed = apply(graph, c["operation"])
    except GraphValidationError as error:
        violations = error.violations

    assert (not violations) is expected["accepted"]
    reported = [canonical(violation) for violation in violations]
    assert len(reported) == len(set(reported)), "a violation reported twice"
    assert set(reported) == {expected_canonical(v) for v in expected["violations"]}
    if "changed" in expected:
        assert changed is expected["changed"]
    if violations or changed is False:
        assert snapshot(graph) == before
    if "graph" in expected:
        assert snapshot(graph) == snapshot(build_mutable(expected["graph"]))


def apply(graph: MutableGraphs, operation: dict[str, Any]) -> bool | None:
    """Applies the operation; for a link operation, returns whether the graph changed."""
    ((kind, argument),) = operation.items()
    match kind, graph:
        case "add_vertex", _:
            graph.add_vertex(*argument)
            return None
        case "move_vertex", _:
            graph.move_vertex(argument["vertex"], *argument["to"])
            return None
        case "add_edge", GeometricGraph():
            return graph.add_edge(*argument)
        case "remove_edge", GeometricGraph():
            return graph.remove_edge(*argument)
        case "add_arc", DirectedGeometricGraph():
            return graph.add_arc(*argument)
        case "remove_arc", DirectedGeometricGraph():
            return graph.remove_arc(*argument)
        case "remove_vertex", _:
            graph.remove_vertex(argument)
            return None
    raise ValueError(f"Unknown operation {kind!r} on a {type(graph).__name__}.")


def canonical(violation: Violation) -> str:
    """A violation as the suite writes it."""
    match violation:
        case CoincidentVertices(first, second):
            return f"coincident_vertices {min(first, second)} {max(first, second)}"
        case VertexInsideSegment(vertex, (u, v)):
            return f"vertex_inside_segment {vertex} {u} {v}"
        case PrecisionExceeded(vertex):
            return f"precision_exceeded {vertex}"
        case SelfLoop(vertex):
            return f"self_loop {vertex} {vertex}"
    raise ValueError(f"Unknown violation {violation!r}.")


def expected_canonical(violation: dict[str, Any]) -> str:
    """An expected violation of the suite, in the same form."""
    match violation["kind"]:
        case "coincident_vertices":
            first, second = violation["vertices"]
            return f"coincident_vertices {first} {second}"
        case "vertex_inside_segment":
            u, v = violation["segment"]
            return f"vertex_inside_segment {violation['vertex']} {u} {v}"
        case "precision_exceeded":
            return f"precision_exceeded {violation['vertex']}"
        case "self_loop":
            u, v = violation["edge"]
            return f"self_loop {u} {v}"
    raise ValueError(f"Unknown violation kind {violation['kind']!r}.")


def snapshot(graph: MutableGraphs) -> tuple[object, ...]:
    """Everything an operation can change: the positions and the links."""
    positions = tuple(graph.coordinates(v) for v in range(graph.vertex_count))
    if isinstance(graph, GeometricGraph):
        return positions, frozenset(graph.edges())
    return positions, frozenset(graph.arcs())
