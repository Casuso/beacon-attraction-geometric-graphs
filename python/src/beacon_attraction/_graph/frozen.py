"""The frozen copy of a graph: immutable, with the structures that need the whole graph."""

from beacon_attraction._graph.view import GraphView, by_out_degree
from beacon_attraction._indexes.linear import LinearIndex


def freeze(view: GraphView) -> GraphView:
    """An immutable copy of ``view``, with the same vertex ids: tuples instead of lists, and the
    vertices in order of out-degree, sorted once for the kernel tests. It is exactly as valid as
    its source, so nothing is checked again."""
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
    frozen.index = LinearIndex(frozen)
    return frozen
