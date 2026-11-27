"""Beacon attraction in geometric graphs: attracted sets, kernels and covers, with exact integer
predicates (docs/MODEL.md; the Python API is in docs/PYTHON-API.md).

Everything public is imported from here; the modules beneath are internal.
"""

from beacon_attraction._graph.graphs import (
    AttractionGraph,
    DirectedGeometricGraph,
    DirectedGraph,
    FrozenDirectedGeometricGraph,
    FrozenGeometricGraph,
    GeometricGraph,
    UndirectedGraph,
)
from beacon_attraction._graph.violations import (
    CoincidentVertices,
    GraphValidationError,
    PrecisionExceeded,
    SelfLoop,
    VertexInsideSegment,
    Violation,
)

__all__ = [
    "AttractionGraph",
    "CoincidentVertices",
    "DirectedGeometricGraph",
    "DirectedGraph",
    "FrozenDirectedGeometricGraph",
    "FrozenGeometricGraph",
    "GeometricGraph",
    "GraphValidationError",
    "PrecisionExceeded",
    "SelfLoop",
    "UndirectedGraph",
    "VertexInsideSegment",
    "Violation",
]
