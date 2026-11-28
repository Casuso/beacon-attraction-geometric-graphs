"""How a frozen copy finds its steepest steps (docs/PYTHON-API.md, "Neighbor indexes")."""

from enum import Enum


class NeighborIndexKind(Enum):
    """How a frozen copy finds its steepest steps: ``g.to_frozen(index=...)``. The results are
    the same either way."""

    AUTOMATIC = "automatic"
    """Each step is computed when a query needs it, with the index chosen by dimension: the
    circular order in 2D, the cone k-d tree from 3D, the linear scan in 1D."""
    PRECOMPUTED = "precomputed"
    """Every step of every vertex toward every beacon is computed when the copy is built, and
    kept: ``4·V²`` bytes. Each step is then a lookup."""
