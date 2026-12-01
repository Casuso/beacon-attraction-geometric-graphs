"""Beacon attraction in geometric graphs: attracted sets, kernels and covers, with exact integer
predicates (docs/MODEL.md; the Python API is in docs/PYTHON-API.md).

Everything public is imported from here; the modules beneath are internal.
"""

from beacon_attraction._attraction.results import (
    AttractionEnd,
    AttractionForest,
    AttractionPath,
    AttractionTree,
    BeaconEnd,
    DeadPointEnd,
    DeadVertexEnd,
    StuckReason,
)
from beacon_attraction._cover.cover import Cover
from beacon_attraction._graph.component_table import ComponentTable
from beacon_attraction._graph.graphs import (
    AttractionGraph,
    DirectedGeometricGraph,
    DirectedGraph,
    FrozenDirectedGeometricGraph,
    FrozenGeometricGraph,
    GeometricGraph,
    UndirectedGraph,
)
from beacon_attraction._graph.index_kind import NeighborIndexKind
from beacon_attraction._graph.violations import (
    CoincidentVertices,
    GraphValidationError,
    PrecisionExceeded,
    SelfLoop,
    VertexInsideSegment,
    Violation,
)

__all__ = [
    "AttractionEnd",
    "AttractionForest",
    "AttractionGraph",
    "AttractionPath",
    "AttractionTree",
    "BeaconEnd",
    "CoincidentVertices",
    "ComponentTable",
    "Cover",
    "DeadPointEnd",
    "DeadVertexEnd",
    "DirectedGeometricGraph",
    "DirectedGraph",
    "FrozenDirectedGeometricGraph",
    "FrozenGeometricGraph",
    "GeometricGraph",
    "GraphValidationError",
    "NeighborIndexKind",
    "PrecisionExceeded",
    "SelfLoop",
    "StuckReason",
    "UndirectedGraph",
    "VertexInsideSegment",
    "Violation",
]
