"""The greedy cover of one component (MODEL.md §6, "Cover"; §9, "Greedy cover algorithm"), for
graphs too large for the minimum cover. A component computes only some of its beacon trees,
chosen as it goes, so its cost follows the trees computed rather than the square of its size.

A component of at most ``EXACT_UP_TO`` vertices gets the minimum cover, which tests its kernel
first. A larger one with a kernel vertex is covered by its smallest one, found by the same
early-exit test. Any other component is a set cover in its own numbering (vertex
``component[i]`` is ``i``), covered by ``GreedySetCover``:

- set ``i`` is the attracted set of vertex ``i``, one beacon tree computed when the greedy asks
  for it, and element ``i`` is that vertex;
- the seeds are the vertices by out-degree, fewest first;
- the sets known to cover a vertex are those of the vertex itself and of its out-neighbors,
  which attract it (MODEL.md §6, result 8).
"""

from collections.abc import Sequence

from beacon_attraction._attraction.queries import beacon_tree
from beacon_attraction._cover import minimum_covers
from beacon_attraction._cover.cover import Cover
from beacon_attraction._cover.greedy_set_cover import GreedySetCover
from beacon_attraction._graph.view import GraphView
from beacon_attraction._kernel.kernels import smallest_kernel_vertex

EXACT_UP_TO = 256
"""The components of at most this many vertices get the minimum cover (MODEL.md §9, step 1): at
that size its tree per vertex costs at most 65,536 tree vertices, a few times the greedy's
trees, for a minimum cover."""


def component_cover(view: GraphView, component: Sequence[int], deadline: float) -> Cover:
    """The cover of one component, given by its vertices, ascending. ``deadline``, a
    ``time.perf_counter()`` value, stops only a small component's search: the greedy on a larger
    one always runs in full."""
    if len(component) <= EXACT_UP_TO:
        return minimum_covers.component_cover(view, component, deadline)

    # One beacon covers the component exactly when it is a kernel vertex (MODEL.md §6, result 7).
    # The early-exit test is cheap next to the trees the rounds would compute.
    kernel_vertex = smallest_kernel_vertex(view, component)
    if kernel_vertex >= 0:
        return Cover((kernel_vertex,), lower_bound=1)

    index = {v: i for i, v in enumerate(component)}
    out_neighbors = view.out_neighbors

    def known_attractors(i: int) -> list[int]:
        """The beacons known to attract vertex ``component[i]``, as indices: itself and its
        out-neighbors (MODEL.md §6, result 8). An arc stays within the component."""
        return [i, *(index[w] for w in out_neighbors[component[i]])]

    def attracted_sets(beacons: list[int]) -> list[list[int]]:
        """The attracted set of each of ``beacons``, as indices: one beacon tree each."""
        return [[index[v] for v in beacon_tree(view, component[b]).vertices] for b in beacons]

    # The seeds: fewest out-neighbors first (MODEL.md §9, step 3). The sort is stable, so ties
    # keep the ascending indices, which are the ascending ids.
    seeds = sorted(range(len(component)), key=lambda i: len(out_neighbors[component[i]]))
    cover = GreedySetCover(len(component), seeds, known_attractors, attracted_sets).run()

    # Set i of the set cover is the attracted set of vertex component[i].
    return Cover.of((component[i] for i in cover), _lower_bound(view, component))


def _lower_bound(view: GraphView, component: Sequence[int]) -> int:
    """No cover of the component, which has no kernel vertex, has fewer beacons than this: two,
    or its vertices that no arc leaves, if more. Such a vertex is attracted only by itself
    (MODEL.md §9, step 7)."""
    sinks = sum(1 for v in component if not view.out_neighbors[v])
    return max(2, sinks)
