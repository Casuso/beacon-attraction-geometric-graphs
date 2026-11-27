"""The covers of a graph (MODEL.md §6, "Cover"; §9): the entry points the graphs call.

Attraction never leaves a component, so a cover of the graph is the covers of its components put
together, and their lower bounds add up. Each component's cover is ``minimum_covers.py``'s or
``greedy_covers.py``'s.
"""

import math
import time
from collections.abc import Callable, Sequence

from beacon_attraction._cover import greedy_covers, minimum_covers
from beacon_attraction._cover.cover import Cover
from beacon_attraction._graph.components import components
from beacon_attraction._graph.view import GraphView

type ComponentCover = Callable[[GraphView, Sequence[int], float], Cover]
"""The cover of one component, given by its vertices, ascending, with the ``time.perf_counter()``
value at which its searches stop."""


def minimum_cover(view: GraphView, time_limit: float | None) -> Cover:
    """A minimum cover, or with a time limit the best cover found and a lower bound.
    ``time_limit``: how many seconds after the call began the searches stop; ``None`` for no
    limit. The kernel tests, the attracted sets and the reductions always run in full."""
    return _by_components(view, time_limit, minimum_covers.component_cover)


def greedy_cover(view: GraphView, time_limit: float | None) -> Cover:
    """The greedy cover, with its lower bound. ``time_limit``: how many seconds after the call
    began the small components' searches stop; ``None`` for no limit. The greedy on the larger
    components always runs in full."""
    return _by_components(view, time_limit, greedy_covers.component_cover)


def _by_components(view: GraphView, time_limit: float | None, cover_of: ComponentCover) -> Cover:
    """The covers of every component, put together."""
    deadline = _deadline(time_limit)
    covers = [cover_of(view, component, deadline) for component in components(view)]
    beacons = [b for cover in covers for b in cover.beacons]
    return Cover.of(beacons, sum(cover.lower_bound for cover in covers))


def _deadline(time_limit: float | None) -> float:
    """The ``time.perf_counter()`` value at which the searches stop: ``time_limit`` seconds from
    now, or never."""
    if time_limit is None:
        return math.inf
    if math.isnan(time_limit) or time_limit < 0:
        raise ValueError(f"The time limit must be zero or more seconds, not {time_limit!r}.")
    return time.perf_counter() + time_limit
