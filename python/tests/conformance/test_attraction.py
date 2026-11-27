"""conformance/attraction: paths, attraction forests and attracted sets (MODEL.md §4–§6), on
every form of each graph. Every field of a query's expected value is optional; the runner checks
the fields present."""

from typing import Any

import pytest

from beacon_attraction import (
    AttractionEnd,
    AttractionGraph,
    AttractionPath,
    AttractionTree,
    BeaconEnd,
    DeadPointEnd,
    DeadVertexEnd,
)
from tests.support.conformance import Form, build, case, case_names, forms

pytestmark = pytest.mark.conformance

FILE = "attraction/attraction.json"


@pytest.mark.parametrize(("name", "form"), forms(case_names(FILE)))
def test_queries(name: str, form: Form) -> None:
    c = case(FILE, name)
    graph = build(c["graph"], form)
    for query in c["queries"]:
        beacon, expected = query["beacon"], query["expected"]
        if "attracted_vertices" in expected:
            attracted = graph.attraction_beacon_tree(beacon).vertices
            assert set(attracted) == set(expected["attracted_vertices"])
        if "paths" in expected:
            paths = [graph.attraction_path(beacon, v) for v in range(graph.vertex_count)]
            assert [encode_path(p) for p in paths] == expected["paths"]
        if "trees" in expected:
            assert [encode_tree(t) for t in forest_trees(graph, beacon)] == expected["trees"]


def forest_trees(graph: AttractionGraph, beacon: int) -> list[AttractionTree]:
    """The trees of the forest, in its order, each built from the forest and checked against the
    tree query of one of its vertices."""
    forest = graph.attraction_forest(beacon)
    first_vertex: dict[AttractionEnd, int] = {}
    for v in range(graph.vertex_count):
        first_vertex.setdefault(forest.end_of(v), v)
    trees = []
    for end in forest.ends:
        tree = forest.build_tree(first_vertex[end])
        assert graph.attraction_tree(beacon, first_vertex[end]) == tree
        trees.append(tree)
    assert trees[0] == graph.attraction_beacon_tree(beacon)
    return trees


def encode_end(end: AttractionEnd) -> dict[str, Any]:
    """An end as the suite writes it (conformance/README.md, "Attraction cases")."""
    match end:
        case BeaconEnd(vertex):
            return {"kind": "beacon", "vertex": vertex}
        case DeadVertexEnd(vertex, reason):
            return {"kind": "dead_vertex", "vertex": vertex, "reason": reason.value}
        case DeadPointEnd((u, v), point):
            return {"kind": "dead_point", "segment": [u, v], "point": [str(x) for x in point]}
    raise ValueError(f"Unknown end {end!r}.")


def encode_path(path: AttractionPath) -> dict[str, Any]:
    return {"vertices": list(path.vertices), "end": encode_end(path.end)}


def encode_tree(tree: AttractionTree) -> dict[str, Any]:
    return {
        "end": encode_end(tree.end),
        "vertices": [[v, n] for v, n in zip(tree.vertices, tree.nexts, strict=True)],
    }
