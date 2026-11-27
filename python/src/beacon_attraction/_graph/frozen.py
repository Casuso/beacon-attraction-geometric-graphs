"""The frozen copy of a graph: immutable, with the structures that need the whole graph."""

from beacon_attraction._graph.view import GraphView, by_out_degree
from beacon_attraction._indexes.circular import CircularIndex, in_angular_order
from beacon_attraction._indexes.linear import LinearIndex
from beacon_attraction._indexes.search import NeighborIndex


def freeze(view: GraphView) -> GraphView:
    """An immutable copy of ``view``, with the same vertex ids: tuples instead of lists, each
    vertex's out-neighbors in the order its index searches (in angular order in 2D, the source's
    order otherwise), and the vertices in order of out-degree, sorted once for the kernel tests.
    It is exactly as valid as its source, so nothing is checked again."""
    if view.dimension == 2:
        out_neighbors = tuple(
            in_angular_order(view.coordinates, u, neighbors)
            for u, neighbors in enumerate(view.out_neighbors)
        )
    else:
        out_neighbors = tuple(map(tuple, view.out_neighbors))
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
    frozen.index = _index(frozen)
    return frozen


def _index(frozen: GraphView) -> NeighborIndex:
    """The frozen copy's index: the circular order in 2D, the linear scan otherwise."""
    if frozen.dimension == 2:
        return CircularIndex(frozen)
    return LinearIndex(frozen)
