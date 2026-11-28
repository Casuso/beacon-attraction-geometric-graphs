"""The language-neutral conformance suite (``conformance/`` at the repository root): its files,
its cases, and the values they encode (conformance/README.md)."""

import json
from enum import Enum
from functools import cache
from pathlib import Path
from typing import Any

from beacon_attraction import (
    AttractionGraph,
    DirectedGeometricGraph,
    GeometricGraph,
    NeighborIndexKind,
)

SPEC_VERSION = "0.1"
"""The version of docs/MODEL.md this implementation follows."""

ROOT = Path(__file__).resolve().parents[3] / "conformance"

type Case = dict[str, Any]


@cache
def load(relative_path: str) -> dict[str, Any]:
    """One file of the suite, parsed once."""
    document: dict[str, Any] = json.loads((ROOT / relative_path).read_text(encoding="utf-8"))
    return document


def all_files() -> list[str]:
    """Every JSON file of the suite, as paths relative to :data:`ROOT`."""
    return sorted(path.relative_to(ROOT).as_posix() for path in ROOT.rglob("*.json"))


def case_names(relative_path: str) -> list[str]:
    """The names of a file's cases, in order: one test per case."""
    return [case["name"] for case in load(relative_path)["cases"]]


def case(relative_path: str, name: str) -> Case:
    """The case of a file with this name."""
    return next(c for c in load(relative_path)["cases"] if c["name"] == name)


def integers(values: list[str]) -> tuple[int, ...]:
    """A predicate vector: integer strings (conformance/README.md, "Number encoding")."""
    return tuple(int(value) for value in values)


type MutableGraphs = GeometricGraph | DirectedGeometricGraph


class Form(Enum):
    """The forms a conformance graph is queried in: every form must give the same results."""

    MUTABLE = "mutable"
    FROZEN = "frozen"
    PRECOMPUTED = "precomputed"
    """Frozen with every step precomputed (``NeighborIndexKind.PRECOMPUTED``)."""


def build_mutable(spec: dict[str, Any]) -> MutableGraphs:
    """The graph of a case (conformance/README.md, "Graphs"): undirected when it lists
    ``edges``, directed when it lists ``arcs``. A graph with no vertices has dimension 2."""
    vertices = spec["vertices"]
    dimension = len(vertices[0]) if vertices else 2
    graph: MutableGraphs
    if "arcs" in spec:
        directed = DirectedGeometricGraph(dimension, spec["decimals"])
        for coordinates in vertices:
            directed.add_vertex(*coordinates)
        for u, v in spec["arcs"]:
            directed.add_arc(u, v)
        graph = directed
    else:
        undirected = GeometricGraph(dimension, spec["decimals"])
        for coordinates in vertices:
            undirected.add_vertex(*coordinates)
        for u, v in spec["edges"]:
            undirected.add_edge(u, v)
        graph = undirected
    return graph


def build(spec: dict[str, Any], form: Form) -> AttractionGraph:
    """The graph of a case, in the given form."""
    graph = build_mutable(spec)
    match form:
        case Form.FROZEN:
            return graph.to_frozen()
        case Form.PRECOMPUTED:
            return graph.to_frozen(index=NeighborIndexKind.PRECOMPUTED)
    return graph


def forms(names: list[str]) -> list[tuple[str, Form]]:
    """Every case name with every form: one test each."""
    return [(name, form) for name in names for form in Form]
