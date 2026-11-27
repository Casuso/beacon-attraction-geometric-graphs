"""A greedy set cover that computes only some of its sets (MODEL.md §9, "Greedy cover
algorithm", steps 4 to 6)."""

import heapq
from collections.abc import Callable, Iterable, Sequence

from beacon_attraction._cover.cover_cleanup import CoverCleanup
from beacon_attraction._cover.splitmix64 import SplitMix64

RANDOM_SETS_PER_ROUND = 16
"""The sets drawn at random in each round: ``k`` in MODEL.md §9."""


class GreedySetCover:
    """A greedy set cover that computes only some of its sets, chosen as it goes: sets and
    elements numbered ``0`` to ``n − 1``. The sets computed so far are the **pool**.

    1. **Rounds.** Each round takes the first uncovered element of a given order, the seed. It
       adds to the pool the sets known to cover the seed and ``RANDOM_SETS_PER_ROUND`` sets drawn
       at random, and chooses the pool's set that covers the most uncovered elements.
    2. **Prune and swaps** (``CoverCleanup``): the chosen sets that the others make redundant are
       removed, and a set of the pool that makes two or more sets of the cover redundant
       replaces them, until no set of the pool does.

    For a component of the graph, set ``i`` is the attracted set of its vertex ``i``, element
    ``i`` is that vertex, the order is by out-degree, and the sets known to cover an element are
    those of the vertex itself and of its out-neighbors (``greedy_covers.py``), but nothing here
    depends on that. The pool's sets are kept to the end, since the swaps need them: they are
    most of the memory the cover takes.
    """

    __slots__ = ("_compute_sets", "_count", "_order", "_pool", "_random", "_sets_known_to_cover")

    def __init__(
        self,
        count: int,
        order: Sequence[int],
        sets_known_to_cover: Callable[[int], Iterable[int]],
        compute_sets: Callable[[list[int]], list[list[int]]],
    ) -> None:
        """``count``: the number of sets, and of elements: ``n``. ``order``: every element, in the
        order the rounds take their seeds. ``sets_known_to_cover``: some sets known to cover an
        element, at least one, which the round of a seed adds to the pool; each round covers at
        least one element because of them. ``compute_sets``: the elements of each of the given
        sets, aligned with them; it is called once per round, with the sets the round adds to the
        pool."""
        self._count = count
        self._order = order
        self._sets_known_to_cover = sets_known_to_cover
        self._compute_sets = compute_sets
        self._random = SplitMix64(0)
        self._pool: dict[int, list[int]] = {}
        """The pool: the elements of every set computed so far."""

    def run(self) -> list[int]:
        """The sets of the cover, ascending."""
        chosen = self._choose_greedily()
        if len(chosen) == 1:
            return chosen  # one set alone: nothing to prune, and nothing to swap it for
        return CoverCleanup(self._pool, self._count).run(chosen)

    def _choose_greedily(self) -> list[int]:
        """The rounds, until every element is covered (step 4). Returns the sets chosen, in the
        order chosen."""
        uncovered = bytearray(b"\x01") * self._count  # uncovered[element]: 1 while uncovered
        uncovered_count = self._count

        # The pool's sets that may still cover an uncovered element, as (-gain, set) with their
        # gain when last counted (the uncovered elements they cover): the largest gain comes out
        # first, then the smallest set. Gains only shrink as elements get covered, so a counted
        # gain is never below the set's gain now.
        by_gain: list[tuple[int, int]] = []

        chosen = []
        next_seed = 0  # where the seed is in the order: every element before it is covered
        while uncovered_count > 0:
            while not uncovered[self._order[next_seed]]:
                next_seed += 1
            seed = self._order[next_seed]
            candidates = list(self._sets_known_to_cover(seed))
            for _ in range(RANDOM_SETS_PER_ROUND):
                candidates.append(self._random.next_below(self._count))

            for s in self._add_to_pool(candidates):
                gain = self._gain(s, uncovered)
                if gain > 0:
                    heapq.heappush(by_gain, (-gain, s))

            best = self._take_best(by_gain, uncovered)
            chosen.append(best)
            for element in self._pool[best]:
                if uncovered[element]:
                    uncovered[element] = 0
                    uncovered_count -= 1

            # A seed still uncovered is the first uncovered element again: the next round's seed.
        return chosen

    def _add_to_pool(self, candidates: list[int]) -> list[int]:
        """Computes the sets of ``candidates`` that are not in the pool yet, all in one call, and
        adds them to it. Returns them."""
        missing = [s for s in dict.fromkeys(candidates) if s not in self._pool]
        computed = self._compute_sets(missing)
        self._pool.update(zip(missing, computed, strict=True))
        return missing

    def _take_best(self, by_gain: list[tuple[int, int]], uncovered: bytearray) -> int:
        """Takes out of ``by_gain`` the set that covers the most uncovered elements, the smallest
        number on ties. The first set in the queue is that set once its gain, counted again, is
        still the gain it was queued with: no other set covers more than its own queued gain. A
        set whose gain has shrunk goes back in with its gain now, unless it covers nothing
        uncovered any more: it never will again."""
        while by_gain:
            queued, s = heapq.heappop(by_gain)
            gain = self._gain(s, uncovered)
            if gain == -queued:
                return s
            if gain > 0:
                heapq.heappush(by_gain, (-gain, s))
        raise AssertionError(
            "Unreachable: the seed is uncovered, and one of its known sets covers it."
        )

    def _gain(self, s: int, uncovered: bytearray) -> int:
        """How many uncovered elements set ``s`` covers."""
        return sum(map(uncovered.__getitem__, self._pool[s]))
