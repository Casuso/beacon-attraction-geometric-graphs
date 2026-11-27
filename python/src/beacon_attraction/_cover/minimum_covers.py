"""The minimum cover of one component (MODEL.md §6, "Cover"; §9, "Cover algorithm").

1. One beacon covers the component exactly when it has a kernel vertex: the smallest one is
   taken.
2. Otherwise every vertex's attracted set is computed (one beacon tree each), and the cover is a
   set cover (``SetCover``): set ``i`` is the attracted set of the component's vertex ``i``, and
   element ``i`` is that vertex.
3. The reductions choose the sets every minimum cover needs and set aside what a minimum cover
   can do without.
4. What is left splits into independent parts, each searched by branch and bound
   (``CoverSearch``).
"""

from collections.abc import Sequence

from beacon_attraction._attraction.queries import beacon_tree
from beacon_attraction._cover.cover import Cover
from beacon_attraction._cover.cover_search import CoverSearch
from beacon_attraction._cover.set_cover import SetCover
from beacon_attraction._graph.view import GraphView
from beacon_attraction._kernel.kernels import smallest_kernel_vertex


def component_cover(view: GraphView, component: Sequence[int], deadline: float) -> Cover:
    """The minimum cover of one component, given by its vertices, ascending, or once
    ``time.perf_counter()`` reaches ``deadline`` the best cover found and a lower bound. The
    kernel test, the attracted sets and the reductions always run in full. The greedy cover uses
    it for small components."""
    # One beacon covers the component exactly when it is a kernel vertex (MODEL.md §6, result 7).
    kernel_vertex = smallest_kernel_vertex(view, component)
    if kernel_vertex >= 0:
        return Cover((kernel_vertex,), lower_bound=1)

    set_cover = SetCover(_attracted_sets(view, component))
    set_cover.reduce()

    cover = list(set_cover.chosen)
    lower_bound = len(set_cover.chosen)
    for elements, sets in set_cover.parts():
        part_cover, part_lower_bound = CoverSearch(set_cover, elements, sets, deadline).run()
        cover += part_cover
        lower_bound += part_lower_bound

    # The component has no kernel vertex, so no single beacon covers it.
    lower_bound = max(lower_bound, 2)

    # Set i of the set cover is the attracted set of vertex component[i].
    return Cover.of((component[i] for i in cover), lower_bound)


def _attracted_sets(view: GraphView, component: Sequence[int]) -> list[int]:
    """The attracted set of every vertex of ``component``, as a bitset in its numbering (vertex
    ``component[i]`` is ``i``): one beacon tree each."""
    index = {v: i for i, v in enumerate(component)}
    attracted = []
    for beacon in component:
        bits = 0
        for v in beacon_tree(view, beacon).vertices:
            bits |= 1 << index[v]
        attracted.append(bits)
    return attracted
