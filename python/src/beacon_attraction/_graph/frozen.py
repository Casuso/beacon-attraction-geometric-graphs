"""The frozen copy of a graph: immutable, with the structures that need the whole graph."""

from beacon_attraction._graph.component_table import ComponentTable
from beacon_attraction._graph.index_kind import NeighborIndexKind
from beacon_attraction._graph.view import GraphView, by_out_degree
from beacon_attraction._indexes import circular, kd_tree
from beacon_attraction._indexes.circular import CircularIndex, in_angular_order
from beacon_attraction._indexes.kd_tree import KDTreeIndex, arrange_all
from beacon_attraction._indexes.linear import LinearIndex
from beacon_attraction._indexes.precomputed import PrecomputedIndex


def freeze(
    view: GraphView,
    index: NeighborIndexKind = NeighborIndexKind.AUTOMATIC,
    scan_out_degree: int | None = None,
    leaf_size: int | None = None,
) -> GraphView:
    """An immutable copy of ``view``, with the same vertex ids, and its neighbor index: the one
    of its dimension (:func:`freeze_automatic`), or with ``PRECOMPUTED`` every step that index
    finds, computed once (MODEL.md §7). Either way the neighbors are in the same order."""
    if not isinstance(index, NeighborIndexKind):
        raise TypeError(f"index must be a NeighborIndexKind, not {type(index).__name__}.")
    frozen = freeze_automatic(view, scan_out_degree, leaf_size)
    if index is NeighborIndexKind.PRECOMPUTED:
        frozen.index = PrecomputedIndex(frozen.vertex_count, frozen.index)
    return frozen


def freeze_automatic(
    view: GraphView, scan_out_degree: int | None = None, leaf_size: int | None = None
) -> GraphView:
    """An immutable copy of ``view``, with the same vertex ids: tuples instead of lists, the
    vertices in order of out-degree, sorted once for the kernel tests, its components, found
    once (``ComponentTable``), and the neighbor index of its dimension (MODEL.md §7). Each
    vertex's out-neighbors are in the order the index searches:

    - 2D: the circular order, every vertex's out-neighbors in angular order;
    - from 3D: the cone k-d tree, the out-neighbors of each vertex it searches arranged as its
      tree, and the others in the source's order;
    - 1D: the linear scan, the source's order.

    ``scan_out_degree`` and ``leaf_size`` replace the index's measured ones: tests use small ones,
    so that most vertices are searched and the trees are deep. The copy is exactly as valid as
    its source, so nothing is checked again.
    """
    if view.dimension == 2:
        if scan_out_degree is None:
            scan_out_degree = circular.SCAN_OUT_DEGREE
        out_neighbors = tuple(
            in_angular_order(view.coordinates, u, neighbors)
            for u, neighbors in enumerate(view.out_neighbors)
        )
        frozen = _copy(view, out_neighbors)
        frozen.index = CircularIndex(frozen, scan_out_degree)
    elif view.dimension >= 3:
        if scan_out_degree is None:
            scan_out_degree = kd_tree.default_scan_out_degree(view.dimension)
        if leaf_size is None:
            leaf_size = kd_tree.default_leaf_size(view.dimension)
        out_neighbors, face_starts = arrange_all(view, scan_out_degree, leaf_size)
        frozen = _copy(view, out_neighbors)
        frozen.index = KDTreeIndex(frozen, face_starts, scan_out_degree, leaf_size)
    else:
        frozen = _copy(view, tuple(map(tuple, view.out_neighbors)))
        frozen.index = LinearIndex(frozen)
    return frozen


def _copy(view: GraphView, out_neighbors: tuple[tuple[int, ...], ...]) -> GraphView:
    """The immutable view of ``view`` with these out-neighbors, and its components; its index is
    still to set."""
    in_neighbors = tuple(map(tuple, view.in_neighbors)) if view.directed else out_neighbors
    frozen = GraphView(
        view.dimension,
        view.precision,
        view.directed,
        tuple(view.coordinates),
        out_neighbors,
        in_neighbors,
        view.arc_count,
        by_out_degree=tuple(by_out_degree(out_neighbors, range(len(out_neighbors)))),
    )
    frozen.kept_components = ComponentTable(frozen)
    return frozen
